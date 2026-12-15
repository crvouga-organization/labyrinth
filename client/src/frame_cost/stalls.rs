//! Wall times for individual render intervals, including startup. The main
//! schedule overlaps the previous render. Its tick can advance before Bevy
//! consumes the timestamp sent at the end of render_system.
use super::native::Samples;
use crate::{Game, wild};
use bevy::{
    prelude::*,
    render::{
        Extract, ExtractSchedule, Render, RenderApp, RenderSystems as Stage,
        mesh::RenderMesh,
        render_asset::{ExtractedAssets, RenderAsset},
        render_graph::{Node, NodeRunError, RenderGraph, RenderGraphContext, RenderLabel},
        render_resource::{CachedPipelineState, PipelineCache, PipelineDescriptor},
        renderer::RenderContext,
    },
};
use std::time::{Duration, Instant};

pub(super) fn install(app: &mut App) {
    let Some(render) = app.get_sub_app_mut(RenderApp) else {
        return;
    };
    render
        .init_resource::<Probe>()
        .add_systems(ExtractSchedule, source)
        .add_systems(
            Render,
            (
                assets
                    .after(Stage::ExtractCommands)
                    .before(Stage::PrepareAssets),
                prepared
                    .after(Stage::PrepareAssets)
                    .before(Stage::PrepareMeshes),
                pipelines.after(Stage::Prepare).before(Stage::Render),
                submitted.after(Stage::Render).before(Stage::Cleanup),
                report.in_set(Stage::PostCleanup),
            ),
        );
    render
        .world_mut()
        .resource_mut::<RenderGraph>()
        .add_node(GraphStart, GraphStart);
}

#[derive(Resource, Default)]
pub(super) struct Probe {
    join: Option<Instant>,
    frame: u64,
    tick: u64,
    resident: bool,
    residency_changed: bool,
    main_start_ms: f64,
    main_ms: f64,
    profile_ms: f64,
    meshes: usize,
    mesh_bytes: usize,
    total_before: usize,
    pending_before: Vec<usize>,
    // Timestamps in ms from join. The previous frame's marker and poll
    // follow its timestamp, so those costs belong to the next interval.
    previous: f64,
    extracted: f64,
    assets: f64,
    prepared: f64,
    pipelines: f64,
    graph: f64,
    submitted: f64,
    marker_ms: f64,
    poll_ms: f64,
    prior_marker_ms: f64,
    prior_poll_ms: f64,
    log_ms: f64,
}

impl Probe {
    fn now(&self) -> f64 {
        self.join
            .map_or(f64::NAN, |join| join.elapsed().as_secs_f64() * 1000.)
    }

    fn advance(&mut self, resident: bool) {
        self.frame += 1;
        self.residency_changed = self.resident != resident;
        self.resident = resident;
        self.previous = if self.frame == 1 {
            f64::NAN
        } else {
            self.submitted
        };
        self.prior_marker_ms = if self.frame == 1 {
            f64::NAN
        } else {
            self.marker_ms
        };
        self.prior_poll_ms = if self.frame == 1 {
            f64::NAN
        } else {
            self.poll_ms
        };
        self.graph = f64::NAN;
        self.marker_ms = f64::NAN;
        self.poll_ms = f64::NAN;
    }

    pub(super) fn marker(&mut self, submit: Duration, poll: Option<Duration>) {
        self.marker_ms = submit.as_secs_f64() * 1000.;
        self.poll_ms = poll.map_or(f64::NAN, |v| v.as_secs_f64() * 1000.);
    }

    fn interesting(&self, total: usize, pending: usize) -> bool {
        self.frame <= 20
            || self.residency_changed
            || self.submitted - self.previous > 1000. / 60.
            || total != self.total_before
            || pending != self.pending_before.len()
    }
}

fn source(
    mut p: ResMut<Probe>,
    game: Extract<Res<Game>>,
    samples: Extract<Res<Samples>>,
    ready: Extract<Option<Res<wild::Ready>>>,
) {
    p.join = Some(game.start);
    p.tick = game.view.tick;
    p.advance(ready.is_some());
    p.extracted = p.now();
    p.main_start_ms = samples.start.map_or(f64::NAN, |start| {
        start.saturating_duration_since(game.start).as_secs_f64() * 1000.
    });
    p.main_ms = samples.main_ms;
    p.profile_ms = samples.profile_ms;
}

// Count vertex and index input to the allocator. This excludes textures,
// buffer padding and copies when growing a slab.
fn assets(mut p: ResMut<Probe>, meshes: Res<ExtractedAssets<RenderMesh>>) {
    p.meshes = meshes.extracted.len();
    p.mesh_bytes = meshes
        .extracted
        .iter()
        .filter_map(|(_, mesh)| RenderMesh::byte_len(mesh))
        .sum();
    p.assets = p.now();
}

fn prepared(mut p: ResMut<Probe>) {
    p.prepared = p.now();
}

fn pipelines(mut p: ResMut<Probe>, cache: Res<PipelineCache>) {
    p.total_before = cache.pipelines().count();
    p.pending_before.clear();
    p.pending_before.extend(cache.waiting_pipelines());
    p.pipelines = p.now();
}

// Bevy 0.17.3 chains its private pipeline queue processor directly before
// render_system. On macOS that processor blocks on creation. Graph update
// is the first public hook afterwards. The window includes scheduling and
// graph setup, so treat a long window as evidence only alongside new IDs.
#[derive(Debug, Clone, Copy, Hash, PartialEq, Eq, RenderLabel)]
struct GraphStart;

impl Node for GraphStart {
    fn update(&mut self, world: &mut World) {
        let mut p = world.resource_mut::<Probe>();
        p.graph = p.now();
    }

    fn run<'w>(
        &self,
        _: &mut RenderGraphContext,
        _: &mut RenderContext<'w>,
        _: &'w World,
    ) -> Result<(), NodeRunError> {
        Ok(())
    }
}

fn submitted(mut p: ResMut<Probe>) {
    p.submitted = p.now();
}

fn report(mut p: ResMut<Probe>, cache: Res<PipelineCache>) {
    let prior_log_ms = std::mem::take(&mut p.log_ms);
    let total = cache.pipelines().count();
    let pending = cache.waiting_pipelines().count();
    if !p.interesting(total, pending) {
        return;
    }
    let start = Instant::now();
    let ready = cache
        .pipelines()
        .filter(|item| matches!(item.state, CachedPipelineState::Ok(_)))
        .count();
    println!(
        "lab_render frame={} tick={} after_join_ms={:.6} interval_ms={:.3} resident={} \
         main_start_ms={:.3} extract_at_ms={:.3} graph_at_ms={:.6} \
         main_ms={:.3} profile_ms={:.3} gap_ms={:.3} assets_ms={:.3} meshes={} mesh_bytes={} \
         prepare_ms={:.3} pipeline_window_ms={:.3} graph_ms={:.3} \
         pipelines_before={} pending_before={} pipelines={total} pending={pending} ready={ready} \
         prior_log_ms={prior_log_ms:.3} prior_marker_ms={:.3} prior_poll_ms={:.3} marker_ms={:.3} poll_ms={:.3}",
        p.frame,
        p.tick,
        p.submitted,
        p.submitted - p.previous,
        u8::from(p.resident),
        p.main_start_ms,
        p.extracted,
        p.graph,
        p.main_ms,
        p.profile_ms,
        p.assets - p.previous,
        p.prepared - p.assets,
        p.meshes,
        p.mesh_bytes,
        p.pipelines - p.prepared,
        p.graph - p.pipelines,
        p.submitted - p.graph,
        p.total_before,
        p.pending_before.len(),
        p.prior_marker_ms,
        p.prior_poll_ms,
        p.marker_ms,
        p.poll_ms,
    );
    for (id, pipeline) in cache.pipelines().enumerate() {
        if (id < p.total_before && !p.pending_before.contains(&id))
            || !matches!(pipeline.state, CachedPipelineState::Ok(_))
        {
            continue;
        }
        let (label, shader, fragment, defs) = match &pipeline.descriptor {
            PipelineDescriptor::RenderPipelineDescriptor(d) => (
                &d.label,
                &d.vertex.shader,
                d.fragment.as_ref().and_then(|f| f.shader.path()),
                &d.vertex.shader_defs,
            ),
            PipelineDescriptor::ComputePipelineDescriptor(d) => {
                (&d.label, &d.shader, None, &d.shader_defs)
            }
        };
        println!(
            "lab_pipeline frame={} id={id} label={:?} shader={:?} fragment={fragment:?} masked={} uv={} prepass={}",
            p.frame,
            label.as_deref().unwrap_or("unnamed"),
            shader.path(),
            u8::from(defs.contains(&"MAY_DISCARD".into())),
            u8::from(defs.contains(&"VERTEX_UVS_A".into())),
            u8::from(defs.contains(&"PREPASS_PIPELINE".into())),
        );
    }
    p.log_ms = start.elapsed().as_secs_f64() * 1000.;
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn marker_follows_submission_and_is_counted_in_the_next_interval_only() {
        let mut p = Probe::default();
        p.advance(false);
        assert!(p.previous.is_nan() && p.prior_poll_ms.is_nan());
        p.submitted = 100.;
        p.marker(Duration::from_micros(750), Some(Duration::from_millis(19)));
        p.advance(true);
        assert_eq!(p.previous, 100.);
        assert_eq!(p.prior_marker_ms, 0.75);
        assert_eq!(p.prior_poll_ms, 19.);
        p.advance(true);
        assert!(p.prior_marker_ms.is_nan() && p.prior_poll_ms.is_nan());
    }

    #[test]
    fn warm_frames_are_quiet_until_residency_pipeline_or_budget_changes() {
        let mut p = Probe {
            frame: 20,
            resident: true,
            total_before: 3,
            ..default()
        };
        p.advance(true);
        p.submitted = 3.;
        assert!(!p.interesting(3, 0));
        assert!(p.interesting(4, 0));
        p.pending_before.push(1);
        assert!(p.interesting(3, 0));
        assert!(!p.interesting(3, 1));
        p.submitted = 17.;
        assert!(p.interesting(3, 1));
        p.advance(false);
        p.submitted += 3.;
        assert!(p.interesting(3, 1));
    }
}
