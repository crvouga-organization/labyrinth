//! Country tiles travel with the viewer. Foliage density changes with distance,
//! but every ground diagonal and trunk comes from the same survey as Rapier.
use super::*;
use std::collections::BTreeMap;
use wire::region::{self, CELLS, STEP, Tile};

use lab_paint::meadow as atlas;
mod cover;
mod grass;
pub(super) use atlas::growth;
use cover::Bed;
use grass::sward;
use region::offshore;
use region::sea_depth;
mod residency;
mod stands;
pub(super) use residency::update;

/// An observation for the photo tools. Play always streams the same patches.
#[derive(Resource)]
pub(super) struct Ready;

#[derive(Resource)]
pub(super) struct Cover(pub Handle<Surface>, pub Handle<Surface>);

/// Bevy specializes the masked pass with MAY_DISCARD. The foliage shader
/// computes coverage from the atlas, not from the vertex bend weights.
pub(super) fn crowns(mats: &mut Assets<Surface>, opaque: &Handle<Surface>) -> Handle<Surface> {
    let mut mask = mats.get(opaque).expect("district material").clone();
    mask.base.alpha_mode = AlphaMode::Mask(0.5);
    mats.add(mask)
}

// Static land shares an upload across a 96 m square. Keep individual
// 32 m plant tiles for frustum culling and cheap changes of detail. Like
// geometry clipmaps, only the strips that change need work on a walk.
// https://developer.nvidia.com/gpugems/gpugems2/part-i-geometric-complexity/chapter-2-terrain-rendering-using-gpu-based-geometry
const SIDE: i32 = 3;
#[derive(Clone, Copy, Ord, PartialOrd, Eq, PartialEq)]
enum Layer {
    Land,
    Plants,
}
type Key = (Tile, Layer);

#[derive(Clone, Copy, Eq, PartialEq)]
enum Patch {
    Ground,
    Growth(i32),
}

fn level((x, z): Tile, (i, j): Tile) -> i32 {
    let d = (x - i).pow(2) + (z - j).pow(2);
    match d {
        0..=2 => 2,
        3..=9 => 1,
        _ => 0,
    }
}

fn sheet_origin((x, z): Tile) -> Tile {
    (x.div_euclid(SIDE) * SIDE, z.div_euclid(SIDE) * SIDE)
}

// Do not switch terrain resolution or clip a cape to the camera radius.
// From a ridge the player can look across the full width of the island.
fn sheet((x, z): Tile) -> impl Iterator<Item = Tile> {
    (0..SIDE * SIDE)
        .map(move |k| (x + k % SIDE, z + k / SIDE))
        .filter(|&key| !offshore(key))
}

fn layout(seed: u64, center: Tile) -> BTreeMap<Key, Patch> {
    let mut patches = BTreeMap::new();
    for z in atlas::NORTHING {
        for x in atlas::EASTING {
            let tile = (x, z);
            if offshore(tile) {
                continue;
            }
            patches.insert((sheet_origin(tile), Layer::Land), Patch::Ground);
            let lod = level(tile, center);
            if lod > 0 || wire::grove::occupied(seed, tile) {
                patches.insert((tile, Layer::Plants), Patch::Growth(lod));
            }
        }
    }
    patches
}

fn colour(a: u32, b: u32, t: f32) -> u32 {
    let t = t.clamp(0., 1.);
    let blend =
        |i| ((((a >> i) & 255u32) as f32 * (1. - t) + ((b >> i) & 255u32) as f32 * t) as u32) << i;
    blend(16) | blend(8) | blend(0)
}
pub(super) fn blade(wet: f32) -> u32 {
    colour(0xb6b54c, 0x3e7949, wet)
}

pub(super) fn pigment(seed: u64, x: f32, z: f32, _height: f32) -> u32 {
    cover::pigment(seed, x, z)
}

type Heights = [[f32; CELLS + 1]; CELLS + 1];
fn heights(seed: u64, key: Tile) -> Heights {
    let q = region::corner(key);
    std::array::from_fn(|j| {
        std::array::from_fn(|i| region::sample(seed, q.x + i as f32 * STEP, q.z + j as f32 * STEP))
    })
}

fn submerged(seed: u64, key: Tile, rows: &Heights) -> bool {
    rows.iter().flatten().all(|h| *h < SEA_FLOOR)
        && sea_depth(
            seed,
            region::corner(key) + p(0.5 * region::SIZE, 0.5 * region::SIZE),
        ) > 0.
}

fn terrain_mesh(seed: u64, key: Tile, b: &mut Paint) {
    let q = region::corner(key);
    let Some(tile) = cover::lookup(seed, key) else {
        return;
    };
    let rows = heights(seed, key);

    // One vertex per survey sample, shared by up to six triangles. Fetch
    // the next sample across each edge so neighbouring tiles derive the
    // same slope even when they are uploaded in different frames.
    let h = |i: i32, j: i32| {
        if (0..=CELLS as i32).contains(&i) && (0..=CELLS as i32).contains(&j) {
            rows[j as usize][i as usize]
        } else {
            region::sample(seed, q.x + i as f32 * STEP, q.z + j as f32 * STEP)
        }
    };
    // Do not interpolate integer surface families across the same triangle.
    // Split only where a continuous slope turns into exposed bedrock.
    let mut indices = [[[u32::MAX; 2]; CELLS + 1]; CELLS + 1];
    let mut vertex = |b: &mut Paint, i: usize, j: usize, bed: Bed| {
        let rock = bed == Bed::Rock;
        let index = &mut indices[j][i][usize::from(rock)];
        if *index == u32::MAX {
            let x = q.x + i as f32 * STEP;
            let z = q.z + j as f32 * STEP;
            let y = rows[j][i];
            let (i, j) = (i as i32, j as i32);
            let n = v(
                h(i - 1, j) - h(i + 1, j),
                2. * STEP,
                h(i, j - 1) - h(i, j + 1),
            )
            .normalize();
            *index = b.len() as u32;
            let soil = growth(seed, x, z);
            let cover = tile.vertex(i as usize, j as usize);
            let bowl = (h(i - 1, j) + h(i + 1, j) + h(i, j - 1) + h(i, j + 1)) * 0.25 - y;
            let contact = ((bowl / STEP).max(0.) + 0.39 * cover.shade).min(1.);
            // Paving is exposed gradually as traffic displaces the soil.
            // Neighbouring stamps must use precisely the same edge value.
            b.surface(if rock { 1 } else { 14 });
            b.exposure(contact, soil.0, cover.wear);
            let color = if bed == Bed::Rock && y > harbor::SEA + 2.1 {
                colour(0xb09a81, 0x534f4d, soil.0)
            } else {
                cover.pigment
            };
            b.point(v(x, y, z), n, color);
            if !rock && wire::valley::works(seed, p(x, z)) {
                // The rigid material reserves [1,1.75] for continuous wear.
                // Neither flexible leaves (<1) nor waves (>1.9) use it.
                b.colors[*index as usize][3] += 0.75 * cover.wear;
            }
        }
        *index
    };
    // The diagonal and winding are fixed by region::height and Paint::face.
    for j in 0..CELLS {
        for i in 0..CELLS {
            let Some(bed) = tile.bed(i, j) else {
                continue;
            };
            let a = vertex(b, i, j, bed);
            let e = vertex(b, i + 1, j, bed);
            let f = vertex(b, i + 1, j + 1, bed);
            let n = vertex(b, i, j + 1, bed);
            b.indices.extend([a, e, f, a, f, n]);
        }
    }
}

use atlas::TIDE as SEA_FLOOR;

// Mark the lower edge as foliage while keeping its movement under a millimetre.
const ROOT_FLEX: f32 = 0.002;
const ROOT_DEPTH: f32 = 0.009;

#[test]
fn grass_beyond_the_survey_matches_unsurveyed_country() {
    for &seed in wire::worlds::installed() {
        for (x, z) in [
            (wire::basin::EAST + 2., -180.),
            (42., wire::basin::SOUTH - 2.),
            (wire::basin::WEST - 2., -38.),
        ] {
            assert_eq!(
                growth(seed, x, z),
                (wire::country::moisture(seed, x, z), 0.)
            );
        }
    }
}

#[test]
fn grass_roots_follow_the_collision_diagonal_at_both_distances() {
    use bevy::mesh::VertexAttributeValues;
    let seed = wire::worlds::id(0);
    let key = region::key(wire::haven::site(seed).plain);
    let rows = heights(seed, key);
    let mut retained = std::collections::HashSet::new();
    for lod in [1, 2] {
        let mut plots = [(); 4].map(|_| Paint::default());
        sward(&mut plots, seed, key, lod, &rows);
        let tris = plots.iter().map(|b| b.indices.len() / 3).sum::<usize>();
        assert!(
            tris <= if lod == 1 { 1_152 } else { 15_000 },
            "level {lod} used {tris} triangles"
        );
        let mut roots = 0;
        for b in plots {
            let mesh = b.mesh();
            let pos = mesh
                .attribute(Mesh::ATTRIBUTE_POSITION)
                .unwrap()
                .as_float3()
                .unwrap();
            let VertexAttributeValues::Float32x4(colors) =
                mesh.attribute(Mesh::ATTRIBUTE_COLOR).unwrap()
            else {
                panic!("missing wind weights")
            };
            for (&[x, y, z], color) in pos.iter().zip(colors) {
                // Approaching the tile must preserve the exact position,
                // pigment and wind phase of every visible distant blade.
                let sample = ([x, y, z].map(f32::to_bits), color.map(f32::to_bits));
                if lod == 1 {
                    retained.insert(sample);
                } else {
                    retained.remove(&sample);
                }
                if color[3] == 1. - ROOT_FLEX {
                    let burial = region::height(seed, x, -z) - y;
                    assert!(
                        (burial - ROOT_DEPTH).abs() < 0.0001,
                        "root at {x}, {} is {burial} m below the surface",
                        -z
                    );
                    roots += 1;
                }
            }
        }
        assert!(roots > 1000);
    }
    assert!(
        retained.is_empty(),
        "a blade shifted during the detail change"
    );
}

#[cfg(test)]
mod tests;

#[cfg(test)]
mod cost;
