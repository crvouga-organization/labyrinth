//! The survey is authoritative for both detailing levels. Each pair shares
//! one reference point, so a slightly wider roof or coping can never switch
//! the distant surface off before its replacement becomes visible.
use super::{District, Paint, Surface, Upload, at, hamlet, rampart, v};
use bevy::{camera::visibility::VisibilityRange, light::NotShadowCaster, prelude::*};
use wire::{Layout, P, region};

pub(super) fn spawn(
    commands: &mut Commands,
    meshes: &mut Assets<Mesh>,
    surface: &Handle<Surface>,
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
    hamlet::house_batches(houses, &body, |q, a, b| pair(q, a, b, 73.))
        .expect("compiled house catalogue");
    // A tile extends a further 23 m from its origin. Retain relief beyond
    // the last shadow cascade and across the first tier of the approach.
    rampart::batches(m, |q, a, b| pair(q, a, b, 98.));
}
