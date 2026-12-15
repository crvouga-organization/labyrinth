//! Country tiles travel with the viewer. Foliage density changes with distance,
//! but every ground diagonal and trunk comes from the same survey as Rapier.
use super::*;
use std::collections::BTreeMap;
use wire::region::{self, CELLS, STEP, Tile};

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

use region::{offshore,sea_depth};

fn layout(seed:u64, center: Tile) -> BTreeMap<Key, Patch> {
    let mut patches = BTreeMap::new();
    for z in wire::grove::Z {
        for x in wire::grove::X {
            let tile=(x,z);
            if offshore(tile) {
                continue;
            }
            patches.insert((sheet_origin(tile), Layer::Land), Patch::Ground);
            let lod=level(tile,center);
            if lod>0 || wire::grove::occupied(seed,tile) {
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
fn verge(seed: u64, x: f32, z: f32) -> f32 {
    let road = if (region::MILL_END..=wire::valley::gates(seed)[0].center.z).contains(&z) {
        (x - country::path(seed,z)).abs()
    } else {
        100.
    };
    road.min(wire::valley::passage_distance(seed, p(x, z)))
}

// The catchment feeds a green shoulder first. Only the strongest channels
// scour the soil bare. Both meshes use these weights at construction time.
pub(super) fn growth(seed: u64, x: f32, z: f32) -> (f32, f32) {
    if let Some(soil) = wire::basin::island_soil(seed, x, z) {
        let wet = (soil.damp + soil.runoff * 0.43).min(1.);
        let scour = ((soil.runoff - 0.43) * 2.3).clamp(0., 1.);
        (wet, scour)
    } else {
        (country::moisture(seed % valley::PAGES as u64, x, z), 0.)
    }
}

pub(super) fn blade(wet: f32) -> u32 {
    colour(0xb6b54c, 0x3e7949, wet)
}

pub(super) fn pigment(seed: u64, x: f32, z: f32, h: f32) -> u32 {
    soil_colour(seed, x, z, h, growth(seed, x, z), verge(seed, x, z))
}

fn soil_colour(seed: u64, x: f32, z: f32, h: f32, (wet, scour): (f32, f32), path: f32) -> u32 {
    if let Some(stone) = crate::shore::colour(x, z, h) {
        return stone;
    }
    let land = wire::haven::site(seed);
    let grain = (x * 0.758 + z * 0.33).sin() * (x * 0.241 - z * 0.74).cos();
    let grass = colour(0x969e45, 0x345e40, wet + 0.14 * grain);
    let grass = colour(grass, 0x91914d, (h - 8.) * 0.055);
    let grass = colour(grass, 0x574c3d, scour * 0.9);
    let grass = colour(grass, 0x725541, land.wet(p(x, z)) * 0.76);
    if land.field(p(x, z)) {
        return colour(0x88643b, 0xa16e40, grain * 0.42 + 0.46);
    }
    let clay = colour(0x9b673f, 0xd7ad70, 0.49 + 0.34 * grain);
    let dirt = colour(clay, 0x674939, wet * 0.31 + scour * 0.66);
    colour(
        dirt,
        grass,
        (path - 0.8 + grain * 0.24 - scour * 0.4) * 0.84,
    )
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

// Squared rise/run of each half-cell, in the same order and with the
// same diagonal as the collision survey. Independent of smoothing normals.
fn grades(rows: &Heights, x: usize, z: usize) -> [f32; 2] {
    let a = rows[z][x];
    let diag = rows[z + 1][x + 1];
    [rows[z][x + 1], rows[z + 1][x]].map(|h| ((a - h).powi(2) + (diag - h).powi(2)) / (STEP * STEP))
}

fn terrain_mesh(seed: u64, key: Tile, b: &mut Paint) {
    let q = region::corner(key);
    let rows = heights(seed, key);
    if submerged(seed, key, &rows) {
        return;
    }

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
    let mut vertex = |b: &mut Paint, i: usize, j: usize, rock: bool| {
        let index = &mut indices[j][i][rock as usize];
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
            let path = verge(seed, x, z);
            let history = (1. - 0.43 * path).clamp(0., 1.);
            let bowl = (h(i - 1, j) + h(i + 1, j) + h(i, j - 1) + h(i, j + 1)) * 0.25 - y;
            let contact = (bowl / STEP).clamp(0., 1.);
            b.surface(if rock { 1 } else { 6 });
            b.exposure(contact, soil.0, history);
            let color = if rock {
                crate::shore::colour(x, z, y).unwrap_or_else(|| colour(0xb09a81, 0x534f4d, soil.0))
            } else {
                soil_colour(seed, x, z, y, soil, path)
            };
            b.point(v(x, y, z), n, color);
        }
        *index
    };
    // The diagonal and winding are fixed by region::height and Paint::face.
    for j in 0..CELLS {
        let z = q.z + j as f32 * STEP;
        for i in 0..CELLS {
            let x = q.x + i as f32 * STEP;
            if region::detailed(x + STEP * 0.5, z + STEP * 0.5) {
                continue;
            }
            if rows[j][i]
                .max(rows[j + 1][i + 1])
                .max(rows[j][i + 1])
                .max(rows[j + 1][i])
                < SEA_FLOOR
                && sea_depth(seed, p(x + STEP * 0.5, z + STEP * 0.5)) > 0.
            {
                continue;
            }
            let rock = grades(&rows, i, j).into_iter().any(|g| g > 1.);
            let a = vertex(b, i, j, rock);
            let e = vertex(b, i + 1, j, rock);
            let f = vertex(b, i + 1, j + 1, rock);
            let n = vertex(b, i, j + 1, rock);
            b.indices.extend([a, e, f, a, f, n]);
        }
    }
}

// Below the lowest possible trough in wind.wgsl (0.116 + 0.061 m).
const SEA_FLOOR: f32 = wire::harbor::SEA - 0.30;

// Mark the lower edge as foliage while keeping its movement under a millimetre.
const ROOT_FLEX: f32 = 0.002;
const ROOT_DEPTH: f32 = 0.009;

// Keep every root on the same triangle as the walker, including the spread
// of a clump on steep ground. Only reach outside the tile for a border leaf.
fn sward(plots: &mut [Paint], seed: u64, key: Tile, lod: i32, rows: &Heights) {
    use std::f32::consts::TAU;
    let corner = region::corner(key);
    let anchor = |p: Vec3| {
        let u = (p.x - corner.x) / STEP;
        let w = (p.z - corner.z) / STEP;
        let valid = 0. ..CELLS as f32;
        if !valid.contains(&u) || !valid.contains(&w) || region::detailed(p.x, p.z) {
            return p.with_y(region::height(seed, p.x, p.z));
        }
        let (i, j) = (u as usize, w as usize);
        let (u, w) = (u.fract(), w.fract());
        let h = |i: usize, j: usize| rows[j][i];
        let y = h(i, j) * (1. - u.max(w))
            + h(i + 1, j + 1) * u.min(w)
            + h(i + 1, j) * (u - w).max(0.)
            + h(i, j + 1) * (w - u).max(0.);
        p.with_y(y)
    };
    // Each patch keeps one of its four clumps in the next ring of tiles.
    // Split random streams so adding a flower cannot move the next root.
    const ROW: usize = 24;
    let step = region::SIZE / ROW as f32;
    let tile = stream(stream(seed, key.0 as u64), key.1 as u64 ^ 674);
    let mut blossoms = 0;
    let land = wire::haven::site(seed);
    // Walk the patches in a coprime stride. A full flower budget thus thins
    // out the whole tile evenly instead of leaving a bare northern strip.
    for slot in 0..ROW * ROW {
        let patch = slot * 355 % (ROW * ROW);
        // Split dense grass along a spatial seam for upload and culling.
        // Its sampling stream is unchanged at either resolution.
        let quadrant = (patch % ROW) / (ROW / 2) + 2 * ((patch / ROW) / (ROW / 2));
        let b = &mut plots[if lod == 2 { quadrant } else { 0 }];
        let patch_seed = stream(tile, patch as u64);
        let rotation = (patch_seed >> 48) as usize;
        for child in 0..if lod == 2 { 4 } else { 1 } {
            let mut d = Dice(stream(patch_seed, child as u64 + 41));
            let cell = (rotation + child) % 4;
            let delta = |i: usize, k: usize, r: f32| (i as f32 + (k as f32 + r) * 0.5) * step;
            let x = corner.x + delta(patch % ROW, cell % 2, d.r());
            let z = corner.z + delta(patch / ROW, cell / 2, d.r());
            let center = v(x, 0., z);
            if region::detailed(x, z)
                || (anchor(center).y < harbor::SEA && sea_depth(seed, p(x, z)) > 0.)
                || land.field(p(x, z))
                || (land.wet(p(x, z)) > 0. && region::height(seed, x, z) < land.water_y + 0.12)
            {
                continue;
            }
            let u = ((x - corner.x) / STEP).min(CELLS as f32 - 0.0001);
            let w = ((z - corner.z) / STEP).min(CELLS as f32 - 0.0001);
            let grade = grades(rows, u as usize, w as usize)[usize::from(u.fract() <= w.fract())];
            // Thin the soil layer continuously approaching the angle of
            // repose. A separate stream keeps neighbouring clumps stable.
            if grade > 0.25 && grade > 0.25 + Dice(stream(patch_seed, child as u64 + 81)).r() * 0.75
            {
                continue;
            }
            // The long sweep crosses tile borders, the shorter ripples split
            // it into shelves of spring growth and mats of dry last-year straw.
            let wave =
                (0.61 * x + 0.94 * z + (x * 0.51).sin() * 2.4).sin() * (z * 0.33 - x * 0.17).cos();
            let fold = (0.53 * x - 2.5 * z + (x * 0.86 + z * 1.35).sin()).cos();
            let (wet, scour) = growth(seed, x, z);
            let edge = verge(seed, x, z) + wave * 0.23 - scour * 0.4;
            if edge < d.between(0.74, 1.62) {
                if lod == 2 && d.r() < 0.53 {
                    let radius = d.between(0.025, 0.14);
                    let col = d.pick(&[0xa77b54, 0xd8b37a, 0x8b664d, 0xc69563]);
                    let col = colour(col, 0x66564d, scour * 0.72 + wet * 0.18);
                    let top = anchor(center) + Y * radius * d.between(0.13, 0.46);
                    let phase = d.r() * TAU;
                    let rim = |i: usize| {
                        let a = phase + i as f32 * TAU / 5.;
                        anchor(center + v(a.cos(), 0., a.sin() * 0.67) * radius) - Y * 0.008
                    };
                    for i in 0..5 {
                        b.face(
                            &[rim(i), rim(i + 1), top],
                            &[tint(col, 0.78), col, tint(col, 1.18)],
                            Y,
                        );
                    }
                }
                continue;
            }
            if scour > 0. && d.r() < scour * 0.78 {
                continue;
            }
            let pressed = (0.06 - wave * 0.78 + fold * 0.32).clamp(0., 1.);
            let growth =
                (0.41 + wet * 0.54 + wave * 0.21 - pressed * 0.28 - scour * 0.45).clamp(0.23, 1.);
            let length = growth * d.between(0.35, 0.74) * (edge - 0.51).clamp(0.24, 1.);
            let grass = blade(wet);
            let green = tint(
                colour(grass, 0xae883a, pressed * 0.78),
                d.between(0.91, 1.12),
            );
            let tip = colour(green, 0xffdf80, (wave - 0.23) * 0.8 + pressed * 0.36);
            let lean = v(0.21 + pressed * 0.53, 0., 0.16 * fold + 0.09 * wave);
            let phase = TAU * d.r();
            for i in 0..if lod == 2 { 4 } else { 2 } {
                let angle = phase + i as f32 * 2.4 + d.between(-0.36, 0.36);
                let radial = v(angle.cos(), 0., angle.sin());
                let foot = center + radial * d.between(0.018, 0.16);
                let h = length * [0.92, 0.69, 0.39, 1.15][i] * d.between(0.72, 1.22);
                let w = radial.cross(Y) * d.between(0.024, 0.068);
                let left = anchor(foot - w) - Y * ROOT_DEPTH;
                let right = anchor(foot + w) - Y * ROOT_DEPTH;
                if [left, right]
                    .iter()
                    .any(|q| q.y < harbor::SEA && sea_depth(seed, p(q.x, q.z)) > 0.)
                {
                    continue;
                }
                let base = (left + right) * 0.5;
                let bend = lean + radial * if i == 2 { 1.3 } else { 0.48 };
                let top = base + (Y + bend) * h;
                let top = top.with_y(top.y.max(anchor(top).y + h * 0.29));
                let flex = (h * 1.47).min(1.);
                let start = b.len();
                let shade = tint(green, 0.65);
                if i == 3 {
                    let knee = base + (Y * 0.58 + bend * 0.21) * h;
                    let half = w * 0.64;
                    b.face(
                        &[left, right, knee + half, knee - half],
                        &[shade, tint(green, 0.77), green, green],
                        Y,
                    );
                    b.face(&[knee - half, knee + half, top], &[green, green, tip], Y);
                    b.breeze_from(start, ROOT_FLEX);
                    b.breeze_from(start + 2, flex * 0.28);
                    b.breeze_from(start + 6, flex);
                } else {
                    b.face(&[left, right, top], &[shade, tint(green, 0.81), tip], Y);
                    b.breeze_from(start, ROOT_FLEX);
                    b.breeze_from(start + 2, flex);
                }
                b.normals_from(start, |_| Y + radial * 0.42);
            }
            if lod == 2
                && blossoms < 96
                && wave + fold * 0.36 > 0.56
                && d.r() < 0.08 + 0.28 * wet - 0.25 * scour
                && length > 0.2
            {
                blossoms += 1;
                bloom(b, &mut d, anchor(center), length, lean, green, anchor);
            }
        }
    }
}

fn bloom(
    b: &mut Paint,
    d: &mut Dice,
    foot: Vec3,
    h: f32,
    lean: Vec3,
    green: u32,
    anchor: impl Fn(Vec3) -> Vec3,
) {
    use std::f32::consts::TAU;
    let height = h * d.between(1.08, 1.39);
    let flex = (height * 1.18).min(0.89);
    let head = foot + (Y + lean * 0.44) * height;
    // Both crossed stem ribbons and each petal share the exact tip and its
    // wind weight. Their common anchor stays closed under the fastest gust.
    for axis in [X, Z] {
        let width = axis * 0.009;
        let start = b.len();
        b.face(
            &[
                anchor(foot - width) - Y * ROOT_DEPTH,
                anchor(foot + width) - Y * ROOT_DEPTH,
                head + width,
                head,
            ],
            &[0x4b642d, green, green, green],
            Y,
        );
        b.breeze_from(start, ROOT_FLEX);
        b.breeze_from(start + 2, flex);
        b.normals_from(start, |_| Y + axis * 0.35);
    }
    let phase = d.r() * TAU;
    let petal = d.pick(&[0xffe1a4, 0xfbac2e, 0xffcf50, 0xf7e6b8]);
    let r = d.between(0.038, 0.074);
    let start = b.len();
    for i in 0..4 {
        let a = phase + i as f32 * TAU / 4.;
        let dir = v(a.cos(), 0., a.sin());
        let tip = head + (dir + Y * (0.34 + 0.35 * dir.x)) * r;
        let shoulder = head.lerp(tip, 0.72);
        let width = dir.cross(Y) * r * 0.48;
        b.face(
            &[head, shoulder - width, tip, shoulder + width],
            &[0xc97526, petal, tint(petal, 1.12), petal],
            Y,
        );
    }
    b.breeze_from(start, flex);
}

#[test]
fn grass_beyond_the_survey_matches_unsurveyed_country() {
    for (seed, x, z) in [(7, 640., -180.), (118, 42., -552.), (42, -570., -38.)] {
        assert_eq!(
            growth(seed, x, z),
            (country::moisture(seed % valley::PAGES as u64, x, z), 0.)
        );
    }
}

#[test]
fn grass_roots_follow_the_collision_diagonal_at_both_distances() {
    use bevy::mesh::VertexAttributeValues;
    let seed = 7;
    let key = (-1, -8);
    let rows = heights(seed, key);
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
}

#[cfg(test)]
mod tests;
