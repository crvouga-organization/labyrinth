//! One compact horizon field is uploaded per world. The nearest two
//! shadow cascades still receive the villagers, foliage and moving gates.
use bevy::{
    asset::RenderAssetUsages,
    image::ImageSampler,
    prelude::{Image, Vec3, Vec4},
    render::render_resource::{Extent3d, TextureDimension, TextureFormat},
};
use field::*;
use lab_paint::horizon as field;

pub(super) fn direction() -> Vec3 {
    Vec3::new(SUN[0], SUN[1], -SUN[2])
}

pub(super) fn origin(seed: u64) -> Vec4 {
    Vec4::new(WEST as f32, SOUTH as f32, RANGE, wire::works_bed(seed))
}

pub(super) fn image(seed: u64) -> Image {
    let released = include_bytes!("../../content/current/daylight.pack");
    let len = wire::worlds::installed().len() * BYTES;
    let pages = wire::content::read("daylight", released, FORMAT, len + 40)
        .expect("python3 tools/content.py bake daylight");
    assert_eq!(pages.len(), len);
    let first = wire::worlds::slot(seed) * BYTES;
    let mut map = Image::new(
        Extent3d {
            width: WIDTH as u32,
            height: ROWS as u32,
            depth_or_array_layers: 1,
        },
        TextureDimension::D2,
        pages[first..first + BYTES].to_vec(),
        TextureFormat::Rg8Unorm,
        RenderAssetUsages::RENDER_WORLD,
    );
    map.sampler = ImageSampler::linear();
    map
}
