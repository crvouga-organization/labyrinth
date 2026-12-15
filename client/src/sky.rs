//! Scenery beyond the orchard. Only the light owner sets the time of day.
use bevy::{prelude::*, render::render_resource::AsBindGroup, shader::ShaderRef};

pub(super) struct SkyPlugin;

impl Plugin for SkyPlugin {
    fn build(&self, app: &mut App) {
        app.init_resource::<CloudMap>()
            .add_plugins(MaterialPlugin::<Sky> {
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
    front: Vec4,
    #[texture(1)]
    #[sampler(2)]
    clouds: Handle<Image>,
}

impl Material for Sky {
    fn fragment_shader() -> ShaderRef {
        "sky.wgsl".into()
    }
}

#[derive(Resource)]
pub(super) struct CloudMap(pub Handle<Image>);
impl FromWorld for CloudMap {
    fn from_world(world: &mut World) -> Self {
        let image = super::paint::tile::<512>(
            "cumulus",
            include_bytes!("../../content/current/cumulus.pack"),
            b"MILLc001",
            bevy::render::render_resource::TextureFormat::Rg8Unorm,
        );
        Self(world.resource_mut::<Assets<Image>>().add(image))
    }
}

// Offset in repeats, cloud base in metres, repeats per metre. The front
// travels with the meadow's prevailing wind, independent of camera motion.
pub(super) fn front(t: f32) -> Vec4 {
    Vec4::new(
        0.30 - t * 3.32 / 720.,
        0.41 - t * 1.62 / 720.,
        106.,
        1. / 720.,
    )
}

fn backdrop(
    clouds: Res<CloudMap>,
    mut commands: Commands,
    mut meshes: ResMut<Assets<Mesh>>,
    mut skies: ResMut<Assets<Sky>>,
) {
    let sky = Sky {
        front: front(0.),
        clouds: clouds.0.clone(),
    };
    let shell = Mesh::from(Cuboid::from_size(Vec3::splat(4100.)))
        .with_inverted_winding()
        .expect("indexed sky faces");
    commands.spawn((Mesh3d(meshes.add(shell)), MeshMaterial3d(skies.add(sky))));
}

fn follow(
    game: Res<super::Game>,
    mut skies: ResMut<Assets<Sky>>,
    camera: Single<&Transform, With<Camera3d>>,
    mut sky: Single<&mut Transform, (With<MeshMaterial3d<Sky>>, Without<Camera3d>)>,
) {
    if sky.translation != camera.translation {
        sky.translation = camera.translation;
    }
    let weather = front(game.view.tick as f32 / wire::HZ as f32);
    if skies.iter().any(|(_, sky)| sky.front != weather) {
        for (_, sky) in skies.iter_mut() {
            sky.front = weather;
        }
    }
}
