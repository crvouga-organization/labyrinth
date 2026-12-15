//! Upload the permanent ground cover and the miller's removable sheaf.
//! Terrain fitting and plant construction live in the cropland workshop.
use super::{District, Surface, Thing, paint::*};
use bevy::{camera::primitives::Aabb, prelude::*};
use std::{borrow::Cow, sync::OnceLock};
use wire::Layout;

use lab_paint::cropland as format;

/// Absolute coordinates. The last patch disappears at harvest.
pub(super) fn build(m: &Layout) -> ([format::Patch; 3], format::Patch) {
    static BANK: OnceLock<Cow<'static, [u8]>> = OnceLock::new();
    let data = BANK.get_or_init(|| {
        wire::content::read(
            "cropland",
            include_bytes!("../../content/current/cropland.pack"),
            format::MAGIC,
            format::LIMIT,
        )
        .expect("python3 tools/content.py bake cropland")
    });
    format::read(data, m.seed).expect("invalid cropland mesh or world identity")
}

/// The pond, each side of the lane and the sheaf can each leave the frustum
/// independently. Their bounds already include maximum wind motion.
pub(super) fn spawn(
    commands: &mut Commands,
    meshes: &mut Assets<Mesh>,
    surface: &Handle<Surface>,
    m: &Layout,
) {
    let (fixed, harvest) = build(m);
    let mut draw = |patch: format::Patch, removable| {
        let mut entity = commands.spawn((
            District,
            Mesh3d(meshes.add(patch.mesh.mesh())),
            MeshMaterial3d(surface.clone()),
            Aabb::from_min_max(patch.low.into(), patch.high.into()),
        ));
        if removable {
            entity.insert(Thing::Harvest);
        }
    };
    for patch in fixed {
        draw(patch, false);
    }
    draw(harvest, true);
}

#[test]
fn harvest_faces_outward_and_leaves_the_approach_clear() {
    use wire::{haven, region};
    let mut sides = [false; 2];
    for &seed in wire::worlds::installed() {
        let m = Layout {
            seed,
            ..Layout::default()
        };
        let farm = haven::site(seed).farm;
        let side = wire::husbandry::site(seed).crop_side;
        sides[usize::from(side > 0.)] = true;
        let (fixed, sheaf) = build(&m);
        let total = fixed.iter().map(|p| p.mesh.len()).sum::<usize>();
        assert!((39_000..=format::STATIC).contains(&total));
        let patch = sheaf.mesh.mesh();
        let points = patch
            .attribute(Mesh::ATTRIBUTE_POSITION)
            .unwrap()
            .as_float3()
            .unwrap();
        let mut reachable = false;
        for &[x, y, neg_z] in points {
            let dx = (x - farm.x) * side;
            let dz = -neg_z - farm.z;
            assert!(dx > 0.11 && dx < 0.86 && dz.abs() < 0.90);
            let h = y - region::height(seed, x, -neg_z);
            if h < 0.04 {
                assert!(dx > 0.4 && dx < 0.70);
            }
            reachable |= (0.24..0.48).contains(&dx) && dz.abs() < 0.25 && h > 1.12;
        }
        assert!(reachable && points.len() < 500);
    }
    assert_eq!(sides, [true; 2]);
}
