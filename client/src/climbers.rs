//! Each root reuses one baked pair of opaque meshes. The shared breeze
//! displaces tips, never the stem or the collision line of the masonry.
use super::{District, Surface, Upload, at};
use bevy::{
    camera::{primitives::Aabb, visibility::VisibilityRange},
    light::NotShadowCaster,
    prelude::*,
};
use lab_paint::bedding::climbers as survey;
use wire::valley;

pub(super) fn read(seed: u64) -> Result<(Vec<survey::Model>, Vec<survey::Root>), &'static str> {
    let data = wire::content::read(
        "climbers",
        include_bytes!("../../content/current/climbers.pack"),
        survey::MAGIC,
        survey::LIMIT,
    )
    .map_err(|_| "check climbers.pack")?;
    survey::read(&data, seed)
}

pub(super) fn spawn(
    commands: &mut Commands,
    meshes: &mut Assets<Mesh>,
    material: &Handle<Surface>,
    seed: u64,
) {
    let (models, roots) = read(seed).expect("surveyed wall vegetation");
    let models: Vec<_> = models
        .into_iter()
        .map(|pair| {
            let mut low = Vec3::ZERO;
            let mut high = Vec3::ZERO;
            for b in &pair {
                for &xyz in &b.points {
                    let v = Vec3::from_array(xyz);
                    low = low.min(v);
                    high = high.max(v);
                }
            }
            (pair.map(|b| meshes.add(b.mesh())), low, high)
        })
        .collect();
    let walls = valley::walls(seed);
    for root in roots {
        let (q, n) = root.frame(&walls[usize::from(root.wall)]);
        let scale = Vec3::from_array(root.scale());
        let transform = Transform::from_translation(at(q, root.grade))
            .with_rotation(Quat::from_rotation_y(-n.yaw()))
            .with_scale(scale);
        let (pair, low, high) = &models[usize::from(root.model)];
        let flex = Vec3::splat(survey::GUST) / scale;
        let bounds = Aabb::from_min_max(*low - flex, *high + flex);
        let near = if scale.y < 0.85 { 15. } else { 24. };
        for (mesh, range) in pair.iter().zip([
            VisibilityRange::abrupt(0., near),
            VisibilityRange::abrupt(near, 94.),
        ]) {
            commands.spawn((
                District,
                Mesh3d(mesh.clone()),
                MeshMaterial3d(material.clone()),
                transform,
                bounds,
                range,
                NotShadowCaster,
            ));
        }
    }
}
