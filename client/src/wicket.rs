//! Spillway shutters. A pair of copper shells read as one fan when shut.
//! The worn side takes a palm. The reverse shows the compression braces.
use super::paint::*;
use std::f32::consts::FRAC_PI_2;
use wire::valley::wicket::{CLEAR, HALF, HEIGHT, JAMB, SPAN, THICK, Wicket};

#[cfg(test)]
mod tests;

const TAR: u32 = 0x211e1b;
const IRON: u32 = 0x323532;
const OXIDE: u32 = 0x804326;
const COPPER: u32 = 0xc87c45;
const POLISHED: u32 = 0xffcf82;
const PATINA: u32 = 0x35726b;
const SALT: u32 = 0x77af94;
const ASHLAR: u32 = 0xae9362;
const PIN: f32 = 0.043;
const SKIN: f32 = THICK * 0.2;
const BANDS: [f32; 2] = [0.29, HEIGHT - 0.23];

/// The hinge is the origin. After rotation +X points to the leading edge.
pub(super) fn leaf(index: usize) -> Paint {
    let mut b = Paint::default();
    let high = if index == 0 { -Z } else { Z };
    let heel = PIN + 0.004;
    let width = SPAN - heel;
    let center = X * (heel + width * 0.5) + Y * (HEIGHT * 0.5);
    // A rebated back keeps the seams dark even with sky behind the door.
    b.block(center, v(width, HEIGHT, SKIN), TAR);
    b.surface(8);
    let wood = [
        0x533728, 0x644432, 0x493026, 0x754933, 0x603c2c, 0x714a36, 0x4c3023,
    ];
    let step = width / wood.len() as f32;
    for i in 0..wood.len() {
        let x = heel + (i as f32 + 0.5) * step;
        let worn = x / SPAN;
        b.exposure(0.18, 0.34, worn * 0.35);
        b.block(
            v(x, HEIGHT * 0.5, 0.),
            v(step - 0.007, HEIGHT, SKIN * 2.),
            wood[(i + 3 * index) % wood.len()],
        );
    }
    b.surface(0);
    // Copper shoes, straps and a beaten lip at the free end. No part of
    // either relief extends past the collision box, even the palm roll.
    for n in [high, -high] {
        b.block(
            v(center.x, 0.085, 0.) + n * SKIN,
            v(width, 0.165, 0.019),
            PATINA,
        );
        b.block(
            v(SPAN - 0.033, center.y, 0.) + n * SKIN,
            v(0.066, HEIGHT, 0.025),
            OXIDE,
        );
        for y in BANDS {
            let root = v(heel, y, 0.) + n * 0.043;
            b.block(root + X * (width * 0.5), v(width, 0.136, 0.022), IRON);
            let end = root + X * (width * 0.67);
            b.face(
                &[
                    root - Y * 0.068,
                    root + Y * 0.068,
                    end + Y * 0.033,
                    end - Y * 0.033,
                ]
                .map(|q| q + n * 0.012),
                &[OXIDE, COPPER, PATINA, PATINA],
                n,
            );
            for t in [0.06, 0.39, 0.91] {
                let a = root + X * (t * width) + n * 0.012;
                b.spar(a, a + n * 0.019, 0.035, 0.025, COPPER, 6);
            }
        }
    }
    shell(&mut b, high);
    push_rail(&mut b, high);
    // A compression brace carries the high free corner back to the heel.
    let foot = v(heel + 0.091, BANDS[0] + 0.115, 0.);
    let head = v(SPAN - 0.10, BANDS[1] - 0.115, 0.);
    let run = head - foot;
    let across = run.normalize().cross(high);
    let mid = (foot + head) * 0.5;
    b.slab(
        mid - high * 0.047,
        run,
        across * 0.203,
        high * 0.033,
        PATINA,
    );
    b.slab(mid - high * 0.065, run, across * 0.066, high * 0.016, OXIDE);
    b
}

// The shell's raised folds catch a sidelight. Salt stays in the valleys.
fn shell(b: &mut Paint, n: Vec3) {
    let hub = v(SPAN - 0.087, 1.41, 0.) + n * (SKIN + 0.004);
    let ray = |i: usize, radius: f32| {
        let t = FRAC_PI_2 * i as f32 / 12.;
        hub + v(-1.11 * t.cos(), 0.77 * t.sin(), 0.) * radius
    };
    for j in (0..12).step_by(2) {
        let low = ray(j, 1.);
        let ridge = ray(j + 1, 1.04) + n * 0.031;
        let high = ray(j + 2, 1.);
        let base = hub + n * 0.007;
        b.face(&[base, low, ridge], &[OXIDE, PATINA, SALT], n);
        b.face(&[base, ridge, high], &[COPPER, PATINA, 0x194846], n);
        for (a, e) in [(low, ridge), (ridge, high)] {
            let lip = |p| (p - hub) * 0.9 + hub + n * 0.004;
            b.face(
                &[a, e, lip(e), lip(a)],
                &[COPPER, POLISHED, COPPER, OXIDE],
                n,
            );
        }
    }
    b.spar(hub, hub + n * 0.04, 0.083, 0.055, COPPER, 10);
}

fn push_rail(b: &mut Paint, n: Vec3) {
    let end = SPAN - 0.10;
    let plate = v(end - 0.49, 1.11, 0.) + n * 0.038;
    b.block(plate, v(0.98, 0.255, 0.016), PATINA);
    // The end farthest from the hinge gives the most leverage. Repeated
    // handling cuts through the verdigris there first.
    let roll = plate + n * 0.011;
    let cut = |u: f32, t: f32| roll + X * u + Y * (t.sin() * 0.087) + n * (t.cos() * 0.031);
    for j in -2..2 {
        let a = j as f32 * FRAC_PI_2 * 0.5;
        let e = a + FRAC_PI_2 * 0.5;
        b.face(
            &[cut(-0.46, a), cut(0.46, a), cut(0.46, e), cut(-0.46, e)],
            &[OXIDE, COPPER, POLISHED, PATINA],
            n,
        );
    }
    for t in [-1., 1.] {
        b.block(roll + X * (0.46 * t), v(0.039, 0.221, 0.053), IRON);
    }
}

/// Stationary work in survey axes. Only the head spans the passage.
pub(super) fn frame(w: Wicket) -> Paint {
    let mut b = Paint::default();
    let down = v(w.outward.x, 0., w.outward.z);
    let along = Y.cross(down);
    let origin = v(w.center.x, w.base, w.center.z);
    let head = origin + Y * (HEIGHT + 0.06);
    for i in 0..2 {
        let hinge = w.hinge(i);
        let pin = v(hinge.x, w.base, hinge.z);
        let side = (pin - origin).normalize();
        let jamb = pin + side * CLEAR;
        b.surface(1);
        // Bury the jamb foot below the maximum surveyed fall. No threshold
        // crosses the floor or lifts the terrain under a moving shutter.
        let mut bottom = -1.11;
        for (top, stone) in [
            (0.21, 0x736955),
            (0.73, 0x948561),
            (1.56, ASHLAR),
            (2.22, 0x97805a),
            (HEIGHT + 0.06, 0xb79e74),
        ] {
            let damp = (1. - top / HEIGHT).clamp(0., 1.);
            b.exposure(0.21, damp, 0.12);
            b.slab(
                jamb + side * 0.194 + Y * ((bottom + top) * 0.5),
                side * 0.388,
                Y * (top - bottom - 0.009),
                down * (2. * JAMB + 0.25),
                stone,
            );
            bottom = top;
        }
        b.surface(0);
        b.spar(
            pin - Y * 0.055,
            pin + Y * (HEIGHT + 0.061),
            PIN,
            PIN,
            IRON,
            10,
        );
        for y in BANDS {
            let center = pin + Y * y;
            // The shoulder sits behind the closed door to resist a shove
            // from below. Keep the open quarter-turn on the downhill side free.
            let stop = center - down * (THICK * 0.5 + 0.075);
            b.slab(stop, side * 0.48, Y * 0.195, down * 0.15, OXIDE);
            b.slab(
                center + side * (THICK * 0.5 + 0.084),
                side * 0.162,
                Y * 0.151,
                down * 0.22,
                IRON,
            );
            b.spar(
                center - Y * 0.096,
                center + Y * 0.096,
                PIN + 0.002,
                PIN + 0.002,
                COPPER,
                10,
            );
            b.slab(
                stop - down * 0.08,
                side * 0.31,
                Y * 0.064,
                down * 0.02,
                PATINA,
            );
        }
    }
    b.surface(1);
    b.exposure(0.22, 0.38, 0.13);
    b.slab(
        head + Y * 0.205,
        along * (2. * HALF + 0.92),
        Y * 0.41,
        down * (2. * JAMB + 0.36),
        ASHLAR,
    );
    b.slab(
        head + Y * 0.47,
        along * (2. * HALF + 1.13),
        Y * 0.12,
        down * (2. * JAMB + 0.49),
        0x887248,
    );
    // A salt-bleached keystone and recessed copper flutes catch the sky.
    for face in [down, -down] {
        let brow = head + face * (JAMB + 0.18);
        b.surface(1);
        b.slab(
            brow + Y * 0.31,
            along * 0.46,
            Y * 0.70,
            face * 0.25,
            0xd4bb82,
        );
        b.surface(0);
        for step in 1..=6 {
            for sign in [-1., 1.] {
                let root = brow + along * (sign * (0.164 + 0.24 * step as f32));
                b.slab(
                    root + Y * 0.213,
                    along * 0.071,
                    Y * 0.23,
                    face * 0.061,
                    PATINA,
                );
            }
        }
        let boss = brow + Y * 0.28 + face * 0.12;
        b.spar(boss, boss + face * 0.06, 0.157, 0.108, OXIDE, 8);
        b.spar(
            boss + face * 0.06,
            boss + face * 0.087,
            0.105,
            0.064,
            PATINA,
            8,
        );
    }
    b
}
