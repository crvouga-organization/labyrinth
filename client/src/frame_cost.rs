//! Set LAB_FRAME_COST=1 to profile a native walk or interactive launch.
//! LAB_OFFSCREEN=1 renders to a native GPU texture without a window or
//! speakers. Compare only to other offscreen runs (no compositor or vsync).
//! LAB_RETINA=1 requests a 2× physical offscreen surface.
//! Render spans overlap. Keep their timings separate from the frame interval.
use bevy::{
    app::{PluginGroupBuilder, ScheduleRunnerPlugin},
    camera::RenderTarget,
    prelude::*,
    render::render_resource::{TextureFormat, TextureUsages},
    window::ExitCondition,
    winit::WinitPlugin,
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
                .init_resource::<native::Samples>()
                .add_systems(First, native::begin)
                .add_systems(Last, native::end);
        }
    }

    fn finish(&self, app: &mut App) {
        if app.is_plugin_added::<bevy::render::diagnostic::RenderDiagnosticsPlugin>() {
            boundaries::install(app);
        }
    }
}

// Apple GPUs can timestamp command boundaries without supporting queries
// inside the active draw pass. In that case bracket Bevy's opaque command
// buffer in the same queue, keeping the actual draw calls unchanged.
mod boundaries {
    use bevy::{
        app::App,
        core_pipeline::core_3d::graph::{Core3d, Node3d},
        ecs::world::World,
        render::{
            RenderApp,
            diagnostic::RecordDiagnostics,
            render_graph::{Node, NodeRunError, RenderGraph, RenderGraphContext, RenderLabel},
            renderer::{RenderContext, RenderDevice},
            settings::WgpuFeatures,
        },
    };

    #[derive(Clone, Copy, Debug, Hash, PartialEq, Eq, RenderLabel)]
    enum Edge {
        Start,
        End,
    }

    pub(super) fn install(app: &mut App) {
        let Some(render) = app.get_sub_app_mut(RenderApp) else {
            return;
        };
        let features = render.world().resource::<RenderDevice>().features();
        if features.contains(WgpuFeatures::TIMESTAMP_QUERY_INSIDE_PASSES)
            || !features.contains(WgpuFeatures::TIMESTAMP_QUERY_INSIDE_ENCODERS)
        {
            return;
        }
        let mut graph = render.world_mut().resource_mut::<RenderGraph>();
        let Some(core) = graph.get_sub_graph_mut(Core3d) else {
            return;
        };
        core.add_node(Edge::Start, Edge::Start);
        core.add_node(Edge::End, Edge::End);
        core.add_node_edges((
            Node3d::StartMainPass,
            Edge::Start,
            Node3d::MainOpaquePass,
            Edge::End,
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
                Self::Start => {
                    timer.begin_time_span(context.command_encoder(), "opaque_commands".into())
                }
                Self::End => timer.end_time_span(context.command_encoder()),
            }
            Ok(())
        }
    }
}

mod native {
    use super::*;
    use crate::Game;
    use bevy::diagnostic::DiagnosticsStore;
    use std::{collections::BTreeMap, time::Instant};

    const OPAQUE_GPU: &str = "render/main_opaque_pass_3d/elapsed_gpu";
    const OPAQUE_COMMANDS: &str = "render/opaque_commands/elapsed_gpu";
    const WINDOW_MS: f64 = 5_000.;

    // Frame intervals and GPU diagnostics are independent streams. A GPU
    // batch may arrive late or be unsupported. Never substitute a CPU time.
    struct Frame {
        ms: f64,
        cpu_ms: f64,
        gpu_ms: Option<f64>,
        players: usize,
        size: UVec2,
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

    fn metrics(label: &str, frames: &[Frame], start_ms: f64, tick: u64) -> String {
        let n = frames.len();
        let size = frames[0].size;
        let resized = frames.iter().any(|frame| frame.size != size);
        let players = frames.iter().map(|f| f.players).min().unwrap();
        let elapsed = frames.iter().map(|f| f.ms).sum::<f64>();
        let max = frames.iter().map(|f| f.ms).fold(0., f64::max);
        let over = |budget| frames.iter().filter(|frame| frame.ms > budget).count();
        let [p50, p95, p99] = percentiles(frames.iter().map(|frame| frame.ms).collect());
        let [c50, c95, c99] = percentiles(frames.iter().map(|frame| frame.cpu_ms).collect());
        let gpu = frames.iter().filter_map(|f| f.gpu_ms).collect::<Vec<_>>();
        let gpu_n = gpu.len();
        let [g50, g95, g99] = percentiles(gpu);
        format!(
            "{label} start_s={:.3} end_s={:.3} n={n} fps={:.3} p50={p50:.3} p95={p95:.3} p99={p99:.3} max={max:.3} \
            missed={} over33={} over50={} width={} height={} offscreen={} resized={} players={players} tick={tick} \
            cpu_p50={c50:.3} cpu_p95={c95:.3} cpu_p99={c99:.3} gpu_p50={g50:.3} gpu_p95={g95:.3} gpu_p99={g99:.3} gpu_n={gpu_n}",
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
                gpu_ms: None,
                players: 4,
                size: UVec2::new(1280, 720),
            }
        }

        #[test]
        fn reports_the_interval_budget_and_missing_gpu_honestly() {
            let mut frames = [1000. / 60., 16.67, 1000. / 30., 50., 51.].map(frame);
            let line = metrics("lab_frame_total", &frames, 0., 75);
            assert!(line.contains("missed=4 over33=2 over50=1"));
            assert!(line.contains("resized=0 players=4 tick=75"));
            assert!(line.contains("gpu_p50=NaN gpu_p95=NaN gpu_p99=NaN gpu_n=0"));
            frames[2].size = UVec2::new(2560, 1440);
            frames[2].players = 3;
            frames[3].gpu_ms = Some(4.125);
            let line = metrics("lab_frame_total", &frames, 0., 75);
            assert!(line.contains("resized=1 players=3"));
            assert!(line.contains("gpu_p50=4.125 gpu_p95=4.125 gpu_p99=4.125 gpu_n=1"));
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
        start: Option<Instant>,
        timeline: Timeline,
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

    pub(super) fn end(
        game: Res<Game>,
        time: Res<Time<Real>>,
        diagnostics: Res<DiagnosticsStore>,
        camera: Single<&Camera, With<Camera3d>>,
        mut samples: ResMut<Samples>,
        mut exit: MessageReader<AppExit>,
    ) {
        if game.start.elapsed().as_secs_f32() <= 2. || time.delta().is_zero() {
            return;
        }
        let update = samples.start.unwrap().elapsed().as_secs_f64() * 1000.;
        samples.add("main_schedule_ms", update);
        samples.add("frame_interval_ms", time.delta_secs_f64() * 1000.);
        // Bevy stamps a whole batch together. GPU results can arrive late,
        // so count new measurements once, never repeat a stale value.
        let mut gpu_ms = None;
        let mut latest = samples.last_render;
        for d in diagnostics.iter() {
            let path = d.path().as_str();
            if !path.starts_with("render/") {
                continue;
            }
            if let Some(m) = d.measurement()
                && Some(m.time) > samples.last_render
            {
                if matches!(path, OPAQUE_GPU | OPAQUE_COMMANDS)
                    && m.value > 0.
                    && m.value.is_finite()
                {
                    gpu_ms = Some(m.value);
                }
                samples.add(path, m.value);
                latest = latest.max(Some(m.time));
            }
        }
        samples.last_render = latest;
        let tick = game.view.tick;
        let finished = exit.read().next().is_some();
        samples.timeline.push(
            Frame {
                ms: time.delta_secs_f64() * 1000.,
                cpu_ms: update,
                gpu_ms,
                players: game.view.players.iter().filter(|p| p.online).count(),
                size: camera.physical_viewport_size().unwrap_or_default(),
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
