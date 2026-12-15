//! Indigo and unbleached yarn bundles in a reversing 2/2 twill.
//! The dyer leaves a broken sun and paired guard threads in the warp.
use super::{Tile, brush::*};
use glam::{Vec2, Vec4, vec2, vec4};

fn petal(q: Vec2) -> f32 {
    let q = q.abs();
    let along = q.x.max(0.5 * q.x + 0.8660254 * q.y);
    let across = if along == q.x {
        q.y
    } else {
        (0.8660254 * q.x - 0.5 * q.y).abs()
    };
    let shape = (along - 0.22).abs() * 5.9 + across * 10.;
    let leaf = ramp(1.09, 0.76, shape);
    let heart = ramp(0.078, 0.043, q.length());
    leaf.max(heart)
}

pub fn twill(b: Brush, p: Vec2) -> Vec4 {
    let dye = b.fork(1).wash(p, 6, 5);
    let warp = b.fork(2).wash(p, 68, 4);
    let weft = b.fork(3).wash(p, 7, 76);
    let yarn = p * 96. + 0.18 * vec2(weft, warp) + 0.29 * vec2(dye, weft);
    let ij = yarn.floor().as_ivec2();
    let turn = ij.x.rem_euclid(24);
    let cross = (turn.min(23 - turn) + ij.y).rem_euclid(4) < 2;
    let (across, fuzz) = if cross {
        (yarn.x, warp)
    } else {
        (yarn.y, weft)
    };
    let gap = ramp(0.24, 0.5, (phase(across) - 0.5).abs());
    let w = vec4(1.13, 1.07, 0.95, 0.59);
    let v = vec4(0.82, 0.91, 1.07, 0.47);
    let thread = if cross { w } else { v };

    // Quantise the motif to the loom, so individual yarns carry the dye.
    let pick = (ij.rem_euclid(glam::IVec2::splat(96)).as_vec2() + 0.5) / 96.;
    let row = (pick.y * 2.).floor();
    let q = vec2(phase(pick.x * 2. + 0.5 * row), phase(pick.y * 2.)) - 0.5;
    let sun = petal(q);
    let border = ((pick.y - 0.5).abs() - 0.431).abs();
    let dyed = if border < 0.018 || (border - 0.042).abs() < 0.005 {
        1.
    } else {
        0.
    };
    let band = thread.lerp(vec4(0.56, 0.63, 0.79, 0.63), dyed);
    let embroidery = vec4(1.75, 1.57, 0.92, 0.37);
    let relief = 1.08 - 0.27 * gap + 0.12 * fuzz + 0.10 * dye;
    tone(
        band.lerp(embroidery, sun * if cross { 0.96 } else { 0.72 }),
        relief,
    )
}

pub fn slubs(tile: &mut Tile, b: Brush) {
    let mut r = b.fork(101);
    for _ in 0..550 {
        let center = r.point();
        let d = if r.pick(0., 1.) < 0.57 {
            Vec2::Y
        } else {
            Vec2::X
        };
        let slub = vec4(1.52, 1.43, 1.26, 0.56);
        tile.stroke(center, d * r.pick(1.5, 10.), 0.83, slub, r.pick(0.18, 0.63));
    }
}
