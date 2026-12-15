//! Packed ochre clay in the working yard. Runnels keep dark fines.
//! Shingle, shell grit and stems catch on the firmer shoulders.
use super::{Tile, brush::*};
use glam::{Vec2, Vec4, vec2, vec4};

const SILT: Vec4 = vec4(0.40, 0.44, 0.54, 0.95);
const LOAM: Vec4 = vec4(1.13, 0.96, 0.85, 0.50);
const DUST: Vec4 = vec4(1.40, 1.44, 1.17, 0.22);

pub fn earth(b: Brush, p: Vec2) -> Vec4 {
    let hollow = b.fork(1).wash(p, 5, 6);
    let bank = b.fork(2).wash(p, 11, 15);
    let chip = b.fork(3).wash(p, 42, 51);
    let sand = b.fork(4).wash(p, 158, 179);
    let q = p + vec2(0.09 * hollow + 0.022 * bank + 0.005 * chip, 0.);
    let channel = b.fork(5).wash(q, 16, 6);
    let wet = 0.47 * hollow + 0.34 * channel + 0.31 * bank + 0.19 * chip;
    let loam = LOAM.lerp(SILT, ramp(0.02, 0.66, wet + 0.07 * sand));
    let soil = loam.lerp(DUST, ramp(-0.032, -0.51, wet));
    tone(soil, 1. + 0.21 * chip + 0.21 * sand + 0.08 * bank)
}

fn pebble(tile: &mut Tile, r: &mut Brush, p: Vec2, size: f32) {
    let axis = r.direction() * size;
    let width = size * r.pick(0.42, 0.94);
    let clay = tile.at(p);
    let slate = vec4(0.62, 0.87, 1.11, 0.38);
    let shell = vec4(1.76, 1.70, 1.53, 0.24);
    let chip = slate.lerp(shell, r.pick(0., 1.));
    let color = chip.lerp(clay, 0.44 * clay.w);
    let up = r.direction();
    let patch = 1.2 * axis;
    tile.stamp(p, patch, width * 1.26, |q, ink| {
        let cut = (q.x + q.y * 0.5).abs().max((q.y - 0.22 * q.x).abs());
        let d = cut.max(0.69 * (q.y.abs() + q.x.abs()));
        let cavity = ramp(1., 0.68, d);
        let edge = ramp(0.76, 0.53, d);
        let bevel = ramp(0.1, 0.46, q.dot(up));
        let face = tone(color, 0.92 + 0.29 * bevel - 0.10 * d);
        *ink = ink.lerp(SILT, cavity * 0.84).lerp(face, edge);
    });
}

pub fn scatter(tile: &mut Tile, b: Brush) {
    let mut gravel = b.fork(101);
    for _ in 0..510 {
        let p = gravel.point();
        let porous = tile.at(p).w;
        let size = gravel.pick(2.2, 8.4) * (1.13 - porous * 0.75);
        pebble(tile, &mut gravel, p, size);
        for _ in 0..5 {
            let q = p + gravel.direction() * gravel.pick(3., 18.);
            let scale = gravel.pick(0.48, 1.86);
            pebble(tile, &mut gravel, q, scale);
        }
    }

    let mut straw = b.fork(102);
    for _ in 0..66 {
        let p = straw.point();
        let d = straw.direction();
        for _ in 0..3 {
            let stem = d + 0.49 * straw.direction();
            let q = p + straw.direction() * straw.pick(0., 9.);
            let axis = stem * straw.pick(2., 8.);
            let husk = vec4(1.71, 1.47, 0.71, 0.48);
            tile.stroke(q, axis, 1.85, SILT, 0.87);
            tile.stroke(q + 0.67 * stem.perp(), axis, 1.21, husk, 0.97);
        }
    }
}
