//! Two cuts through uneven growth. On the face fibres turn around old
//! branches. On the cap the same latewood bands encircle the pith.
use super::{Tile, brush::*};
use glam::{Vec2, Vec4, vec2, vec4};

const PITCH: Vec4 = vec4(0.32, 0.24, 0.28, 0.86);
const SAP: Vec4 = vec4(1.33, 1.23, 1.06, 0.52);
const SILVER: Vec4 = vec4(1.19, 1.55, 1.78, 0.39);

fn rings(years: f32, fibres: f32, resin: f32) -> Vec4 {
    let season = phase(years);
    let late = ramp(0.44, 0.91, season) * ramp(1., 0.92, season);
    let base = SAP.lerp(vec4(0.85, 0.57, 0.52, 0.31), 0.50 + 0.41 * resin);
    let open = tone(base, 1.07 + 0.15 * fibres + 0.075 * cycle(years));
    open.lerp(PITCH, (0.55 + 0.17 * resin) * late)
}

pub fn cut(b: Brush, p: Vec2, end: bool) -> Vec4 {
    let swell = b.fork(1).wash(p, 4, 7);
    let grit = b.fork(2).wash(p, 152, 164);
    let stain = b.fork(3).wash(p, if end { 7 } else { 3 }, 14);
    if end {
        // A round section around the pith. Ease only the outermost sapwood
        // into its neighbour, so the central rings stay round.
        let section = |x: f32| {
            let d = (phase(x) - 0.5).abs();
            let rim = (d - 0.415).max(0.);
            d - rim * rim / 0.17
        };
        let q = p + vec2(swell, stain) * 0.014;
        let radius = vec2(section(q.x), 0.955 * section(q.y)).length();
        let years = 43. * radius + 0.32 * cycle(radius * 8.) + 0.38 * swell + 0.076 * grit;
        let cut = rings(years, grit, stain);
        return cut.lerp(PITCH, 0.72 * ramp(0.025, 0., radius));
    }

    let local = p * vec2(3., 5.);
    let ij = local.floor().as_ivec2();
    let mut branch = b.fork(4).cell(ij.x, ij.y, 3, 5);
    let center = vec2(branch.pick(0.30, 0.70), branch.pick(0.28, 0.72));
    let mut d = (local - local.floor() - center) * vec2(1., 1.26);
    d.y += 0.24 * d.x * swell;
    let size = branch.pick(0.12, 0.29);
    let radius = d.length() / size;
    let knot = if branch.pick(0., 1.) < 0.55 {
        ramp(1., 0.13, radius)
    } else {
        0.
    };
    let bend = 0.023 * swell + 0.005 * stain - 0.36 * d.y * knot;
    let q = p + vec2(0., bend);
    let fibre = b.fork(5).wash(q, 26, 151);
    let curl = b.fork(6).wash(q, 4, 34);
    // Bands widen together through several years of good growth.
    let growth = 0.42 * cycle(q.y * 4.) + 0.17 * cycle(q.y * 9. + 0.13 * stain);
    let years = q.y * 31. + growth + 0.23 * curl + 0.05 * grit;
    let wood = rings(years, fibre + 0.44 * grit, 0.71 * stain + 0.29 * curl);
    let core = rings(6. * radius + 0.08 * fibre, fibre, 0.48).lerp(PITCH, 0.26 + 0.56 * knot);
    let face = wood.lerp(core, ramp(0.05, 0.69, knot));
    let salt = ramp(0.24, 0.95, swell - 0.37 * stain + 0.18 * fibre);
    face.lerp(SILVER, 0.75 * salt)
}

pub fn scuff(tile: &mut Tile, b: Brush, end: bool) {
    let mut r = b.fork(101);
    if end {
        // Radial checks open at the outside and run inward. The direction
        // is derived from the pith used by the ring field, across corners.
        let pith = Vec2::splat(super::N as f32 / 2.);
        for _ in 0..15 {
            let d = r.direction();
            let center = pith + d * r.pick(38., 127.);
            tile.stroke(center, d * r.pick(9., 48.), r.pick(0.72, 2.42), PITCH, 0.98);
        }
    }
    for _ in 0..if end { 490 } else { 1150 } {
        let center = r.point();
        let direction = if end {
            vec2(0.65, 0.78)
        } else {
            vec2(1., r.pick(-0.042, 0.042))
        };
        let axis = direction * r.pick(1.4, if end { 12. } else { 34. });
        let radius = r.pick(0.52, 1.78);
        let bright = r.pick(0., 1.) < 0.42;
        let pigment = if bright { SILVER } else { PITCH };
        tile.stroke(center, axis, radius, pigment, r.pick(0.15, 0.82));
        if !bright && radius > 1.22 {
            tile.stroke(center + direction.perp(), axis * 0.78, 1.1, SAP, 0.52);
        }
    }
}
