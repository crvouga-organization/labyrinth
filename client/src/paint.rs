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
            self.detail.resize(self.points.len(), [0.;2]);
            mesh.insert_attribute(Mesh::ATTRIBUTE_UV_0, self.detail);
        }
        mesh
        .with_inserted_attribute(Mesh::ATTRIBUTE_POSITION, self.points)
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
}
impl bevy::pbr::MaterialExtension for Gouache {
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
    use bevy::{
        image::{ImageAddressMode, ImageSampler, ImageSamplerDescriptor, TextureFormatPixelInfo},
        render::render_resource::{Extent3d, TextureDimension},
    };
    assert!(N.is_power_of_two());
    let levels = N.ilog2() + 1;
    let texels: u32 = (0..levels).map(|i| (N >> i).pow(2)).sum();
    let size = texels as usize * format.pixel_size().expect("uncompressed tile format");
    let body = wire::content::read(name, bundled, magic, size + 40)
        .unwrap_or_else(|error| panic!("{error}"));
    assert_eq!(body.len(), size, "{name}: incomplete mip chain");
    let mut image = Image::new_uninit(
        Extent3d {
            width: N,
            height: N,
            depth_or_array_layers: 1,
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
