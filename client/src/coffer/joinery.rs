//! The shell and verdigris echo the fan relief on the sluice shutters.
//! The raised rim surrounds an open cavity the size of the physical load.
use super::*;
use std::f32::consts::TAU;

const TAR: u32 = 0x241c26;
const SAP: u32 = 0xae6335;
const OAK: u32 = 0x663626;
const OXIDE: u32 = 0x88402a;
const SEAM: u32 = 0x123f45;
const ENAMEL: u32 = 0x176366;
const BRASS: u32 = 0xe7a44c;
const LIGHT: u32 = 0xffd38c;
const VELVET: u32 = 0x742b36;
const STRAP: f32 = H.x * 0.661;

fn stud(b: &mut Paint, q: Vec3, out: Vec3) {
    b.spar(q, q + out * 0.013, 0.019, 0.012, BRASS, 6);
}

fn walls(b: &mut Paint, bottom: f32, top: f32) {
    let height = top - bottom;
    let y = bottom + 0.5 * height;
    let courses = 3;
    let h = height / courses as f32;
    for s in [-1., 1.] {
        // The rebates leave the exact clear width of the colliders.
        b.surface(8);
        b.block(
            v(s * (H.x - WALL * 0.5), y, 0.),
            v(WALL, height, 2. * H.z),
            OAK,
        );
        b.surface(4);
        b.block(
            v(0., y, s * (H.z - WALL * 0.5)),
            v(2. * (H.x - WALL), height, WALL),
            TAR,
        );
        for j in 0..courses {
            let level = bottom + (j as f32 + 0.5) * h;
            let color = [0x8c452d, 0xa1542d, 0x9b522f][j];
            b.surface(4);
            b.exposure(0.28, 0.33, 0.28);
            b.block(
                v(0., level, s * (H.z + 0.002)),
                v(2. * H.x, h - 0.006, 0.005),
                color,
            );
            b.surface(8);
            b.block(
                v(s * (H.x + 0.002), level, 0.),
                v(0.005, h - 0.006, 2. * H.z),
                color,
            );
        }
        b.surface(0);
        for hand in [-1., 1.] {
            let strap = v(hand * STRAP, y, s * (H.z + 0.01));
            b.block(strap, v(0.104, height, 0.013), SEAM);
            b.block(strap + Z * s * 0.008, v(0.072, height, 0.006), ENAMEL);
            for t in [-1., 1.] {
                let q = strap + Y * t * (height * 0.5 - 0.057) + Z * s * 0.011;
                stud(b, q, Z * s);
            }
            b.block(
                v(hand * (H.x - 0.04), y, s * (H.z + 0.009)),
                v(0.09, height, 0.016),
                OXIDE,
            );
            b.block(
                v(hand * (H.x + 0.009), y, s * (H.z - 0.045)),
                v(0.018, height, 0.105),
                BRASS,
            );
        }
    }
}

fn molding(b: &mut Paint, y: f32, height: f32, c: u32) {
    for side in [-1., 1.] {
        b.block(
            v(0., y, side * (H.z + 0.015)),
            v(2. * H.x + 0.042, height, 0.017),
            c,
        );
        b.block(
            v(side * (H.x + 0.017), y, 0.),
            v(0.012, height, 2. * (H.z + 0.014)),
            c,
        );
    }
}

pub(super) fn case() -> Paint {
    let mut b = Paint::default();
    b.surface(4);
    b.block(
        Y * (REST - 0.005) * 0.5,
        v(2. * H.x, REST - 0.005, 2. * H.z),
        OAK,
    );
    b.surface(7);
    // One bare patch of felt under the pearl cage. The nap and stitching
    // stay below its feet even after the relic has been taken out.
    b.block(Y * (REST - 0.0025), v(2. * H.x, 0.005, 2. * H.z), VELVET);
    b.surface(0);
    let pad = Y * (REST + 0.001);
    b.band(pad, X, -Z, 0.266, 0.284, 0., TAU, 0xb36642);
    for j in 0..6 {
        let a = TAU * j as f32 / 6.;
        let u = X * a.cos() + Z * a.sin();
        let w = Y.cross(u);
        let heel = pad + u * 0.291;
        b.face(
            &[
                heel,
                heel + u * 0.023 - w * 0.031,
                heel + u * 0.085,
                heel + u * 0.023 + w * 0.031,
            ],
            &[OXIDE, BRASS, 0xc27d42, OXIDE],
            Y,
        );
    }
    walls(&mut b, REST, RIM);
    molding(&mut b, 0.049, 0.098, SEAM);
    molding(&mut b, 0.106, 0.016, BRASS);
    molding(&mut b, RIM - 0.044, 0.061, ENAMEL);
    molding(&mut b, RIM - 0.009, 0.012, BRASS);
    for s in [-1., 1.] {
        // Two stationary knuckles under each of the rotating straps.
        let axis = v(s * STRAP, RIM, H.z);
        for t in [-1., 1.] {
            let q = axis + X * (0.079 * t);
            b.spar(q - X * 0.026, q + X * 0.026, 0.037, 0.037, OXIDE, 8);
            b.block(q - Y * 0.074 + Z * 0.009, v(0.044, 0.133, 0.018), BRASS);
        }
        // Iron side bails lie flat against the ends.
        let side = v(s * (H.x + 0.022), 0.294, 0.);
        for hand in [-1., 1.] {
            let q = side + Z * hand * 0.129;
            b.spar(q - X * s * 0.02, q + X * s * 0.013, 0.048, 0.034, SEAM, 8);
            b.beam(q, side + Z * hand * 0.088 - Y * 0.108, 0.023, BRASS);
        }
        b.spar(
            side - Y * 0.108 - Z * 0.094,
            side - Y * 0.108 + Z * 0.094,
            0.017,
            0.017,
            OXIDE,
            7,
        );
    }
    b
}

fn crown(b: &mut Paint) {
    let cut = WALL * 0.56;
    let underside = CROWN - WALL;
    let seat = CROWN - cut;
    b.surface(4);
    b.block(
        Y * (underside + seat) * 0.5,
        v(2. * H.x, seat - underside, 2. * H.z),
        SEAM,
    );
    let corners = |r: f32, y: f32| {
        let (x, z) = (H.x - r, H.z - r);
        [v(-x, y, -z), v(x, y, -z), v(x, y, z), v(-x, y, z)]
    };
    let low = corners(0., seat);
    let high = corners(cut, CROWN);
    for i in 0..4 {
        let j = (i + 1) % 4;
        b.face(
            &[low[i], low[j], high[j], high[i]],
            &[OXIDE, OXIDE, BRASS, LIGHT],
            Y,
        );
    }
    b.face(&high, &[OAK, SAP, SAP, OAK], Y);
    b.surface(0);
    for s in [-1., 1.] {
        let center = v(s * STRAP, CROWN + 0.003, 0.);
        b.block(center, v(0.104, 0.008, 2. * (H.z - cut)), SEAM);
        for t in [-1., 1.] {
            let q = center + Z * (H.z - cut) * t;
            let end = v(q.x, seat, t * (H.z + 0.013));
            b.slab((q + end) * 0.5, X * 0.104, end - q, Y * 0.011, ENAMEL);
            stud(b, q - Z * (0.092 * t) + Y * 0.004, Y);
        }
        let axis = v(s * STRAP, RIM, H.z);
        b.spar(axis - X * 0.05, axis + X * 0.05, 0.032, 0.032, BRASS, 9);
    }
    // The lining carries the negative of the six-lobed shell. It is
    // readable from the central aisle only when the lid swings back.
    let center = Y * (underside - 0.001);
    b.band(center, X, Z, 0.284, 0.297, 0., TAU, BRASS);
    for j in 0..6 {
        let a = j as f32 * TAU / 6.;
        let u = X * a.cos() + Z * a.sin();
        let across = Y.cross(u);
        let ridge = center + u * 0.15 - Y * 0.009;
        for s in [-1., 1.] {
            b.face(
                &[
                    center + u * 0.026,
                    center + u * 0.185 + across * (s * 0.071),
                    center + u * 0.277,
                    ridge,
                ],
                &[OXIDE, ENAMEL, JADE, LIGHT],
                -Y,
            );
        }
    }
}

fn escutcheon(b: &mut Paint) {
    // A hammered scallop on the front catches side light on alternating
    // folds. The horizontal pin below it carries the free-hanging pull.
    let foot = v(0., RIM + PULL_HEIGHT, -H.z - 0.009);
    for j in 0..9 {
        let ray = |k: f32| {
            let a = (k / 9. - 0.5) * 2.58;
            foot + v(0.329 * a.sin(), 0.291 * a.cos(), 0.)
        };
        let left = ray(j as f32);
        let top = ray(j as f32 + 0.5) - Z * 0.015;
        let right = ray(j as f32 + 1.);
        b.face(&[foot, left, top], &[OXIDE, ENAMEL, LIGHT], -Z);
        b.face(&[foot, top, right], &[BRASS, BRASS, OXIDE], -Z);
    }
    let hinge = v(0., RIM + PULL_HEIGHT, -H.z - PIN);
    b.spar(hinge - X * 0.103, hinge + X * 0.103, 0.024, 0.024, BRASS, 9);
    for s in [-1., 1.] {
        let q = hinge + X * s * 0.074;
        b.spar(q - X * 0.016, q + X * 0.016, 0.034, 0.034, SEAM, 8);
    }
}

pub(super) fn cover() -> Paint {
    let mut b = Paint::default();
    walls(&mut b, RIM, CROWN - WALL);
    molding(&mut b, RIM + 0.034, 0.051, SEAM);
    molding(&mut b, CROWN - WALL - 0.019, 0.022, BRASS);
    crown(&mut b);
    escutcheon(&mut b);
    b.translate(-v(0., RIM, H.z));
    b
}

pub(super) fn pull() -> Paint {
    let mut b = Paint::default();
    b.spar(-X * 0.045, X * 0.045, 0.028, 0.028, OXIDE, 8);
    let edge = |k: usize| {
        let a = k as f32 * TAU / 16.;
        v(a.sin() * 0.074, a.cos() * 0.077 - 0.089, -0.009)
    };
    for j in 0..16 {
        let warm = if (5..11).contains(&j) { LIGHT } else { BRASS };
        b.spar(edge(j), edge(j + 1), 0.013, 0.013, warm, 6);
    }
    b
}
