//! Use one shared GPU mesh per species and detail level across the
//! island. Both meshes and the authority use the exact same anchor.
use super::{District, Paint, Surface, Upload, at, bower, skerries};
use bevy::{
    camera::{primitives::Aabb, visibility::VisibilityRange},
    light::NotShadowCaster,
    prelude::*,
};
use wire::regrowth::{self as survey, FERN, ROCK, SHRUB, TREE};

struct Model {
    mesh: [Handle<Mesh>; 2],
    height: f32,
    radius: f32,
    surface: Handle<Surface>,
}

pub(super) fn spawn(
    commands: &mut Commands,
    meshes: &mut Assets<Mesh>,
    opaque: &Handle<Surface>,
    masked: &Handle<Surface>,
    seed: u64,
) {
    let mut store = |near: Paint, far: Paint, height, radius, mat: &Handle<Surface>| Model {
        mesh: [near, far].map(|b| meshes.add(b.mesh())),
        height,
        radius,
        surface: mat.clone(),
    };
    let mut models = Vec::with_capacity(survey::FORMS);
    for tree in bower::load() {
        let id = match tree.kind {
            bower::Kind::Tree => TREE,
            bower::Kind::Shrub => SHRUB,
            bower::Kind::Fern => FERN,
        };
        assert_eq!(models.len(), id as usize);
        models.push(store(tree.near, tree.far, tree.height, tree.radius, masked));
    }
    for stone in skerries::load() {
        debug_assert!(stone.half_depth > 0. && stone.bury > 0.);
        models.push(store(
            stone.near,
            stone.far,
            stone.height,
            stone.radius,
            opaque,
        ));
    }
    assert_eq!(models.len(), survey::FORMS);
    for site in survey::all(seed) {
        let model = &models[site.model as usize];
        let pose = Transform::from_translation(at(site.pos, site.base))
            .with_rotation(Quat::from_rotation_y(site.yaw))
            .with_scale(Vec3::splat(site.scale));
        let wind = if site.model < ROCK {
            0.36 / site.scale
        } else {
            0.
        };
        let radius = model.radius + wind;
        let bounds = Aabb::from_min_max(
            Vec3::new(-radius, -wind, -radius),
            Vec3::new(radius, model.height + wind, radius),
        );
        // Match switches by projected footprint. Quantise to avoid a new
        // set of visibility ranges for each stem. Wet cliffs keep an
        // uninterrupted silhouette, even from the opposite shore.
        let size = 2. * model.radius * site.scale;
        let (threshold, end) = match site.model {
            TREE => (54., f32::INFINITY),
            SHRUB => (19., 112.),
            FERN => (13., 71.),
            _ => ((12. * size).clamp(12., 126.), f32::INFINITY),
        };
        let ranges = [
            VisibilityRange::abrupt(0., threshold),
            VisibilityRange::abrupt(threshold, end),
        ];
        for (i, range) in ranges.into_iter().enumerate() {
            let mut e = commands.spawn((
                District,
                Mesh3d(model.mesh[i].clone()),
                MeshMaterial3d(model.surface.clone()),
                pose,
                bounds,
                range,
            ));
            if i == 1 || site.model == FERN {
                e.insert(NotShadowCaster);
            }
        }
    }
}
