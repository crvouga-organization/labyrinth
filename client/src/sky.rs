//! Scenery beyond the orchard. Only the light owner sets the time of day.
use bevy::{
    prelude::*,
    render::render_resource::{AsBindGroup, ShaderType},
    shader::ShaderRef,
};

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

// Keep the first vector identical to the one used for shadows and the sea.
#[derive(Clone, Copy, Default, Debug, PartialEq, ShaderType)]
pub(super) struct SkyLight {
    pub front: Vec4,
    pub air: Vec4,
}

#[derive(Asset, TypePath, AsBindGroup, Clone)]
struct Sky {
    #[uniform(0)]
    light: SkyLight,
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

fn backdrop(
    clouds: Res<CloudMap>,
    mut commands: Commands,
    mut meshes: ResMut<Assets<Mesh>>,
    mut skies: ResMut<Assets<Sky>>,
) {
    let sky = Sky {
        light: SkyLight::default(),
        clouds: clouds.0.clone(),
    };
    let shell = Mesh::from(Cuboid::from_size(Vec3::splat(4100.)))
        .with_inverted_winding()
        .expect("indexed sky faces");
    commands.spawn((Mesh3d(meshes.add(shell)), MeshMaterial3d(skies.add(sky))));
}

fn follow(
    lighting: Res<super::light::Lighting>,
    mut skies: ResMut<Assets<Sky>>,
    camera: Single<&Transform, With<Camera3d>>,
    mut sky: Single<&mut Transform, (With<MeshMaterial3d<Sky>>, Without<Camera3d>)>,
) {
    if sky.translation != camera.translation {
        sky.translation = camera.translation;
    }
    if skies.iter().any(|(_, sky)| sky.light != lighting.sky) {
        for (_, sky) in skies.iter_mut() {
            sky.light = lighting.sky;
        }
    }
}
