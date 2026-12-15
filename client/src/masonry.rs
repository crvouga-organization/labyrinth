//! The survey is authoritative for both detailing levels. Each pair shares
//! one reference point, so a slightly wider roof or coping can never switch
//! the distant surface off before its replacement becomes visible.
use super::{District, Paint, Surface, Upload, at, hamlet, rampart, thresholds, v};
use bevy::{camera::visibility::VisibilityRange, light::NotShadowCaster, prelude::*};
use wire::{Layout, P, region};

pub(super) fn spawn(
    commands: &mut Commands,
    meshes: &mut Assets<Mesh>,
    surface: &Handle<Surface>,
    standard: &mut Assets<StandardMaterial>,
    m: &Layout,
    houses: &[hamlet::House],
) {
    let mut pair = |center: P, near: Paint, far: Paint, metres: f32| {
        let y = region::height(m.seed, center.x, center.z);
        for (mut shape, is_far) in [(near, false), (far, true)] {
            debug_assert!(!shape.points.is_empty());
            shape.translate(-v(center.x, y, center.z));
            let mut entity = commands.spawn((
                District,
                Mesh3d(meshes.add(shape.mesh())),
                MeshMaterial3d(surface.clone()),
                Transform::from_translation(at(center, y)),
                if is_far {
                    VisibilityRange::abrupt(metres, f32::INFINITY)
                } else {
                    VisibilityRange::abrupt(0., metres)
                },
            ));
            if is_far {
                entity.insert(NotShadowCaster);
            }
        }
    };
    let body = hamlet::bank().expect("python3 tools/content.py bake houses");
    let homes = hamlet::house_batches(m.seed, houses, &body, |q, a, b| {
        pair(q, a, b, thresholds::RANGE)
    })
    .expect("compiled house catalogue");
    // A tile extends a further 23 m from its origin. Retain relief beyond
    // the last shadow cascade and across the first tier of the approach.
    rampart::batches(m, |q, a, b| pair(q, a, b, 98.));
    thresholds::spawn(commands, meshes, surface, standard, m.seed, homes);
    // Nine pairs share one stone material. Rotation takes local +X to
    // survey +Z (negative Bevy Z) when the route runs east-west.
    let supports = rampart::kit()
        .expect("load the fitted arches")
        .into_iter()
        .map(|pair| pair.map(|b| meshes.add(b.mesh())))
        .collect::<Vec<_>>();
    for rib in rampart::ribs(m.seed) {
        let transform = Transform::from_translation(at(rib.center, rib.spring))
            .with_rotation(Quat::from_rotation_y(if rib.north {
                std::f32::consts::FRAC_PI_2
            } else {
                0.
            }))
            .with_scale(Vec3::from_array(rib.scale()));
        let [near, far] = &supports[rib.model as usize];
        commands.spawn((
            District,
            Mesh3d(near.clone()),
            MeshMaterial3d(surface.clone()),
            transform,
            VisibilityRange::abrupt(0., 58.),
        ));
        commands.spawn((
            District,
            Mesh3d(far.clone()),
            MeshMaterial3d(surface.clone()),
            transform,
            VisibilityRange::abrupt(58., f32::INFINITY),
            NotShadowCaster,
        ));
    }
}
