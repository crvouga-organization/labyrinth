//! Keep the ordinary depth prepass while the render
//! app compiles Bevy's two mesh preprocessing pipelines.
use bevy::{
    core_pipeline::{
        experimental::mip_generation::{ViewDepthPyramid, ViewDownsampleDepthBindGroup},
        prepass::DepthPrepass,
    },
    pbr::{PhasePreprocessBindGroups, PreprocessBindGroups, PreprocessPipelines},
    prelude::*,
    render::{
        Render, RenderApp, RenderSystems, camera::ExtractedCamera,
        experimental::occlusion_culling::OcclusionCulling, render_resource::PipelineCache,
        view::NoIndirectDrawing,
    },
};
use std::sync::{
    Arc,
    atomic::{AtomicBool, Ordering},
};

#[derive(Resource, Clone, Copy, Debug, PartialEq, Eq)]
pub(super) enum Mode {
    Off,
    Prepass,
    Cull,
}

fn choose(driver: &str, requested: Option<&str>) -> Mode {
    match requested {
        Some("0") => Mode::Off,
        Some("1") => Mode::Prepass,
        Some("2") => Mode::Cull,
        // The repeated native trials cover Mesa's Radeon Vulkan path.
        // Other drivers keep their current policy until measured, particularly
        // tile-based renderers that already reject hidden fragments on chip.
        _ if driver.eq_ignore_ascii_case("radv") => Mode::Cull,
        _ => Mode::Off,
    }
}

pub(super) struct OcclusionPlugin;

impl Plugin for OcclusionPlugin {
    fn build(&self, _: &mut App) {}

    fn finish(&self, app: &mut App) {
        // RenderPlugin publishes the adapter when it finishes initialization.
        let driver = app
            .world()
            .get_resource::<bevy::render::renderer::RenderAdapterInfo>()
            .map_or("", |info| info.driver.as_str());
        let mode = choose(driver, std::env::var("LAB_DEPTH").ok().as_deref());
        app.insert_resource(mode);
        if mode != Mode::Cull {
            return;
        }
        let Some(render) = app.get_sub_app_mut(RenderApp) else {
            return;
        };
        // Extracted camera settings now include Bevy's own indirect-draw
        // capability check. ManageViews must see our choice for this frame.
        render.add_systems(Render, configure.in_set(RenderSystems::PrepareMeshes));
        if std::env::var("LAB_FRAME_COST").as_deref() == Ok("1") {
            let status = Status::default();
            render
                .insert_resource(status.clone())
                .add_systems(Render, observe.in_set(RenderSystems::Cleanup));
            app.insert_resource(status);
        }
    }
}

#[derive(Component)]
struct Managed;

type Eligible = (
    With<Camera3d>,
    With<ExtractedCamera>,
    With<DepthPrepass>,
    Without<NoIndirectDrawing>,
);

fn configure(
    mut commands: Commands,
    pipelines: Option<Res<PreprocessPipelines>>,
    cache: Res<PipelineCache>,
    cameras: Query<Entity, Eligible>,
    managed: Query<Entity, With<Managed>>,
) {
    // In Bevy 0.17.3 the late pass can leave an open diagnostics span
    // when its pipeline is still compiling. A queued ID alone is insufficient.
    let ready = pipelines.is_some_and(|p| {
        [
            p.early_gpu_occlusion_culling_preprocess.pipeline_id,
            p.late_gpu_occlusion_culling_preprocess.pipeline_id,
        ]
        .into_iter()
        .all(|id| id.is_some_and(|id| cache.get_compute_pipeline(id).is_some()))
    });

    // Render entities persist across extractions. Retire our own state if
    // the camera becomes inactive or either pipeline has been invalidated.
    for entity in &managed {
        if !ready || !cameras.contains(entity) {
            commands.entity(entity).remove::<(
                Managed,
                OcclusionCulling,
                ViewDepthPyramid,
                ViewDownsampleDepthBindGroup,
            )>();
        }
    }
    if ready {
        for entity in &cameras {
            if !managed.contains(entity) {
                commands.entity(entity).insert((Managed, OcclusionCulling));
            }
        }
    }
}

// Report the last submitted view, including a fallback to frustum culling
// while the new camera's depth pyramid or previous view is unavailable.
#[derive(Clone, Default, Resource)]
pub(super) struct Status(Arc<AtomicBool>);

impl Status {
    pub(super) fn active(&self) -> bool {
        self.0.load(Ordering::Relaxed)
    }
}

fn observe(status: Res<Status>, cameras: Query<&PreprocessBindGroups, With<Managed>>) {
    let active = cameras.iter().any(|groups| {
        groups.values().any(|phase| {
            matches!(
                phase,
                PhasePreprocessBindGroups::IndirectOcclusionCulling { .. }
            )
        })
    });
    status.0.store(active, Ordering::Relaxed);
}

#[test]
fn unmeasured_adapters_keep_their_existing_path_and_trials_can_isolate_each_pass() {
    assert_eq!(choose("radv", None), Mode::Cull);
    for driver in ["", "Metal", "Honeykrisp", "other"] {
        assert_eq!(choose(driver, None), Mode::Off);
    }
    assert_eq!(choose("radv", Some("0")), Mode::Off);
    assert_eq!(choose("radv", Some("1")), Mode::Prepass);
    assert_eq!(choose("Metal", Some("2")), Mode::Cull);
}
