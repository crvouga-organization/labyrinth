//! Set LAB_FRAME_COST=1 to profile a native walk or interactive launch.
//! LAB_OFFSCREEN=1 renders to a native GPU texture without a window or
//! speakers. Compare only to other offscreen runs (no compositor or vsync).
//! LAB_RETINA=1 requests a 2× physical offscreen surface.
//! Render spans overlap. Keep their timings separate from the frame interval.
//! lab_render follows the extracted frame through submission. lab_pipeline
//! identifies the variants that became usable on that frame. lab_miss
//! records the timestamp actually consumed by the gameplay clock.
mod stalls;

use bevy::{
    app::{PluginGroupBuilder, ScheduleRunnerPlugin},
    camera::RenderTarget,
    prelude::*,
    render::{
        Render, RenderApp, RenderSystems,
        render_resource::{PollType, TextureFormat, TextureUsages},
        renderer::{RenderDevice, RenderQueue},
    },
    window::ExitCondition,
    winit::WinitPlugin,
};
use std::sync::{
    Arc,
    atomic::{AtomicU64, Ordering},
};

pub(super) fn offscreen() -> bool {
    std::env::var("LAB_OFFSCREEN").as_deref() == Ok("1")
}

// Following Bevy's headless_renderer example, avoid even constructing
// winit's event loop. A hidden desktop window could still steal focus.
pub(super) fn plugins(group: PluginGroupBuilder) -> PluginGroupBuilder {
    if !offscreen() {
        return group;
    }
    group
        .set(WindowPlugin {
            primary_window: None,
            exit_condition: ExitCondition::DontExit,
            ..default()
        })
        .disable::<WinitPlugin>()
        .add(ScheduleRunnerPlugin::run_loop(std::time::Duration::ZERO))
}

fn target(mut camera: Single<&mut Camera, With<Camera3d>>, mut images: ResMut<Assets<Image>>) {
    let (width, height) = if std::env::var("LAB_RETINA").as_deref() == Ok("1") {
        (2560, 1440)
    } else {
        (1280, 720)
    };
    let mut image = Image::new_target_texture(width, height, TextureFormat::bevy_default());
    image.texture_descriptor.usage |= TextureUsages::COPY_SRC;
    camera.target = RenderTarget::Image(images.add(image).into());
    info!("profiling offscreen at {width}x{height} without display presentation");
}

pub(super) struct FrameCost;

impl Plugin for FrameCost {
    fn build(&self, app: &mut App) {
        if offscreen() {
            app.add_systems(PostStartup, target);
        }
        if std::env::var("LAB_FRAME_COST").as_deref() == Ok("1") {
            app.add_plugins(bevy::render::diagnostic::RenderDiagnosticsPlugin)
                .init_resource::<QueueWait>()
                .init_resource::<native::Samples>()
                .add_systems(First, native::quality.run_if(run_once))
                .add_systems(First, native::begin)
                .add_systems(Last, (native::end, native::reported).chain());
        }
    }

    fn finish(&self, app: &mut App) {
        let wait = app.world().get_resource::<QueueWait>().cloned();
        if wait.is_some() {
            stalls::install(app);
        }
        if offscreen()
            && let Some(render) = app.get_sub_app_mut(RenderApp)
        {
            if let Some(wait) = wait {
                render.insert_resource(wait);
            }
            render.add_systems(Render, bound_queue.in_set(RenderSystems::Cleanup));
        }
        if app.is_plugin_added::<bevy::render::diagnostic::RenderDiagnosticsPlugin>() {
            boundaries::install(app);
        }
    }
}

// One mailbox per profiled app. A zero slot means no new observation.
// This is CPU time waiting for the prior submission, never GPU execution.
#[derive(Resource, Default, Clone)]
struct QueueWait(Arc<AtomicU64>);

impl QueueWait {
    fn publish(&self, elapsed: std::time::Duration) {
        self.0
            .store(elapsed.as_nanos() as u64 + 1, Ordering::Relaxed);
    }

    fn take_ms(&self) -> Option<f64> {
        let ns = self.0.swap(0, Ordering::Relaxed);
        (ns != 0).then(|| (ns - 1) as f64 / 1e6)
    }
}

// A texture target has no swapchain to limit work in flight. Allow one
// frame of overlap, then wait for the previous frame's submission marker.
// This bounds Metal counter buffers and prevents timing CPU submissions
// while the GPU falls ever further behind.
fn bound_queue(
    queue: Res<RenderQueue>,
    device: Res<RenderDevice>,
    mut previous: Local<Option<PollType>>,
    wait: Option<Res<QueueWait>>,
    probe: Option<ResMut<stalls::Probe>>,
) {
    let start = probe.as_ref().map(|_| std::time::Instant::now());
    let current = PollType::WaitForSubmissionIndex(queue.submit([]));
    let submitted = std::time::Instant::now();
    let mut poll = None;
    if let Some(earlier) = previous.replace(current) {
        device.poll(earlier).expect("offscreen GPU completion");
        let elapsed = submitted.elapsed();
        poll = Some(elapsed);
        if let Some(wait) = wait {
            wait.publish(elapsed);
        }
    }
    if let (Some(mut probe), Some(start)) = (probe, start) {
        probe.marker(submitted - start, poll);
    }
}

// Bracket the gameplay camera graph as a whole, including shadows and
// post-processing. Apple GPUs can timestamp command boundaries without
// supporting queries inside an active draw pass. In that case bracket
// Bevy's opaque command buffer separately in the same queue.
mod boundaries {
    use bevy::{
        app::App,
        core_pipeline::core_3d::graph::{Core3d, Node3d},
        ecs::world::World,
        render::{
            RenderApp,
            diagnostic::RecordDiagnostics,
            graph::CameraDriverLabel,
            render_graph::{Node, NodeRunError, RenderGraph, RenderGraphContext, RenderLabel},
            renderer::{RenderContext, RenderDevice},
            settings::WgpuFeatures,
        },
    };

    #[derive(Clone, Copy, Debug, Hash, PartialEq, Eq, RenderLabel)]
    enum Edge {
        CameraStart,
        CameraEnd,
        OpaqueStart,
        OpaqueEnd,
    }

    pub(super) fn install(app: &mut App) {
        let Some(render) = app.get_sub_app_mut(RenderApp) else {
            return;
        };
        let features = render.world().resource::<RenderDevice>().features();
        if !features.contains(WgpuFeatures::TIMESTAMP_QUERY_INSIDE_ENCODERS) {
            return;
        }
        let mut graph = render.world_mut().resource_mut::<RenderGraph>();
        graph.add_node(Edge::CameraStart, Edge::CameraStart);
        graph.add_node(Edge::CameraEnd, Edge::CameraEnd);
        graph.add_node_edges((Edge::CameraStart, CameraDriverLabel, Edge::CameraEnd));
        if features.contains(WgpuFeatures::TIMESTAMP_QUERY_INSIDE_PASSES) {
            return;
        }
        let Some(core) = graph.get_sub_graph_mut(Core3d) else {
            return;
        };
        core.add_node(Edge::OpaqueStart, Edge::OpaqueStart);
        core.add_node(Edge::OpaqueEnd, Edge::OpaqueEnd);
        core.add_node_edges((
            Node3d::StartMainPass,
            Edge::OpaqueStart,
            Node3d::MainOpaquePass,
            Edge::OpaqueEnd,
            Node3d::MainTransmissivePass,
        ));
        bevy::log::info!("profiling opaque GPU command boundaries");
    }

    impl Node for Edge {
        fn run<'w>(
            &self,
            _: &mut RenderGraphContext,
            context: &mut RenderContext<'w>,
            _: &'w World,
        ) -> Result<(), NodeRunError> {
            let timer = context.diagnostic_recorder();
            match self {
                Self::CameraStart => {
                    timer.begin_time_span(context.command_encoder(), "camera_commands".into())
                }
                Self::OpaqueStart => {
                    timer.begin_time_span(context.command_encoder(), "opaque_commands".into())
                }
                Self::OpaqueEnd | Self::CameraEnd => timer.end_time_span(context.command_encoder()),
            }
            Ok(())
        }
    }
}

mod native {
    use super::*;
    use crate::Game;
    use bevy::{
        anti_alias::fxaa::Fxaa,
        core_pipeline::{prepass::DepthPrepass, tonemapping::Tonemapping},
        diagnostic::DiagnosticsStore,
        light::{CascadeShadowConfig, DirectionalLightShadowMap},
        render::view::Hdr,
    };
    use std::{collections::BTreeMap, time::Instant};

    const CAMERA_GPU: &str = "render/camera_commands/elapsed_gpu";
    const OPAQUE_GPU: &str = "/main_opaque_pass_3d/elapsed_gpu";
    const OPAQUE_COMMANDS: &str = "/opaque_commands/elapsed_gpu";
    const WINDOW_MS: f64 = 5_000.;

    type CameraSettings<'a> = (
        Has<Hdr>,
        Has<DepthPrepass>,
        &'a Msaa,
        Option<&'a Fxaa>,
        &'a Tonemapping,
    );

    // Sample the actual camera after startup, including plugin overrides.
    pub(super) fn quality(
        camera: Single<CameraSettings, With<Camera3d>>,
        sun: Single<(&DirectionalLight, &CascadeShadowConfig)>,
        shadows: Res<DirectionalLightShadowMap>,
        mut samples: ResMut<Samples>,
    ) {
        let (hdr, prepass, msaa, fxaa, tone) = camera.into_inner();
        let fxaa = match fxaa {
            Some(f) if f.enabled => format!("{:?}/{:?}", f.edge_threshold, f.edge_threshold_min),
            _ => "Off".to_owned(),
        };
        let (light, cascades) = sun.into_inner();
        samples.quality = Some(format!(
            "hdr={hdr} prepass={prepass} samples={} fxaa={fxaa} tone={tone:?} \
            shadows={} cascades={} shadow_px={} shadow_m={}",
            msaa.samples(),
            light.shadows_enabled,
            cascades.bounds.len(),
            shadows.size,
            cascades.bounds.last().copied().unwrap_or_default()
        ));
    }

    // Frame intervals and GPU diagnostics are independent streams. A GPU
    // batch may arrive late or be unsupported. Never substitute a CPU time.
    struct Frame {
        ms: f64,
        cpu_ms: f64,
        queue_wait_ms: Option<f64>,
        gpu_ms: Option<f64>,
        camera_gpu_ms: Option<f64>,
        occlusion: bool,
        players: usize,
        size: UVec2,
        pose: (f32, f32, f32),
    }

    #[derive(Default)]
    struct Timeline {
        frames: Vec<Frame>,
        first: usize,
        start_ms: f64,
        window_ms: f64,
    }

    impl Timeline {
        fn push(&mut self, frame: Frame, tick: u64) {
            self.window_ms += frame.ms;
            self.frames.push(frame);
            if self.window_ms >= WINDOW_MS {
                self.flush(tick);
            }
        }

        fn flush(&mut self, tick: u64) {
            if self.first < self.frames.len() {
                report("lab_frame", &self.frames[self.first..], self.start_ms, tick);
                self.first = self.frames.len();
                self.start_ms += self.window_ms;
                self.window_ms = 0.;
            }
        }

        fn finish(&mut self, tick: u64) {
            self.flush(tick);
            if !self.frames.is_empty() {
                report("lab_frame_total", &self.frames, 0., tick);
                *self = Self::default();
            }
        }
    }

    fn percentiles(mut values: Vec<f64>) -> [f64; 3] {
        values.sort_unstable_by(f64::total_cmp);
        [50, 95, 99].map(|p| {
            values
                .get(values.len() * p / 100)
                .copied()
                .unwrap_or(f64::NAN)
        })
    }

    fn report(label: &str, frames: &[Frame], start_ms: f64, tick: u64) {
        println!("{}", metrics(label, frames, start_ms, tick));
    }

    // Inspect the shortest run of complete frames spanning at least five
    // seconds up to every frame boundary. A sustained dip can otherwise
    // hide across two adjacent reporting windows.
    fn slowest_window(frames: &[Frame]) -> Option<(f64, f64)> {
        let (mut first, mut start_ms, mut duration) = (0, 0., 0.);
        let mut worst = None;
        for (last, frame) in frames.iter().enumerate() {
            duration += frame.ms;
            if duration < WINDOW_MS {
                continue;
            }
            while duration - frames[first].ms >= WINDOW_MS {
                duration -= frames[first].ms;
                start_ms += frames[first].ms;
                first += 1;
            }
            let fps = (last + 1 - first) as f64 * 1000. / duration;
            if worst.is_none_or(|(prior, _)| fps < prior) {
                worst = Some((fps, start_ms / 1000.));
            }
        }
        worst
    }

    fn metrics(label: &str, frames: &[Frame], start_ms: f64, tick: u64) -> String {
        let n = frames.len();
        let size = frames[0].size;
        let (x, z, yaw) = frames[n - 1].pose;
        let resized = frames.iter().any(|frame| frame.size != size);
        let players = frames.iter().map(|f| f.players).min().unwrap();
        let occlusion_n = frames.iter().filter(|f| f.occlusion).count();
        let elapsed = frames.iter().map(|f| f.ms).sum::<f64>();
        let max = frames.iter().map(|f| f.ms).fold(0., f64::max);
        let over = |budget| frames.iter().filter(|frame| frame.ms > budget).count();
        let [p50, p95, p99] = percentiles(frames.iter().map(|frame| frame.ms).collect());
        let [c50, c95, c99] = percentiles(frames.iter().map(|frame| frame.cpu_ms).collect());
        let waits: Vec<_> = frames.iter().filter_map(|f| f.queue_wait_ms).collect();
        let wait_n = waits.len();
        let [q50, q95, q99] = percentiles(waits);
        let gpu = frames.iter().filter_map(|f| f.gpu_ms).collect::<Vec<_>>();
        let gpu_n = gpu.len();
        let [g50, g95, g99] = percentiles(gpu);
        let camera = frames
            .iter()
            .filter_map(|f| f.camera_gpu_ms)
            .collect::<Vec<_>>();
        let camera_n = camera.len();
        let [v50, v95, v99] = percentiles(camera);
        let rolling = if label == "lab_frame_total"
            && let Some((fps, begin)) = slowest_window(frames)
        {
            format!(" rolling_fps={fps:.3} rolling_start_s={begin:.3}")
        } else {
            String::new()
        };
        format!(
            "{label} start_s={:.3} end_s={:.3} n={n} fps={:.3} p50={p50:.3} p95={p95:.3} p99={p99:.3} max={max:.3} \
            missed={} over33={} over50={} width={} height={} offscreen={} resized={} players={players} tick={tick} \
            cpu_p50={c50:.3} cpu_p95={c95:.3} cpu_p99={c99:.3} gpu_p50={g50:.3} gpu_p95={g95:.3} gpu_p99={g99:.3} gpu_n={gpu_n} \
            camera_gpu_p50={v50:.3} camera_gpu_p95={v95:.3} camera_gpu_p99={v99:.3} camera_gpu_n={camera_n} \
            queue_wait_p50={q50:.3} queue_wait_p95={q95:.3} queue_wait_p99={q99:.3} queue_wait_n={wait_n} \
            occlusion_n={occlusion_n} x={x:.3} z={z:.3} yaw={yaw:.3}{rolling}",
            start_ms / 1000.,
            (start_ms + elapsed) / 1000.,
            n as f64 * 1000. / elapsed,
            over(1000. / 60.),
            over(1000. / 30.),
            over(50.),
            size.x,
            size.y,
            u8::from(offscreen()),
            u8::from(resized),
        )
    }

    #[cfg(test)]
    mod tests {
        use super::*;

        fn frame(ms: f64) -> Frame {
            Frame {
                ms,
                cpu_ms: 1.,
                queue_wait_ms: None,
                gpu_ms: None,
                camera_gpu_ms: None,
                occlusion: false,
                players: 4,
                size: UVec2::new(1280, 720),
                pose: (0., 0., 0.),
            }
        }

        #[test]
        fn reports_the_interval_budget_and_missing_gpu_honestly() {
            let mut frames = [1000. / 60., 16.67, 1000. / 30., 50., 51.].map(frame);
            let line = metrics("lab_frame_total", &frames, 0., 75);
            assert!(line.contains("missed=4 over33=2 over50=1"));
            assert!(line.contains("resized=0 players=4 tick=75"));
            assert!(line.contains("occlusion_n=0 "));
            assert!(line.contains("gpu_p50=NaN gpu_p95=NaN gpu_p99=NaN gpu_n=0"));
            frames[2].size = UVec2::new(2560, 1440);
            frames[2].players = 3;
            frames[3].gpu_ms = Some(4.125);
            frames[3].camera_gpu_ms = Some(7.125);
            frames[3].occlusion = true;
            frames[3].queue_wait_ms = Some(0.625);
            let line = metrics("lab_frame_total", &frames, 0., 75);
            assert!(line.contains("resized=1 players=3"));
            assert!(line.contains("occlusion_n=1 "));
            assert!(line.contains("gpu_p50=4.125 gpu_p95=4.125 gpu_p99=4.125 gpu_n=1"));
            assert!(line.contains("camera_gpu_p95=7.125 camera_gpu_p99=7.125 camera_gpu_n=1"));
            assert!(line.contains("queue_wait_p95=0.625 queue_wait_p99=0.625 queue_wait_n=1"));
        }

        #[test]
        fn queue_wait_counts_each_completion_at_most_once() {
            let read = QueueWait::default();
            let write = read.clone();
            assert_eq!(read.take_ms(), None);
            write.publish(std::time::Duration::ZERO);
            assert_eq!(read.take_ms(), Some(0.));
            write.publish(std::time::Duration::from_micros(1500));
            assert_eq!(read.take_ms(), Some(1.5));
            assert_eq!(read.take_ms(), None);
        }

        #[test]
        fn finds_a_sustained_dip_across_reporting_boundaries() {
            let frames = (0..750)
                .map(|i| frame(if (250..500).contains(&i) { 20. } else { 10. }))
                .collect::<Vec<_>>();
            assert_eq!(slowest_window(&frames[..374]), None);
            assert_eq!(slowest_window(&frames[..375]), Some((75., 0.)));
            assert_eq!(slowest_window(&frames[375..]), Some((75., 0.)));
            let line = metrics("lab_frame_total", &frames, 0., 300);
            assert!(line.contains("rolling_fps=50.000 rolling_start_s=2.500"));
        }

        #[test]
        fn retains_every_window_and_the_final_partial_interval() {
            let mut timeline = Timeline::default();
            for _ in 0..33_001 {
                timeline.push(frame(10.), 0);
            }
            assert_eq!(timeline.first, 33_000);
            assert_eq!(timeline.window_ms, 10.);
            timeline.flush(10_000);
            assert_eq!(timeline.start_ms, 330_010.);
            let line = metrics("lab_frame_total", &timeline.frames, 0., 10_000);
            assert!(line.contains("start_s=0.000 end_s=330.010 n=33001 fps=100.000"));
        }
    }

    #[derive(Resource, Default)]
    pub(super) struct Samples {
        pub(super) start: Option<Instant>,
        pub(super) main_ms: f64,
        pub(super) profile_ms: f64,
        quality: Option<String>,
        timeline: Timeline,
        first_render: bool,
        last_render: Option<Instant>,
        values: BTreeMap<String, Vec<f64>>,
    }

    impl Samples {
        fn add(&mut self, name: &str, value: f64) {
            if let Some(values) = self.values.get_mut(name) {
                values.push(value);
            } else {
                self.values.insert(name.into(), vec![value]);
            }
        }
    }

    pub(super) fn begin(mut samples: ResMut<Samples>) {
        samples.start = Some(Instant::now());
    }

    pub(super) fn reported(mut samples: ResMut<Samples>) {
        samples.profile_ms =
            samples.start.unwrap().elapsed().as_secs_f64() * 1000. - samples.main_ms;
    }

    pub(super) fn end(
        game: Res<Game>,
        time: Res<Time<Real>>,
        diagnostics: Res<DiagnosticsStore>,
        wait: Res<QueueWait>,
        status: Option<Res<crate::depth::Status>>,
        camera: Single<&Camera, With<Camera3d>>,
        mut samples: ResMut<Samples>,
        mut exit: MessageReader<AppExit>,
    ) {
        samples.main_ms = samples.start.unwrap().elapsed().as_secs_f64() * 1000.;
        let elapsed = game.start.elapsed().as_secs_f64();
        if !samples.first_render
            && diagnostics
                .iter()
                .any(|d| d.path().as_str().starts_with("render/") && d.measurement().is_some())
        {
            println!("lab_first_render after_join_ms={:.3}", elapsed * 1000.);
            samples.first_render = true;
        }
        let queue_wait_ms = wait.take_ms();
        let update = samples.start.unwrap().elapsed().as_secs_f64() * 1000.;
        // The main schedule can be a frame ahead of render. The tick
        // alone cannot match a hitch to the render interval that caused
        // it, especially while the boat is moving during startup.
        let interval_ms = time.delta_secs_f64() * 1000.;
        if interval_ms > 1000. / 60.
            && let Some(stamp) = time.last_update()
        {
            let pos = game.view.players[game.id].body.pos;
            let clock_ms = stamp.saturating_duration_since(game.start).as_secs_f64() * 1000.;
            println!(
                "lab_miss tick={} x={:.3} z={:.3} yaw={:.3} ms={interval_ms:.6} \
                 clock_ms={clock_ms:.6} measured={}",
                game.view.tick,
                pos.x,
                pos.z,
                game.yaw,
                u8::from(elapsed > 2.)
            );
        }
        if elapsed <= 2. || time.delta().is_zero() {
            return;
        }
        let occlusion = status.is_some_and(|s| s.active());
        // The renderer can finish compiling after startup. Pair the settings
        // with the first measured frame and count any later changes below.
        if let Some(quality) = samples.quality.take() {
            println!("lab_quality {quality} occlusion={occlusion}");
        }
        samples.add("main_schedule_ms", update);
        samples.add("frame_interval_ms", interval_ms);
        // Bevy stamps a whole batch together. GPU results can arrive late,
        // so count new measurements once, never repeat a stale value.
        let mut gpu_ms = None;
        let mut camera_gpu_ms = None;
        let mut latest = samples.last_render;
        for d in diagnostics.iter() {
            let path = d.path().as_str();
            if !path.starts_with("render/") {
                continue;
            }
            if let Some(m) = d.measurement()
                && Some(m.time) > samples.last_render
            {
                if m.value > 0. && m.value.is_finite() {
                    if path == CAMERA_GPU {
                        camera_gpu_ms = Some(m.value);
                    } else if path.ends_with(OPAQUE_GPU) || path.ends_with(OPAQUE_COMMANDS) {
                        gpu_ms = Some(m.value);
                    }
                }
                samples.add(path, m.value);
                latest = latest.max(Some(m.time));
            }
        }
        samples.last_render = latest;
        let tick = game.view.tick;
        let pos = game.view.players[game.id].body.pos;
        let finished = exit.read().next().is_some();
        samples.timeline.push(
            Frame {
                ms: interval_ms,
                cpu_ms: update,
                queue_wait_ms,
                gpu_ms,
                camera_gpu_ms,
                occlusion,
                players: game.view.players.iter().filter(|p| p.online).count(),
                size: camera.physical_viewport_size().unwrap_or_default(),
                pose: (pos.x, pos.z, game.yaw),
            },
            tick,
        );
        // A long tour can pass a diagnostics chunk boundary. Preserve
        // the complete tour, while bounding unlimited interactive profiles.
        if !finished && samples.values["frame_interval_ms"].len() < 32_768 {
            return;
        }
        if finished || game.mode.is_empty() {
            samples.timeline.finish(tick);
        }
        for (name, mut values) in std::mem::take(&mut samples.values) {
            values.sort_unstable_by(f64::total_cmp);
            let n = values.len();
            println!(
                "profile {name} n={n} p50={:.3} p95={:.3} p99={:.3}",
                values[n / 2],
                values[n * 95 / 100],
                values[n * 99 / 100]
            );
        }
    }
}
