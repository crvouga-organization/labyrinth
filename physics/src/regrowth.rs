//! Static collision uses the baked far mesh in survey coordinates. A rock
//! remains concave, including notches a body can stand in. Only its contact
//! acceleration structure is built here, once for each shipped size.
//! https://rapier.rs/docs/user_guides/rust/colliders/#triangle-meshes
use rapier3d::prelude::*;
mod archive;
#[cfg(test)]
mod tests;
use std::sync::OnceLock;
use wire::{
    P, p,
    region::{self, Tile},
    regrowth::{self as bank, FORMS, Instance, ROCK, TREE},
};

const EMBED: f32 = 0.2;
const TRUNK: f32 = 2.5;
const RADIUS: f32 = 0.4;
const SCALE_CODES: usize = 256;
const TAG: u128 = 0x524F434B_u128 << 96;

// The bank stores one unsigned byte of sixteenths per instance. Index
// that same code directly, avoiding approximate floating point keys.
fn slot(instance: &Instance) -> usize {
    instance.model as usize * SCALE_CODES + (instance.scale * 16.) as usize
}

fn shape(model: u8, scale: f32) -> SharedShape {
    if model == TREE {
        return SharedShape::cylinder(0.5 * (TRUNK + EMBED) * scale, RADIUS * scale);
    }
    let rock = bank::collision(model);
    let vertices = rock
        .points
        .iter()
        .map(|&[x, y, z]| point![x * scale, y * scale, z * scale])
        .collect();
    SharedShape::trimesh_with_flags(
        vertices,
        rock.faces.clone(),
        TriMeshFlags::ORIENTED | TriMeshFlags::FIX_INTERNAL_EDGES,
    )
    .expect("invalid compiled regrowth contact mesh")
}

pub(super) fn prepare() -> &'static [Option<SharedShape>] {
    static SHAPES: OnceLock<Vec<Option<SharedShape>>> = OnceLock::new();
    SHAPES.get_or_init(|| {
        let mut shapes = vec![None; FORMS * SCALE_CODES];
        for instance in wire::worlds::installed()
            .iter()
            .copied()
            .flat_map(bank::all)
        {
            if instance.model == TREE || instance.model >= ROCK {
                shapes[slot(instance)].get_or_insert_with(|| shape(instance.model, instance.scale));
            }
        }
        shapes
    })
}

fn pose(instance: &Instance) -> Isometry<f32> {
    let q = instance.pos;
    if instance.model == TREE {
        let center = instance.base + 0.5 * (TRUNK - EMBED) * instance.scale;
        Isometry::translation(q.x, center, q.z)
    } else {
        // The renderer mirrors the survey's Z before rotating about +Y.
        Isometry::new(
            vector![q.x, instance.base, q.z],
            vector![0., -instance.yaw, 0.],
        )
    }
}

pub(super) fn solids(seed: u64, cell: Tile) -> impl Iterator<Item = (Isometry<f32>, SharedShape)> {
    let shapes = prepare();
    bank::in_tile(seed, cell)
        .iter()
        .filter_map(move |i| shapes[slot(i)].as_ref().map(|s| (pose(i), s.clone())))
}

pub(super) fn restored(tag: u128) -> bool {
    tag >> 96 == TAG >> 96
}

/// Four owner tiles can contain over 1.6 MB of immutable contact data.
/// Admit just the forms whose horizontal support is within 2 m of a
/// movable body. Use a rotation-independent disk enclosing every vertex.
pub(super) fn adjacent(seed: u64, q: P) -> impl Iterator<Item = (u128, &'static Instance)> {
    static EXTENTS: OnceLock<[f32; FORMS]> = OnceLock::new();
    let radii = EXTENTS.get_or_init(|| {
        std::array::from_fn(|i| match i as u8 {
            TREE => RADIUS,
            ROCK.. => bank::collision(i as u8)
                .points
                .iter()
                .map(|&[x, _, z]| x.hypot(z))
                .fold(0., f32::max),
            _ => 0.,
        })
    });
    nearby(q).flat_map(move |tile| {
        let owner = TAG | ((tile.0 as u32 as u128) << 32) | tile.1 as u32 as u128;
        bank::in_tile(seed, tile)
            .iter()
            .enumerate()
            .filter_map(move |(index, i)| {
                let radius = radii[i.model as usize] * i.scale;
                let d = q - i.pos;
                if radius == 0. || d.dot(d) > (radius + 2.).powi(2) {
                    return None;
                }
                let index = u16::try_from(index).expect("regrowth tile over capacity");
                Some((
                    owner | ((index as u128) << 80) | ((slot(i) as u128) << 64),
                    i,
                ))
            })
    })
}

pub(super) fn collider(tag: u128, i: &Instance) -> ColliderBuilder {
    // A triangle mesh is already composite. Parry disallows nesting
    // one in the wall and tree compound.
    ColliderBuilder::new(prepare()[slot(i)].as_ref().unwrap().clone())
        .position(pose(i))
        .user_data(tag)
}

/// A rock can reach 15 m from its owner tile. The remaining metre covers
/// one step plus the largest moving collider. At most four 32 m tiles.
pub(super) fn nearby(q: P) -> impl Iterator<Item = Tile> {
    let half = p(region::SIZE * 0.5, region::SIZE * 0.5);
    let lo = region::key(q - half);
    let hi = region::key(q + half);
    (lo.0..=hi.0).flat_map(move |x| (lo.1..=hi.1).map(move |z| (x, z)))
}

/// Migration runs before any tiles load. Use the same positioned shapes
/// for clearance, including a person wholly inside a new closed shell.
pub(super) fn obstructs(seed: u64, q: P, floor: f32, radius: f32, height: f32) -> bool {
    use rapier3d::parry::query::intersection_test;
    let half = height * 0.5;
    let body = Cylinder::new(half - 0.01, radius - 0.01);
    let center = point![q.x, floor + half, q.z];
    let at = Isometry::translation(center.x, center.y, center.z);
    let area = body.compute_aabb(&at);
    nearby(q)
        .flat_map(|tile| solids(seed, tile))
        .any(|(pose, shape)| {
            area.intersects(&shape.compute_aabb(&pose))
                && (shape.contains_point(&pose, &center)
                    || intersection_test(&at, &body, &pose, shape.as_ref())
                        .expect("unsupported regrowth contact"))
        })
}
