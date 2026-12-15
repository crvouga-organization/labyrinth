//! Upload precompiled geometry to Bevy without changing its frame or pigment.
use bevy::{
    asset::RenderAssetUsages, mesh::Indices, prelude::*, render::render_resource::PrimitiveTopology,
};
pub use lab_paint::*;
pub trait Upload {
    fn mesh(self) -> Mesh;
}
impl Upload for Paint {
    fn mesh(mut self) -> Mesh {
        let mut mesh = Mesh::new(
            PrimitiveTopology::TriangleList,
            RenderAssetUsages::RENDER_WORLD,
        );
        if !self.detail.is_empty() {
            self.detail.resize(self.points.len(), [0.; 2]);
            mesh.insert_attribute(Mesh::ATTRIBUTE_UV_0, self.detail);
        }
        mesh.with_inserted_attribute(Mesh::ATTRIBUTE_POSITION, self.points)
            .with_inserted_attribute(Mesh::ATTRIBUTE_NORMAL, self.normals)
            .with_inserted_attribute(Mesh::ATTRIBUTE_COLOR, self.colors)
            .with_inserted_indices(Indices::U32(self.indices))
    }
}
#[derive(Asset, bevy::render::render_resource::AsBindGroup, Reflect, Debug, Clone, Default)]
pub struct Gouache {
    #[uniform(100)]
    pub world_seconds: f32,
    #[texture(101)]
    #[sampler(102)]
    pub leafage: Handle<Image>,
    #[texture(103)]
    #[sampler(104)]
    pub clouds: Handle<Image>,
    #[uniform(105)]
    pub front: Vec4,
    #[texture(106, dimension = "2d_array")]
    #[sampler(107)]
    pub pigments: Handle<Image>,
    #[texture(108)]
    #[sampler(109)]
    pub daylight: Handle<Image>,
    #[uniform(110)]
    pub survey: Vec4,
    #[texture(111, dimension = "2d_array")]
    pub glazes: Handle<Image>,
    #[uniform(112)]
    pub contacts: super::light::Contacts,
}
// Both passes need the same live asset. The material specializer does not
// have an AssetServer, so retain the handle when the first district loads.
static MOTION: std::sync::OnceLock<Handle<bevy::shader::Shader>> = std::sync::OnceLock::new();
pub(super) fn prepare_motion(assets: &AssetServer) {
    MOTION.get_or_init(|| assets.load("wind.wgsl"));
}
impl bevy::pbr::MaterialExtension for Gouache {
    fn specialize(
        _: &bevy::pbr::MaterialExtensionPipeline,
        descriptor: &mut bevy::render::render_resource::RenderPipelineDescriptor,
        layout: &bevy::mesh::MeshVertexBufferLayoutRef,
        key: bevy::pbr::MaterialExtensionKey<Self>,
    ) -> Result<(), bevy::render::render_resource::SpecializedMeshPipelineError> {
        use bevy::pbr::MeshPipelineKey as K;
        // Bevy shares this material with directional shadow maps. Only
        // change the camera's depth-only pass. Retain the original
        // shadow, normal, motion-vector and colour pipelines.
        let flags = key.mesh_key;
        if !flags.contains(K::DEPTH_PREPASS)
            || flags.intersects(
                K::UNCLIPPED_DEPTH_ORTHO
                    | K::NORMAL_PREPASS
                    | K::DEFERRED_PREPASS
                    | K::MOTION_VECTOR_PREPASS,
            )
        {
            return Ok(());
        }
        let leaves = flags.contains(K::MAY_DISCARD);
        if descriptor
            .vertex
            .shader_defs
            .contains(&"PREPASS_PIPELINE".into())
        {
            let motion = MOTION.get().expect("load the surface motion shader");
            descriptor.vertex.shader = motion.clone();
            descriptor.fragment = None;
            if leaves {
                // The cutout depends on the angle to the eye. Include the
                // normal at Bevy's prepass location alongside position and tint.
                let normal = layout
                    .0
                    .get_layout(&[Mesh::ATTRIBUTE_NORMAL.at_shader_location(3)])?;
                descriptor.vertex.buffers[0]
                    .attributes
                    .extend(normal.attributes);
                descriptor.vertex.shader_defs.extend([
                    "NORMAL_PREPASS_OR_DEFERRED_PREPASS".into(),
                    "VERTEX_NORMALS".into(),
                    "CUTOUT_DEPTH".into(),
                ]);
                descriptor.fragment = Some(bevy::render::render_resource::FragmentState {
                    shader: motion.clone(),
                    entry_point: Some("silhouette".into()),
                    shader_defs: descriptor.vertex.shader_defs.clone(),
                    targets: Vec::new(),
                });
            }
        } else if leaves
            && let Some(depth) = &mut descriptor.depth_stencil
            && let Some(fragment) = &mut descriptor.fragment
        {
            // Only the nearest surviving leaf can contribute colour. A
            // nearer cutout must not fill a gap left in the depth pass.
            descriptor.vertex.shader_defs.push("CUTOUT_DEPTH".into());
            fragment.shader_defs.push("CUTOUT_DEPTH".into());
            depth.depth_compare = bevy::render::render_resource::CompareFunction::Equal;
            depth.depth_write_enabled = false;
        }
        Ok(())
    }
    fn vertex_shader() -> bevy::shader::ShaderRef {
        "wind.wgsl".into()
    }
    fn fragment_shader() -> bevy::shader::ShaderRef {
        "gouache.wgsl".into()
    }
}
pub type Surface = bevy::pbr::ExtendedMaterial<StandardMaterial, Gouache>;

// Dense, square, uncompressed mip chains, from full size down to 1×1.
pub fn tile<const N: u32>(
    name: &str,
    bundled: &'static [u8],
    magic: &[u8; 8],
    format: bevy::render::render_resource::TextureFormat,
) -> Image {
    layers::<N, 1>(name, bundled, magic, format)
}

fn layers<const N: u32, const COUNT: u32>(
    name: &str,
    bundled: &'static [u8],
    magic: &[u8; 8],
    format: bevy::render::render_resource::TextureFormat,
) -> Image {
    use bevy::{
        image::{ImageAddressMode, ImageSampler, ImageSamplerDescriptor, TextureFormatPixelInfo},
        render::render_resource::{Extent3d, TextureDimension},
    };
    let levels = N.ilog2() + 1;
    let texels: u32 = COUNT * (0..levels).map(|i| (N >> i).pow(2)).sum::<u32>();
    let size = texels as usize * format.pixel_size().expect("uncompressed tile format");
    let body = wire::content::read(name, bundled, magic, size + 40)
        .unwrap_or_else(|error| panic!("{error}"));
    assert_eq!(body.len(), size, "{name}: incomplete mip chain");
    let mut image = Image::new_uninit(
        Extent3d {
            width: N,
            height: N,
            depth_or_array_layers: COUNT,
        },
        TextureDimension::D2,
        format,
        RenderAssetUsages::RENDER_WORLD,
    );
    image.texture_descriptor.mip_level_count = levels;
    image.data = Some(body.into_owned());
    image.sampler = ImageSampler::Descriptor(ImageSamplerDescriptor {
        address_mode_u: ImageAddressMode::Repeat,
        address_mode_v: ImageAddressMode::Repeat,
        ..ImageSamplerDescriptor::linear()
    });
    image
}

pub fn glazes() -> Image {
    layers::<384, 20>(
        "glazes",
        include_bytes!("../../content/current/glazes.pack"),
        b"MILLj001",
        bevy::render::render_resource::TextureFormat::Rgba8Unorm,
    )
}

pub fn pigments() -> Image {
    layers::<320, 7>(
        "pigments",
        include_bytes!("../../content/current/pigments.pack"),
        b"MILLm101",
        bevy::render::render_resource::TextureFormat::Rgba8Unorm,
    )
}

#[test]
fn material_array_contains_each_layer_and_rounded_mips() {
    let image = pigments();
    assert_eq!(image.texture_descriptor.mip_level_count, 9);
    assert_eq!(image.texture_descriptor.size.depth_or_array_layers, 7);
    assert_eq!(image.data.unwrap().len(), 3_822_840);
    let image = glazes();
    assert_eq!(image.texture_descriptor.mip_level_count, 9);
    assert_eq!(image.texture_descriptor.size.depth_or_array_layers, 20);
    assert_eq!(image.data.unwrap().len(), 15_728_480);
}

pub fn leafage() -> Image {
    tile::<512>(
        "leafage",
        include_bytes!("../../content/current/leafage.pack"),
        b"MILLl001",
        bevy::render::render_resource::TextureFormat::Rg8Unorm,
    )
}

#[test]
fn crown_atlas_is_precompiled_and_filtered() {
    let image = leafage();
    assert_eq!(image.texture_descriptor.mip_level_count, 10);
    assert_eq!(image.data.unwrap().len(), 699_050);
}
