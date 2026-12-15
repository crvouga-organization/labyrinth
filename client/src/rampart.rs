//! The same surveyed run supplies its fitted stone, both visibility levels
//! and the jambs of the one moving slab. All positions are in world metres.
use super::paint::*;
use std::collections::BTreeMap;
use wire::{
    Block, Layout, P, p, region,
    valley::{self, LIFT, Portal},
};

mod stone;
#[cfg(test)]
mod tests;

const JOINT: u32 = 0x16242b;
const IRON: u32 = 0x314147;
const SHALE: u32 = 0x576363;
const CHALK: u32 = 0x90958a;
const PATINA: u32 = 0x547569;
const BRASS: u32 = 0xc48747;

// The standalone workshop can also fit against the previous Paint contract.
// The client's inherent pigment methods take precedence when available.
#[allow(dead_code)]
trait UntaggedPaint {
    fn surface(&mut self, _id: u8) {}
    fn exposure(&mut self, _contact: f32, _damp: f32, _wear: f32) {}
}
impl UntaggedPaint for Paint {}

/// Each unsplit block belongs to its centre tile. A pair always has the same
/// world origin, even where the footprint straddles a visibility boundary.
pub(super) fn batches(m: &Layout, mut emit: impl FnMut(P, Paint, Paint)) {
    let walls = valley::walls(m.seed);
    let gates = valley::gates(m.seed);
    let mut tiles = BTreeMap::<_, Vec<_>>::new();
    for r in walls {
        tiles.entry(region::key(r.center)).or_default().push(r);
    }
    for gate in &gates {
        tiles.entry(region::key(gate.center)).or_default();
    }
    for (tile, runs) in tiles {
        let mut near = Paint::default();
        let mut far = Paint::default();
        for r in runs {
            let jamb = gates.iter().any(|g| abutment(g, r).is_some());
            stone::place(m.seed, r, jamb, &mut near, &mut far);
        }
        for (i, g) in gates.iter().enumerate() {
            if region::key(g.center) == tile {
                frame(&mut near, i, g, walls, true);
                frame(&mut far, i, g, walls, false);
            }
        }
        let half = region::SIZE * 0.5;
        emit(region::corner(tile) + p(half, half), near, far);
    }
}

fn axes(p: &Portal) -> (Vec3, Vec3) {
    let n = v(p.outward.x, 0., p.outward.z);
    (Y.cross(n), n)
}

// A wall seated at either end of the lintel. Return its signed centre and
// half-depth along the road. Keep foliage out of the sliding guides.
fn abutment(g: &Portal, r: &Block) -> Option<(f32, f32)> {
    let (along, side) = g.offset(r.center);
    let (w, d) = if g.outward.x == 0. {
        (r.half.x, r.half.z)
    } else {
        (r.half.z, r.half.x)
    };
    ((side - g.half_width).abs() <= w + 0.02 && along.abs() <= d + 0.02).then_some((along, d))
}

fn jamb_depth(g: &Portal, walls: &[Block], face: f32) -> f32 {
    walls
        .iter()
        .filter_map(|r| abutment(g, r))
        .map(|(along, d)| d + face * along)
        .fold(0.94, f32::max)
}

pub(super) fn lamp_center(seed: u64, i: usize, face: f32) -> Vec3 {
    let g = valley::gates(seed)[i];
    let depth = jamb_depth(&g, valley::walls(seed), face);
    lens(&g, face, depth)
}

fn lens(g: &Portal, face: f32, depth: f32) -> Vec3 {
    v(g.center.x, g.base + LIFT + 0.42, g.center.z) + axes(g).1 * (face * (depth + 0.54))
}

fn lantern(b: &mut Paint, c: Vec3, x: Vec3, n: Vec3, near: bool) {
    b.surface(0);
    if !near {
        b.slab(c, x * 0.52, Y * 0.48, n * 0.52, 0xf2b660);
        return;
    }
    b.spar(c + Y * 0.19, c + Y * 0.38, 0.49, 0.22, PATINA, 8);
    b.spar(c - Y * 0.24, c + Y * 0.19, 0.24, 0.36, 0xffd88a, 8);
    b.spar(c - Y * 0.32, c - Y * 0.23, 0.22, 0.31, BRASS, 8);
    for rib in [x, -x, n, -n] {
        b.beam(
            c - Y * 0.24 + rib * 0.26,
            c + Y * 0.2 + rib * 0.38,
            0.047,
            JOINT,
        );
    }
}

// The raised door itself is the high silhouette. Its open rails end above
// the lintel. Leave the full swept depth (±0.8 m) clear at every lift.
fn frame(b: &mut Paint, i: usize, g: &Portal, walls: &[Block], near: bool) {
    let (x, z) = axes(g);
    let o = v(g.center.x, g.base, g.center.z);
    let w = g.half_width;
    for face in [-1., 1.] {
        let n = z * face;
        let depth = jamb_depth(g, walls, face);
        let brow = o + n * depth + Y * LIFT;
        b.surface(1);
        b.exposure(0.12, 0.31, 0.23);
        // A shallow passage under the cut header, carried by the solid returns.
        let thickness = depth + 0.2 - 0.86;
        b.slab(
            brow + Y * 1.13 + n * (0.2 - thickness * 0.5),
            x * (2. * w + 1.44),
            Y * 0.91,
            n * thickness,
            0x887452,
        );
        b.slab(
            brow + Y * 1.68 + n * 0.12,
            x * (2. * w + 1.74),
            Y * 0.21,
            n * 0.48,
            0xb8a26e,
        );
        b.surface(4);
        b.slab(
            brow + Y * 0.78 + n * 0.26,
            x * (2. * w + 0.62),
            Y * 0.24,
            n * 0.19,
            0x694a32,
        );
        for side in [-1., 1.] {
            let u = x * side;
            // Rebate rails into the stone. A track or gauge flush with the
            // surveyed return flickers against it along the entire opening.
            let track = o + n * 0.91 + u * (w + 0.168);
            let h = LIFT + 3.02;
            b.surface(4);
            b.slab(track + Y * (0.5 * h), x * 0.32, Y * h, n * 0.21, 0x61412b);
            if !near {
                continue;
            }
            b.surface(0);
            b.slab(track + Y * h, x * 0.31, Y * 0.2, n * 0.24, PATINA);
            let post = o + n * depth + u * (w + 0.166);
            b.slab(
                post + Y * (LIFT * 0.5 + 0.37),
                x * 0.3,
                Y * (LIFT + 0.82),
                n * 0.15,
                IRON,
            );
            b.slab(
                post + Y * (LIFT * 0.5) + n * 0.081,
                x * 0.069,
                Y * LIFT,
                n * 0.02,
                BRASS,
            );
            for tick in 0..=LIFT as i32 {
                let a = post + Y * (0.2 + tick as f32) + n * 0.096;
                let half = x * 0.13;
                let up = Y * 0.068;
                b.face(
                    &[a - half, a + half, a + half + up, a - half + up],
                    &[JOINT, JOINT, CHALK, PATINA],
                    n,
                );
            }
        }
        if near {
            seal(b, brow + n * 0.21 + Y * 1.23, x, n, 0.32, i);
        }
        lantern(b, lens(g, face, depth), x, n, near);
    }
}

// Broken bronze sun in a dark, faceted well. Reuse its outline on the
// stone header, so the crossing is identifiable with the gate raised.
fn seal(b: &mut Paint, center: Vec3, x: Vec3, n: Vec3, r: f32, gate: usize) {
    const RIM: [(f32, f32); 8] = [
        (0., 1.),
        (0.71, 0.71),
        (1., 0.),
        (0.71, -0.71),
        (0., -1.),
        (-0.71, -0.71),
        (-1., 0.),
        (-0.71, 0.71),
    ];
    let point = |j: usize| {
        let (dx, dy) = RIM[j % 8];
        (x * dx + Y * dy) * r
    };
    let center = center + n * 0.004;
    for j in 0..8 {
        let (a, c) = (point(j), point(j + 1));
        let rim = center + n * 0.014;
        b.face(&[center, center + a, center + c], &[JOINT, IRON, JOINT], n);
        b.face(
            &[
                center + a * 0.79,
                center + c * 0.79,
                rim + c * 0.94,
                rim + a * 0.94,
            ],
            &[PATINA, IRON, BRASS, PATINA],
            n,
        );
        if j != gate * 2 {
            let tip = rim + a * 0.74;
            let shaft = rim + a * 0.32;
            let flare = (point(j + 2)) * 0.14;
            b.face(
                &[tip, shaft + flare, rim + n * 0.008, shaft - flare],
                &[BRASS, 0xe2b976, PATINA, 0x925838],
                n,
            );
        }
    }
}

pub(super) fn door(index: usize, gate: &Portal) -> Paint {
    let mut b = Paint::default();
    let (x, z) = axes(gate);
    let w = gate.half_width - 0.01;
    let outer = index != 0;
    let metal = if outer { 0x765642 } else { BRASS };
    let height = LIFT + 1.;
    b.slab(Y * (height * 0.5), x * (w * 2.), Y * height, z * 1.4, JOINT);
    for n in [z, -z] {
        for side in [-1., 1.] {
            let u = x * side;
            let rail = n * 0.75 + u * (w - 0.15);
            // End each rail on the shoe. Coplanar iron and patina at the
            // measured stop otherwise shimmer just as the door comes down.
            b.slab(
                rail + Y * ((height + 0.24) * 0.5),
                x * 0.25,
                Y * (height - 0.24),
                n * 0.1,
                if outer { IRON } else { PATINA },
            );
            let breadth = w - 0.34;
            let plate = n * 0.735 + u * (0.03 + breadth * 0.5);
            for (a, c, color) in [
                (0.27, 1.12, IRON),
                (1.15, 3.71, SHALE),
                (3.74, height, IRON),
            ] {
                b.slab(
                    plate + Y * ((a + c) * 0.5),
                    x * breadth,
                    Y * (c - a),
                    n * 0.07,
                    color,
                );
            }
            for y in [0.47, 1.36, 3.47, 4.02] {
                let p = rail - u * 0.36 + Y * y;
                b.spar(p, p + n * 0.05, 0.091, 0.072, metal, 6);
                if outer {
                    // A thin run of oxide hangs from the actual ironwork.
                    let stain = p + n * 0.027;
                    let tip = stain - Y * (y * 0.34);
                    b.face(
                        &[stain - u * 0.062, stain + u * 0.048, tip],
                        &[metal, metal, IRON],
                        n,
                    );
                }
            }
        }
        b.slab(n * 0.75 + Y * 0.12, x * (w * 2.), Y * 0.24, n * 0.1, IRON);
        b.slab(
            n * 0.764 + Y * 0.28,
            x * (w * 2.),
            Y * 0.045,
            n * 0.066,
            metal,
        );
        if !outer {
            seal(&mut b, n * 0.772 + Y * 2.43, x, n, w.min(2.) * 0.62, index);
        }
    }
    b
}
