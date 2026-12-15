//! Country tiles travel with the viewer. Foliage density changes with distance,
//! but every ground diagonal and trunk comes from the same survey as Rapier.
use super::*;
use bevy::tasks::ComputeTaskPool;
use std::collections::BTreeMap;
use wire::region::{self, CELLS, STEP, Tile};

#[derive(Resource)]
pub(super) struct Cover(pub Handle<Surface>);
#[derive(Default)]
pub(super) struct Wood {
    center: Option<(u64, Tile)>,
    tiles: BTreeMap<Tile, (i32, Entity)>,
}
fn level((x, z): Tile, (i, j): Tile) -> i32 {
    let d = (x - i).pow(2) + (z - j).pow(2);
    match d {
        0..=2 => 2,
        3..=9 => 1,
        10..=196 => 0,
        _ => -1,
    }
}
pub(super) fn update(
    mut commands: Commands,
    g: Res<Game>,
    cover: Res<Cover>,
    mut meshes: ResMut<Assets<Mesh>>,
    mut wood: Local<Wood>,
) {
    let seed = g.map.seed;
    let tile = region::key(p(g.eye.x, -g.eye.z));
    if wood.center == Some((seed, tile)) {
        return;
    }
    let same = wood.center.is_some_and(|(old, _)| old == seed);
    wood.center = Some((seed, tile));
    wood.tiles.retain(|&cell, &mut (old, e)| {
        if same && old == level(cell, tile) {
            return true;
        }
        commands.entity(e).despawn();
        false
    });
    // Independent jobs own their Paint arrays. Only the main thread installs meshes.
    let fresh = ComputeTaskPool::get().scope(|scope| {
        for i in -14..=14 {
            for j in -14..=14 {
                let cell = (tile.0 + i, tile.1 + j);
                let lod = level(cell, tile);
                if lod >= 0 && !wood.tiles.contains_key(&cell) {
                    scope.spawn(async move { (cell, lod, paint(seed, cell, lod)) });
                }
            }
        }
    });
    for (cell, lod, b) in fresh {
        if b.len() == 0 {
            continue;
        }
        let e = commands
            .spawn((
                Mesh3d(meshes.add(b.mesh())),
                MeshMaterial3d(cover.0.clone()),
            ))
            .id();
        wood.tiles.insert(cell, (lod, e));
    }
}

fn colour(a: u32, b: u32, t: f32) -> u32 {
    let t = t.clamp(0., 1.);
    let blend =
        |i| ((((a >> i) & 255u32) as f32 * (1. - t) + ((b >> i) & 255u32) as f32 * t) as u32) << i;
    blend(16) | blend(8) | blend(0)
}
fn verge(x: f32, z: f32) -> f32 {
    if (region::MILL_END..=region::WALL_START).contains(&z) {
        (x - country::trail(z)).abs()
    } else {
        100.
    }
}
pub(super) fn pigment(seed: u64, x: f32, z: f32, h: f32) -> u32 {
    let wet = country::moisture(seed, x, z);
    let grain = (x * 0.758 + z * 0.33).sin() * (x * 0.241 - z * 0.74).cos();
    let grass = colour(0xb1b24f, 0x345e40, wet + 0.112 * grain);
    let grass = colour(grass, 0x8f925b, (h - 8.) * 0.055);
    let dirt = colour(0x966339, 0xe2ba7c, 0.45 + 0.31 * grain);
    colour(dirt, grass, (verge(x, z) - 0.77) * 0.74)
}
fn paint(seed: u64, key: Tile, lod: i32) -> Paint {
    let mut b = Paint::default();
    let q = region::corner(key);
    let grid = |i: usize, j: usize| {
        let x = q.x + i as f32 * STEP;
        let z = q.z + j as f32 * STEP;
        let h = region::sample(seed, x, z);
        (v(x, h, z), pigment(seed, x, z, h))
    };
    let rows: [[_; CELLS + 1]; CELLS + 1] =
        std::array::from_fn(|j| std::array::from_fn(|i| grid(i, j)));
    for j in 0..CELLS {
        for i in 0..CELLS {
            let (a, ca) = rows[j][i];
            if region::detailed(a.x + STEP * 0.5, a.z + STEP * 0.5) {
                continue;
            }
            let (f, cf) = rows[j + 1][i + 1];
            for (e, ce) in [rows[j][i + 1], rows[j + 1][i]] {
                b.face(&[a, e, f], &[ca, ce, cf], Y);
            }
        }
    }
    for tree in region::trees(seed, key) {
        let P { x, z } = tree.pos;
        let quality = if tree.pos == country::OAK {
            3
        } else {
            lod as u8
        };
        woodland::tree(
            &mut b,
            tree.seed,
            v(x, region::height(seed, x, z), z),
            tree.height,
            quality,
        );
    }
    if lod == 0 {
        return b;
    }
    let mut d = Dice(stream(stream(seed, key.0 as u64), key.1 as u64 ^ 674));
    let h = |i: usize, j: usize| rows[j][i].0.y;
    for _ in 0..if lod == 2 { 2700 } else { 360 } {
        let u = d.r() * CELLS as f32;
        let w = d.r() * CELLS as f32;
        let x = q.x + u * STEP;
        let z = q.z + w * STEP;
        if region::detailed(x, z) {
            continue;
        }
        let (i, j) = (u as usize, w as usize);
        let (u, w) = (u.fract(), w.fract());
        let y = h(i, j) * (1. - u.max(w))
            + h(i + 1, j + 1) * u.min(w)
            + h(i + 1, j) * (u - w).max(0.)
            + h(i, j + 1) * (w - u).max(0.);
        let base = v(x, y - 0.026, z);
        let wet = country::moisture(seed, x, z);
        let wave =
            (0.61 * x + 0.94 * z + (x * 0.51).sin() * 2.4).sin() * (z * 0.33 - x * 0.17).cos();
        let edge = verge(x, z) + wave * 0.23;
        if edge < d.between(0.72, 1.59) {
            if lod == 2 && d.r() < 0.42 {
                let size = d.between(0.025, 0.127);
                b.oval(
                    base + Y * 0.031,
                    v(size, size * 0.35, size * 0.69),
                    d.pick(&[0x8b7357, 0xcdaf83, 0x85624a]),
                    4,
                );
            }
            continue;
        }
        let growth = (0.3 + wet * 0.64 + wave * 0.37).clamp(0.08, 1.);
        let length = growth * d.between(0.23, 0.85) * (edge - 0.55).min(1.);
        let green = tint(colour(0xc3bf54, 0x50834a, wet), d.between(0.87, 1.15));
        let tip = colour(green, 0xffdf80, (wave - 0.28) * 1.26);
        for _ in 0..if lod == 2 { 4 } else { 2 } {
            let a = d.between(0., std::f32::consts::TAU);
            let radial = v(a.cos(), 0., a.sin());
            let r = base + radial * d.between(0.015, 0.14);
            let span = radial.cross(Y) * d.between(0.018, 0.091);
            let top = r + (Y * d.between(0.75, 1.16) + X * 0.18 + radial * 0.58) * length;
            let first = b.len();
            b.face(
                &[r - span, r + span, top],
                &[tint(green, 0.49), tint(green, 0.7), tip],
                Y,
            );
            b.breeze_from(first + 2, length * 1.56);
        }
        if lod == 2 && wave > 0.53 && d.r() < 0.28 {
            let head = base + Y * length + X * length * 0.24;
            let first = b.len();
            let petal = d.pick(&[0xffe1a4, 0xffb91c, 0xf7f4cb, 0xeeeac2]);
            b.face(
                &[
                    head - X * 0.054,
                    head + Z * 0.064,
                    head + X * 0.052,
                    head - Z * 0.064 - Y * 0.03,
                ],
                &[petal, GOLD, petal, petal],
                Y,
            );
            b.breeze_from(first, length * 1.56);
        }
    }
    b
}
