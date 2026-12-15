//! The heron cistern. The outbound bird glides uphill into sunlight, its
//! companion folds a wing on the way down. Both face their next turn.
use super::paint::*;
use bevy::prelude::Vec3;
use std::f32::consts::{PI, TAU};
use wire::{Layout, height, stream};

const INDIGO: u32 = 0x173549;
const BRASS: u32 = 0xd38142;
const VERDIGRIS: u32 = 0x62b79f;
const MILK: u32 = 0xfff4ce;

pub(super) fn build(m: &Layout) -> Paint {
    let mut b = Paint::default();
    let mut d = Dice(stream(m.seed, 0x6865726f6e));
    let side = m.bend.signum();
    let across = X * side;
    // The aqueduct uses a common sill for both sides of the ramp. Mounting
    // each end relative to the sloping path would change the pipe gradients.
    let sill = wire::works_bed(m.seed);
    let mount = |x, above_sill, z| v(x, sill + above_sill, z);
    let outward = mount(m.bend, 4.04, 23.6);
    let home = mount(0., 3.82, 19.4);
    heron(&mut b, outward, -across, -Z, true);
    heron(&mut b, home, across, Z, false);

    // Support the feed and return pipes against the solid side walls.
    let outer_x = m.bend + 2. * side;
    let high = mount(outer_x, 3.84, 21.28);
    let low = mount(-2. * side, 3.58, 21.23);
    station(m.seed, &mut b, &mut d, low, across, Z, 1.08);
    station(m.seed, &mut b, &mut d, high, -across, -Z, 4.52);
    let saddle = mount(outer_x, 5.46, 18.);
    pipe(&mut b, saddle, saddle - across * 4., 0.135);
    b.beam(
        saddle + Y * 0.85,
        saddle + Y * 0.85 - across * 4.,
        0.22,
        WOOD,
    );
    for s in [0.3, 3.7] {
        let q = saddle - across * s;
        b.beam(q + Y * 0.9, q - Y * 0.15, 0.115, WOOD);
        b.beam(
            q + Y * 0.78,
            q - Y * 0.16 + across * (2. - s) * 0.54,
            0.103,
            DARK,
        );
        for _ in 0..4 {
            let a = q + across * (2. - s) * d.between(0., 0.39);
            let len = d.between(0.38, 1.28);
            runner(&mut b, &mut d, a, Z, len, 0.);
        }
    }
    portal(m.seed, &mut b, &mut d);
    cistern(&mut b, mount(4.67, 8.48, 24.812));
    fishpond(m.seed, &mut b, &mut d, mount(outer_x, 2.44, 14.48), -across);
    // The return landing gets the same pipe fittings as the upper landing.
    station(
        m.seed,
        &mut b,
        &mut d,
        mount(m.bend, 2.42, 12.4),
        Z,
        -across,
        1.21,
    );
    b
}

// A carp in fired slip leads the eye up the slope. This first turn is seen
// from two metres away so even the thin gold outlines have a physical lip.
fn fishpond(seed: u64, b: &mut Paint, d: &mut Dice, wall: Vec3, n: Vec3) {
    let p = |x: f32, y: f32, z: f32| wall + Z * x + Y * y + n * z;
    let edge = |x: f32| height(seed, wall.z + x) - height(seed, wall.z);
    let run = Z + Y * edge(1.);
    b.slab(p(0., 0., 0.06), run * 3.67, Y * 2.57, n * 0.148, INDIGO);
    for j in -6..6 {
        let a = j as f32 * 0.3;
        let e = a + 0.297;
        for i in -4..4 {
            let tile = |x: f32, t: f32| p(x, edge(x) + t * 0.306, 0.14);
            let y = i as f32;
            let c = tint(0x21616c, d.between(0.87, 1.09) - y.abs() * 0.065);
            b.face(
                &[tile(a, y), tile(e, y), tile(e, y + 0.99), tile(a, y + 0.99)],
                &[tint(c, 0.85), c, c, tint(c, 1.09)],
                n,
            );
        }
    }
    for s in [-1., 1.] {
        let x = s * 1.785;
        pipe(
            b,
            p(x, edge(x) - 1.31, 0.156),
            p(x, edge(x) + 1.31, 0.156),
            0.069,
        );
        for (h, w, c) in [(1.194, 0.143, COPPER), (1.087, 0.037, GOLD)] {
            b.slab(p(0., h * s, 0.162), run * 3.59, Y * w, n * w, c);
        }
    }
    // Shoals of little crescents travel around the tail.
    for (x, y, r) in [
        (-0.971, -0.11, 0.327),
        (0.54, 0.34, 0.575),
        (1.238, -0.101, 0.354),
    ] {
        for j in 0..3 {
            let size = r + j as f32 * 0.104;
            b.band(
                p(x, y, 0.148 + 0.003 * j as f32),
                Z,
                Y,
                size,
                size + 0.018,
                0.11 + j as f32 * 1.5,
                1.89 + j as f32 * 1.5,
                VERDIGRIS,
            );
        }
    }
    let petal = |b: &mut Paint, a: Vec3, e: Vec3, w: f32, c| {
        let shoulder = a.lerp(e, 0.61) + n * 0.002;
        let u = (e - a).normalize().cross(n) * w;
        b.face(&[a, shoulder + u, e, shoulder - u], &[BRASS, c, MILK, c], n);
    };
    for (x, y, span, tilt, spread) in [
        (-1.03, 0.369, 0.288, -0.33, 2_i32),
        (1.07, -0.408, 0.433, 0.167, 3),
        (-1.247, -0.773, 0.251, 0.241, 1),
    ] {
        let a = p(x, y, 0.161);
        for i in -spread..=spread {
            let t = i as f32 * 0.47 + tilt;
            let e = a + (Z * t.sin() + Y * t.cos()) * (span - 0.036 * (i as f32).abs());
            petal(
                b,
                a,
                e + n * (i + 3) as f32 * 0.002,
                0.045 + 0.062 * span,
                if i.abs() < 2 { MILK } else { ROSE },
            );
        }
        for s in [-1., 1.] {
            petal(
                b,
                a,
                p(x + span * s * 0.845, y - 0.037, 0.17),
                span * 0.076,
                VERDIGRIS,
            );
        }
    }
    let tail = p(-0.64, -0.325, 0.187);
    for (x, y, w) in [(-1.414, -0.002, 0.144), (-0.967, -0.925, 0.11)] {
        petal(b, tail, p(x, y, 0.177), w, GOLD);
    }
    petal(
        b,
        p(0.102, 0.175, 0.18),
        p(-0.278, 0.716, 0.18),
        0.112,
        ROSE,
    );
    // A bowed spine, forked tail and asymmetric pectoral fins.
    let body = [
        (-0.719, -0.349, 0.05),
        (-0.438, -0.257, 0.125),
        (-0.296, -0.14, 0.194),
        (-0.123, 0.076, 0.286),
        (0.089, 0.225, 0.326),
        (0.379, 0.335, 0.341),
        (0.575, 0.369, 0.303),
        (0.801, 0.334, 0.198),
        (1.015, 0.295, 0.049),
    ];
    for seg in body.windows(2) {
        let (x, y, h) = seg[0];
        let (u, v, r) = seg[1];
        let enamel = |x: f32| tint(ROSE, 1.05 - (x * 1.32).abs() * 0.24);
        b.face(
            &[
                p(x, y - h, 0.192),
                p(u, v - r, 0.192),
                p(u, v + r, 0.192),
                p(x, y + h, 0.192),
            ],
            &[MILK, MILK, enamel(u), enamel(x)],
            n,
        );
    }
    for i in 0..4 {
        let (x, y, _) = body[i + 2];
        for j in -1..=1 {
            if i == 0 && j == -1 {
                continue;
            }
            let t = j as f32;
            b.band(
                p(x + 0.012 * t, y + 0.116 * t + 0.014, 0.197),
                Z,
                Y,
                0.077,
                0.094,
                -1.151,
                1.02,
                if i == 3 { COPPER } else { GOLD },
            );
        }
    }
    let eye = p(0.727, 0.411, 0.201);
    b.band(eye, Z, Y, 0.044, 0.086, 0., TAU, MILK);
    b.band(eye, Z, Y, 0.001, 0.044, 0., TAU, INDIGO);
    let glint = eye + Z * 0.018 + Y * 0.014;
    b.spar(glint, glint + n * 0.008, 0.013, 0.011, MILK, 6);
    b.band(
        p(0.948, 0.319, 0.197),
        Z,
        Y,
        0.431,
        0.453,
        2.48,
        3.86,
        BRASS,
    );
    for (x, y, r) in [
        (1.143, 0.311, 0.041),
        (1.258, 0.398, 0.018),
        (1.324, 0.527, 0.064),
    ] {
        let a = p(x, y, 0.197);
        b.band(a, Z, Y, r * 0.84, r, 0.7, 5.986, VERDIGRIS);
        b.band(a, Z, Y, r * 0.755, r, 0.7, 2.1, MILK);
    }
    petal(
        b,
        p(0.376, 0.219, 0.204),
        p(0.109, -0.478, 0.204),
        0.112,
        GOLD,
    );
    for x in [-1.653, -1.477, 1.492, 1.63] {
        let len = d.between(0.79, 1.35);
        runner(b, d, p(x, edge(x) + 1.112, 0.175), n, len, 0.033);
    }
}

const GLASS_Y: f32 = -0.601;
const BRACKET_DROP: f32 = 1.7;

fn portal_axis(seed: u64) -> Vec3 {
    v(0., height(seed, 26.21) + 2.07, 26.21)
}

fn bracket(seed: u64, sign: f32) -> Vec3 {
    portal_axis(seed) + X * (sign * 3.28) + Y * (2.756 - BRACKET_DROP)
}

/// Middle of the milk glass, in +Z survey coordinates.
pub(super) fn lamp_center(seed: u64, sign: f32) -> Vec3 {
    bracket(seed, sign) + Z * 0.76 + Y * GLASS_Y
}

// The roofline follows the actual mouth of the passage. The sunlit face
// carries smaller versions of the ribs on the rain tank up on the ridge.
fn portal(seed: u64, b: &mut Paint, d: &mut Dice) {
    let q = portal_axis(seed);
    let arch = |angle: f32, r: f32| q + (X * angle.cos() + Y * angle.sin()) * r;
    for i in 0..19 {
        let t = PI * i as f32 / 19.;
        let e = t + PI / 19.;
        let a = arch(t, 2.21);
        let h = arch(e, 2.21);
        let cap = |p: Vec3| v(p.x, q.y + 2.81, p.z);
        b.face(&[a, cap(a), cap(h), h], &[BLUE, JADE, JADE, BLUE], Z);
        b.face(
            &[a, h, h - Z * 0.93, a - Z * 0.93],
            &[BLUE, BLUE, INDIGO, INDIGO],
            q - a,
        );
        let radius = if i == 9 { 2.892 } else { 2.514 };
        let c = if i == 9 {
            GOLD
        } else {
            d.pick(&[0xbf7751, 0xa85b42, 0xd68e57])
        };
        let stone = [
            arch(t, 2.21),
            arch(t + 0.002, radius),
            arch(e - 0.002, radius),
            arch(e, 2.21),
        ];
        b.face(&stone.map(|p| p + Z * 0.123), &[BRASS, c, c, BRASS], Z);
        for j in [0, 1, 3] {
            let l = stone[j];
            let r = stone[(j + 1) % 4];
            b.face(
                &[l, r, r + Z * 0.123, l + Z * 0.123],
                &[if j == 3 { INDIGO } else { COPPER }],
                (r - l).cross(Z),
            );
        }
    }
    b.band(q + Z * 0.137, X, Y, 2.221, 2.291, 0., PI, GOLD);
    b.band(q + Z * 0.15, X, Y, 2.052, 2.199, 0., PI, JADE);
    // The beam under the eaves is the sill of a small service footbridge.
    for (y, w, h, c) in [
        (2.89, 15.4, 0.32, DARK),
        (3.04, 15.72, 0.12, BRASS),
        (3.19, 15.88, 0.18, JADE),
    ] {
        b.block(q + Y * y, v(w, h, 0.79), c);
    }
    let walk = q + Y * 3.26 + Z * 0.21;
    b.beam(
        walk - X * 7.53 + Y * 0.83,
        walk + X * 3.14 + Y * 0.83,
        0.157,
        WOOD,
    );
    for i in -10..5 {
        let a = walk + X * i as f32 * 0.745;
        b.beam(a, a + Y * 0.88, 0.119, DARK);
        if i % 3 == 0 {
            b.spar(a + Y * 0.89, a + Y * 1.111, 0.106, 0.013, GOLD, 6);
        }
    }
    for s in [-1., 1.] {
        let u = X * s;
        let post = q + u * 2.592 - Z * 0.196;
        b.block(post - Y * 1.03, v(0.65, 2.142, 0.35), BLUE);
        b.block(post - Y * 0.981 + Z * 0.184, v(0.317, 2.088, 0.059), JADE);
        for y in [-1.899, -0.117] {
            b.block(post + Y * y, v(0.67, 0.325, 0.46), BRASS);
            b.block(post + Y * y + Y * 0.074, v(0.68, 0.055, 0.49), GOLD);
        }
        let hook = bracket(seed, s);
        let crown = hook + Y * BRACKET_DROP;
        b.beam(crown - Y * 4.82 - Z * 0.14, crown - Z * 0.14, 0.325, WOOD);
        b.beam(crown - Y * 1.235, crown - u * 1.18, 0.208, COPPER);
        b.beam(crown - Y * 1.768, crown + u * 1.93, 0.216, DARK);
        b.beam(hook, hook + Z * 0.951, 0.137, DARK);
        b.beam(hook - Y * 0.492, hook + Z * 0.615, 0.101, WOOD);
        lantern(b, lamp_center(seed, s) - Y * GLASS_Y);
        for x in [1.8, 2.07, 2.42, 2.55, 3.06, 3.58, 4.29, 4.56, 4.83] {
            let a = walk + u * x + Z * 0.214;
            let len = d.between(0.6, 1.42) + (x - 1.8) * 0.518;
            runner(b, d, a, Z, len, 0.36);
        }
    }
}

fn lantern(b: &mut Paint, hook: Vec3) {
    b.profile(
        hook,
        &[
            (-1.171, 0.028, BRASS),
            (-0.972, 0.167, BLUE),
            (-0.91, 0.223, GOLD),
            (-0.845, 0.203, CREAM),
            (GLASS_Y, 0.27, MILK),
            (-0.394, 0.21, BRASS),
            (-0.342, 0.348, JADE),
            (-0.151, 0.057, DARK),
            (0., 0.024, DARK),
        ],
        8,
    );
    for i in 0..4 {
        let t = i as f32 * PI * 0.5;
        let u = X * t.cos() + Z * t.sin();
        let shoulder = hook + u * 0.277 + Y * GLASS_Y;
        for y in [-0.898, -0.371] {
            b.beam(shoulder, hook + u * 0.211 + Y * y, 0.035, COPPER);
        }
    }
}

fn cistern(b: &mut Paint, q: Vec3) {
    // A ribbed reservoir with a bellied roof. Rolled copper joints
    // travel up the roof into a finial instead of stopping at the eaves.
    b.profile(
        q,
        &[
            (0., 1.49, INDIGO),
            (0.347, 1.726, COPPER),
            (0.509, 1.607, WOOD),
            (0.927, 1.34, BLUE),
            (3.733, 1.409, BRASS),
            (3.957, 1.579, INDIGO),
            (4.164, 2.116, BRASS),
            (4.33, 2.134, GOLD),
        ],
        12,
    );
    let rows = [
        (4.33, 2.134),
        (4.447, 1.743),
        (4.869, 1.402),
        (5.649, 1.149),
        (6.16, 0.706),
        (6.445, 0.271),
        (6.79, 0.103),
    ];
    for i in 0..16 {
        let pt = |j: usize, (h, r): (f32, f32)| {
            let a = j as f32 * TAU / 16.;
            q + (X * a.cos() + Z * a.sin()) * r + Y * h
        };
        for row in rows.windows(2) {
            let (a, h) = (pt(i, row[0]), pt(i, row[1]));
            b.face(
                &[a, h, pt(i + 1, row[1]), pt(i + 1, row[0])],
                &[JADE, VERDIGRIS, JADE, 0x206064],
                a - q,
            );
            if i % 2 == 0 {
                b.beam(a, h, 0.069, BRASS);
            }
        }
    }
    for i in 0..12 {
        let a = i as f32 * TAU / 12.;
        let u = X * a.cos() + Z * a.sin();
        let post = q + u * 1.408;
        b.beam(post + Y * 0.58, post + Y * 4.105, 0.176, COPPER);
        b.beam(post + Y * 3.342, post + u * 0.677 + Y * 4.192, 0.142, WOOD);
        let t = a + PI / 12.;
        let n = X * t.cos() + Z * t.sin();
        let window = q + n * 1.4 + Y * 2.68;
        let w = n.cross(Y);
        b.slab(window, w * 0.286, Y * 1.075, n * 0.046, INDIGO);
        b.slab(window + n * 0.03, w * 0.156, Y * 0.937, n * 0.044, CREAM);
        b.slab(window + n * 0.052, w * 0.305, Y * 0.085, n * 0.066, BRASS);
    }
    b.spar(q + Y * 6.65, q + Y * 7.89, 0.109, 0.028, BRASS, 8);
    b.band(q + Y * 7.406, X, Y, 0.36, 0.441, 0.21, TAU - 0.52, GOLD);
    b.oval(q + Y * 7.413, Vec3::splat(0.167), BRASS, 8);
}

// Shallow fired relief held inside the stone reveal. Small offsets separate
// successive enamel layers even as the player passes close along the wall.
fn heron(b: &mut Paint, wall: Vec3, right: Vec3, n: Vec3, dawn: bool) {
    let origin = wall + n * 0.16;
    let p = |x: f32, y: f32, z: f32| origin + right * x + Y * y + n * z;
    let rim = |a: f32| right * a.cos() + Y * a.sin();
    let body = if dawn { 0x206779 } else { 0x303860 };
    let wave = if dawn { VERDIGRIS } else { 0x82a1be };
    let sun = if dawn { 0xff9641 } else { 0xf1dba0 };
    // A stepped, round-headed ceramic tablet with a cast bronze lip.
    b.spar(wall, origin, 1.385, 1.318, COPPER, 32);
    for i in 0..32 {
        let a = i as f32 * TAU / 32.;
        let u = rim(a);
        let w = rim(a + TAU / 32.);
        b.face(
            &[
                p(0., 0., 0.008),
                origin + u * 1.29 + n * 0.008,
                origin + w * 1.29 + n * 0.008,
            ],
            &[body, INDIGO, INDIGO],
            n,
        );
        if i % 4 == 1 {
            let q = origin + u * 1.231 + n * 0.02;
            let t = n.cross(u);
            b.face(
                &[q - u * 0.085, q + t * 0.033, q + u * 0.057, q - t * 0.033],
                &[BRASS, GOLD, MILK, GOLD],
                n,
            );
        }
    }
    b.band(origin + n * 0.013, right, Y, 1.265, 1.303, 0., TAU, GOLD);
    b.band(
        origin + n * 0.014,
        right,
        Y,
        1.161,
        1.175,
        -1.8,
        4.26,
        VERDIGRIS,
    );
    let orb = p(0.466, 0.504, 0.019);
    b.band(orb, right, Y, 0.37, 0.39, 0.35, 5.12, GOLD);
    b.band(orb, right, Y, 0.001, 0.326, 0., TAU, sun);
    // Slip-painted water in three broken ribbons, each following the curve
    // of the plate. Shorter turquoise strokes catch the reflection.
    for (level, span, c) in [
        (-0.61, 0.98, JADE),
        (-0.79, 0.815, wave),
        (-0.94, 0.56, GOLD),
    ] {
        let at = |t: f32, w: f32| {
            let x = t * span;
            let h = level + (x * 6. + 7. * level).sin() * 0.061;
            p(x, h - w * (1. - t.abs()) * 0.18, 0.031)
        };
        for i in -9..9 {
            let a = i as f32 / 9.;
            let e = a + 1. / 9.;
            b.face(
                &[at(a, 0.), at(e, 0.), at(e, 1.), at(a, 1.)],
                &[c, c, body, body],
                n,
            );
        }
    }
    // Stretched trailing legs and the far wing.
    for y in [-0.293, -0.386] {
        b.face(
            &[
                p(-1.07, y, 0.036),
                p(-0.27, -0.175, 0.036),
                p(-0.25, -0.12, 0.036),
            ],
            &[GOLD, BRASS, MILK],
            n,
        );
    }
    let feather = |b: &mut Paint, root: Vec3, tip: Vec3, width: f32, c| {
        let shaft = root.lerp(tip, 0.42) + n * 0.004;
        let w = (tip - root).normalize().cross(n) * width;
        b.face(&[root, shaft + w, tip, shaft - w], &[wave, c, MILK, c], n);
    };
    for i in 0..6 {
        let t = i as f32 / 5.;
        feather(
            b,
            p(-0.068 - 0.17 * t, -0.04, 0.041),
            p(0.01 - t * 0.84, 1.099 - t * 0.54, 0.042),
            0.11,
            0x79acbf,
        );
    }
    // Fold the neck into a long S. The head points around the corner.
    let neck = [
        (-0.78, -0.12, 0.005),
        (-0.34, -0.11, 0.128),
        (-0.065, -0.148, 0.182),
        (0.154, -0.158, 0.155),
        (0.356, -0.056, 0.099),
        (0.41, 0.052, 0.064),
        (0.476, 0.107, 0.066),
        (0.625, 0.135, 0.111),
        (0.714, 0.128, 0.036),
    ];
    for pair in neck.windows(2) {
        let [(x, y, r), (u, h, s)] = [pair[0], pair[1]];
        b.face(
            &[
                p(x, y - r, 0.053),
                p(u, h - s, 0.053),
                p(u, h + s, 0.053),
                p(x, y + r, 0.053),
            ],
            &[0xa6cccf, CREAM, MILK, MILK],
            n,
        );
    }
    b.face(
        &[
            p(0.68, 0.157, 0.057),
            p(1.145, 0.052, 0.057),
            p(0.68, 0.091, 0.057),
        ],
        &[MILK, GOLD, BRASS],
        n,
    );
    b.face(
        &[
            p(0.595, 0.198, 0.058),
            p(0.61, 0.235, 0.058),
            p(0.282, 0.243, 0.058),
        ],
        &[ROSE, ROSE, COPPER],
        n,
    );
    b.band(
        p(0.613, 0.146, 0.062),
        right,
        Y,
        0.001,
        0.031,
        0.,
        TAU,
        INDIGO,
    );
    for i in 0..8 {
        let t = i as f32 / 7.;
        let y = if dawn {
            1.01 - t * 0.88
        } else {
            0.55 - t * 0.97
        };
        let x = if dawn {
            -0.23 - 0.91 * t.sqrt()
        } else {
            -0.71 - 0.39 * t.sqrt()
        };
        let z = 0.058 + t * 0.024;
        feather(
            b,
            p(0.09 - 0.49 * t, -0.137, z),
            p(x, y, z),
            0.119,
            if i % 3 == 0 { CREAM } else { MILK },
        );
    }
}

fn pipe(b: &mut Paint, a: Vec3, e: Vec3, radius: f32) {
    b.spar(a, e, radius, radius, COPPER, 8);
    let u = (e - a).normalize() * 0.085;
    for s in [0.08, 0.92] {
        let q = a.lerp(e, s);
        // Forged hexagonal collars, with a narrow line of brass around the nut.
        b.spar(q - u, q + u, radius * 1.26, radius * 1.26, JADE, 6);
        b.spar(
            q - u * 0.2,
            q + u * 0.2,
            radius * 1.3,
            radius * 1.3,
            GOLD,
            6,
        );
    }
}

fn station(seed: u64, b: &mut Paint, d: &mut Dice, wall: Vec3, n: Vec3, along: Vec3, length: f32) {
    let center = wall + n * 0.159;
    let run = along + Y * (height(seed, wall.z + along.z) - height(seed, wall.z));
    let conduit = wall + n * 0.119;
    for (axis, end, r) in [(run, length, 0.072), (Y, 3.06, 0.087)] {
        let a = conduit - axis * 1.54;
        let e = conduit + axis * end;
        pipe(b, a, conduit - axis * 0.74, r);
        pipe(b, conduit + axis * 0.74, e, r);
        for elbow in [a, e] {
            b.spar(
                elbow - n * 0.14,
                elbow + n * 0.064,
                r * 1.34,
                r * 1.18,
                COPPER,
                8,
            );
        }
    }
    b.spar(wall, center, 0.95, 0.81, INDIGO, 24);
    b.spar(center, center + n * 0.017, 0.78, 0.712, JADE, 24);
    let rim = center + n * 0.046;
    for (r, s, c) in [
        (0.59, 0.71, BRASS),
        (0.65, 0.69, GOLD),
        (0.18, 0.56, INDIGO),
    ] {
        b.band(rim + n * (r - 0.5) * 0.05, along, Y, r, s, 0., TAU, c);
    }
    for i in 0..8 {
        let t = TAU * i as f32 / 8.;
        let u = along * t.cos() + Y * t.sin();
        let w = along * t.sin() - Y * t.cos();
        let q = rim + n * 0.01;
        b.face(
            &[
                q + u * 0.136,
                q + u * 0.33 + w * 0.184,
                q + u * 0.625,
                q + u * 0.415 + w * 0.024,
            ],
            &[JADE, VERDIGRIS, CREAM, JADE],
            n,
        );
        b.spar(center + u * 0.769, q + u * 0.769, 0.052, 0.042, BRASS, 6);
    }
    b.spar(rim - n * 0.065, rim + n * 0.037, 0.256, 0.204, COPPER, 12);
    b.spar(rim + n * 0.037, rim + n * 0.05, 0.147, 0.126, GOLD, 8);
    let lintel = center + Y * 1.62;
    b.slab(lintel, along * 3.7, Y * 0.164, n * 0.5, BLUE);
    b.slab(lintel + Y * 0.104, along * 3.92, Y * 0.094, n * 0.61, BRASS);
    for i in -5..=5 {
        let s = i as f32 * 0.32;
        let len = d.between(0.35, 0.58) + s.abs().powi(2) * 0.74;
        runner(
            b,
            d,
            lintel + along * s + n * 0.32 + Y * 0.132,
            n,
            len,
            0.345,
        );
    }
}

// A creeping vine with paired, folded leaves and clustered saffron berries.
fn runner(b: &mut Paint, d: &mut Dice, root: Vec3, n: Vec3, len: f32, overhang: f32) {
    let u = n.cross(Y);
    let phase = d.r() * TAU;
    let mut a = root;
    for i in 0..(len * 7.).ceil() as usize {
        let w = u * (i as f32 * 0.9 + phase).sin();
        // Trailing shoots bend back against the masonry below the shelf.
        let curl = if (1..=4).contains(&i) {
            n * (overhang * 0.25)
        } else {
            Vec3::ZERO
        };
        let e = a - Y * 0.142 + w * 0.056 - curl;
        b.face(
            &[a - u * 0.014, a + u * 0.014, e + u * 0.01, e - u * 0.01],
            &[0x635b34],
            n,
        );
        for s in [-1., 1.] {
            let h = d.between(0.12, 0.24);
            let tip = a + (u * s * 0.77 - Y * 0.78 + n * 0.42) * h;
            let vein = a.lerp(tip, 0.45) + n * h * 0.32;
            let c = d.pick(&[0x84ac54, 0x568661, 0xb4b83c, 0x447255]);
            for side in [-1., 1.] {
                let shoulder = vein + (u + Y * s) * side * h * 0.334 - n * h * 0.164;
                b.face(
                    &[a, shoulder, tip, vein],
                    &[0x254842, c, tint(c, 1.3), c],
                    n,
                );
            }
        }
        if i % 5 == 2 {
            let q = a + n * 0.095;
            b.face(
                &[q + Y * 0.06, q + u * 0.05, q - Y * 0.108, q - u * 0.045],
                &[BRASS, ROSE, GOLD, MILK],
                n,
            );
        }
        a = e;
    }
}

#[test]
fn both_hands_of_the_cistern_fit_the_mesh_budget() {
    use bevy::prelude::Mesh;
    for &seed in wire::worlds::installed().iter().step_by(9) {
        for bend in [-6.9, -4., 4., 6.9] {
            let layout = Layout {
                seed,
                bend,
                ..Layout::default()
            };
            let mesh = build(&layout).mesh();
            let points = mesh
                .attribute(Mesh::ATTRIBUTE_POSITION)
                .unwrap()
                .as_float3()
                .unwrap();
            assert!(points.iter().flatten().all(|x| x.is_finite()));
            let count = mesh.indices().unwrap().len() / 3;
            assert!(
                count < 18_000,
                "seed {seed} bend {bend} uses {count} triangles. Check cargo xtask still {seed} bend day"
            );
        }
    }
}
