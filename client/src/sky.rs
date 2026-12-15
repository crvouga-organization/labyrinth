//! Scenery beyond the orchard. Only the light owner sets the time of day.
use bevy::{prelude::*, render::render_resource::AsBindGroup, shader::ShaderRef};

pub(super) struct SkyPlugin;

impl Plugin for SkyPlugin {
    fn build(&self, app: &mut App) {
        app.add_plugins(MaterialPlugin::<Sky> {
            shadows_enabled: false,
            prepass_enabled: false,
            ..default()
        })
        .add_systems(Startup, backdrop)
        .add_systems(PostUpdate, follow.before(TransformSystems::Propagate));
    }
}

#[derive(Asset, TypePath, AsBindGroup, Clone)]
struct Sky {
    #[uniform(0)]
    banks: [Vec4; 8],
}

impl Material for Sky {
    fn fragment_shader() -> ShaderRef {
        "sky.wgsl".into()
    }
}

fn backdrop(
    mut commands: Commands,
    mut meshes: ResMut<Assets<Mesh>>,
    mut skies: ResMut<Assets<Sky>>,
) {
    // Clockwise from the mill to the belfry and back. Keep the western ridge
    // quiet. Each profile gives an offset, base elevation, signed width and rise.
    let sky = Sky {
        banks: [
            Vec4::new(-0.065, 0.324, 0.40, 0.201),
            Vec4::new(0.044, 0.271, -0.38, 0.335),
            Vec4::new(-0.118, 0.374, 0.31, 0.074),
            Vec4::new(0.046, 0.303, 0.40, 0.214),
            Vec4::new(0.107, 0.336, -0.33, 0.147),
            Vec4::new(-0.027, 0.284, 0.44, 0.303),
            Vec4::new(-0.125, 0.241, 0.28, 0.112),
            Vec4::new(0.082, 0.404, -0.37, 0.157),
        ],
    };
    // Sample by view direction, so even the nearest bank has no parallax.
    let shell = Mesh::from(Cuboid::from_size(Vec3::splat(1110.)))
        .with_inverted_winding()
        .expect("indexed sky faces");
    commands.spawn((Mesh3d(meshes.add(shell)), MeshMaterial3d(skies.add(sky))));
}

fn follow(
    camera: Single<&Transform, With<Camera3d>>,
    mut sky: Single<&mut Transform, (With<MeshMaterial3d<Sky>>, Without<Camera3d>)>,
) {
    sky.translation = camera.translation;
}
