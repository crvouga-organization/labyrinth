//! The rain sunflower. Original, metre-scale geometry drawn here with Paint.
//! The glazed petals echo the broken sun on the village arch. No imported assets.
use super::*;
use std::f32::consts::{PI, TAU};

const PATINA: u32 = 0x53b6a0;
const BRASS: u32 = 0xe68a42;
const ENAMEL: u32 = 0x163950;
const FOAM: u32 = 0xe1fff1;

pub(super) fn build(m: &Layout) -> Paint {
    let mut b = Paint::default();
    let mut d = Dice(stream(m.seed, 829));
    let side = m.bend.signum();
    // Wall at 16.6. Fit the bowls between the existing landing posts.
    let floor = height(m.seed, 16.3);
    let sill = v(0., floor, 16.56);
    let pool = sill + Y * 0.57;
    let cup = sill + Y * 1.53;
    let sun = v(0., floor + 2.51, 16.37);
    let crown = v(0., floor + 4.26, 16.32);
    copper(&mut b, sun + Y * 0.78, crown, 0.105);
    copper(&mut b, crown - X * 1.74, crown + X * 1.74, 0.092);
    // A trough sits on the feed pipe. Its rolled rim peeks through the ivy.
    b.slab(
        crown + v(0., 0.12, 0.027),
        X * 3.43,
        Y * 0.15,
        Z * 0.37,
        JADE,
    );
    b.spar(
        crown + v(-1.74, 0.2, -0.167),
        crown + v(1.74, 0.2, -0.167),
        0.035,
        0.035,
        BRASS,
        8,
    );
    for x in [-1.62, 0., 1.62] {
        let foot = crown + X * x;
        b.spar(foot + Z * 0.3, foot - Z * 0.13, 0.17, 0.12, JADE, 10);
        b.spar(foot - Z * 0.13, foot - Z * 0.165, 0.105, 0.078, GOLD, 8);
    }
    // The overflow follows the open wall to the corner and turns into the stone.
    let drain = pool - Y * 0.17 - Z * 0.25;
    let elbow = drain + X * (m.bend - side * 2.23) - Y * 0.13;
    copper(&mut b, drain + X * side * 0.96, elbow, 0.074);
    copper(&mut b, elbow, elbow + Z * 0.32, 0.084);
    b.oval(elbow, Vec3::splat(0.102), BRASS, 8);

    sunflower(&mut b, sun);
    basin(&mut b, pool, 1.34, 0.92, 0.68);
    basin(&mut b, cup, 0.72, 0.72, 0.42);
    cascade(&mut b, sun - Z * 0.35, cup - Z * 0.55, 0.13);
    for s in [-1., 1.] {
        let lip = cup + v(s * 0.51, -0.01, -0.47);
        let end = lip + v(s * 0.11, 0.025, -0.07);
        b.spar(lip, end, 0.094, 0.077, BRASS, 9);
        cascade(&mut b, end, pool + v(s * 0.78, 0., -0.585), 0.071);
    }

    // Leave the lower shoulder towards the turn open. The opposite side spills
    // down in two tiers, like the window boxes below the village eaves.
    for (x, drop, trail) in [(-1.37, 1.21, 1.25), (1.37, 0.86, 1.54), (-1.37, 2.85, 0.98)] {
        let hook = crown + X * (side * x);
        let rim = hook - Y * drop - Z * 0.13;
        for s in [-1., 1.] {
            let anchor = if drop > 2. {
                hook + v(0.3 * s, -1.34, -0.13)
            } else {
                hook + X * s * 0.09
            };
            b.beam(anchor, rim + X * s * 0.29, 0.026, BRASS);
        }
        planter(&mut b, &mut d, rim, trail);
    }
    for (x, len) in [
        (-1.32, 0.72),
        (-0.76, 1.08),
        (-0.21, 0.42),
        (0.43, 0.56),
        (1.02, 0.83),
        (1.5, 0.51),
    ] {
        let root = crown + v(x * side, 0.2, -0.12);
        tuft(&mut b, &mut d, root, 0.59);
        ivy(&mut b, &mut d, root, len);
    }
    for x in [-1.23, -0.71, 0.62, 1.22] {
        tuft(&mut b, &mut d, pool + v(x, -0.02, -0.18), 0.44);
    }
    b
}

fn copper(b: &mut Paint, a: Vec3, e: Vec3, r: f32) {
    let axis = (e - a).normalize() * r;
    b.spar(a, e, r, r, COPPER, 12);
    for t in [0.1, 0.9] {
        let q = a.lerp(e, t);
        b.spar(q - axis, q + axis, r * 1.18, r * 1.18, JADE, 10);
        for p in [q - axis, q + axis] {
            b.spar(
                p - axis * 0.15,
                p + axis * 0.15,
                r * 1.29,
                r * 1.29,
                GOLD,
                10,
            );
        }
    }
}

// Each petal is folded along a raised ridge. Two ranks of hammered metal
// stand clear of the blue ceramic ground, with a break below the outlet.
fn sunflower(b: &mut Paint, q: Vec3) {
    b.spar(q + Z * 0.25, q, 0.99, 0.94, ENAMEL, 36);
    b.band(q - Z * 0.01, X, -Y, 0.89, 0.94, 0., TAU, BRASS);
    for i in 0..24 {
        let t = i as f32 * TAU / 24.;
        let u = X * t.cos() + Y * t.sin();
        let w = u.cross(Z);
        let even = i % 2 == 0;
        let glaze = if even { PATINA } else { JADE };
        b.band(
            q - Z * 0.012,
            X,
            -Y,
            0.73,
            0.88,
            -t - 0.115,
            -t + 0.115,
            glaze,
        );
        if u.y < -0.94 {
            continue;
        }
        let base = q + u * 0.21 - Z * 0.09;
        let tip = q + u * if even { 0.95 } else { 0.68 } - Z * 0.032;
        let ridge = base.lerp(tip, 0.51) - Z * if even { 0.123 } else { 0.063 };
        let c = if even { GOLD } else { 0xdd7941 };
        for s in [-1., 1.] {
            let edge = base.lerp(tip, 0.52) + w * s * if even { 0.127 } else { 0.079 };
            b.face(&[base, edge, ridge], &[COPPER, c, CREAM], -Z);
            b.face(
                &[ridge, edge, tip],
                &[CREAM, c, if even { GOLD } else { BRASS }],
                -Z,
            );
        }
        if !even {
            b.oval(q + u * 0.81 - Z * 0.036, Vec3::splat(0.036), CREAM, 5);
        }
    }
    let mut a = q;
    for (depth, r, s, c) in [
        (0.135, 0.33, 0.32, COPPER),
        (0.045, 0.32, 0.26, GOLD),
        (0.066, 0.26, 0.16, JADE),
        (0.076, 0.16, 0.19, BRASS),
        (0.022, 0.19, 0.17, CREAM),
    ] {
        let e = a - Z * depth;
        b.spar(a, e, r, s, c, 16);
        a = e;
    }
    b.spar(a, a - Z * 0.012, 0.144, 0.144, ENAMEL, 16);
}

// Wheel-thrown half bowls. The ribs carry alternating slips of blue and
// green glaze up to a rolled copper lip. Heights are relative to the water.
fn basin(b: &mut Paint, q: Vec3, width: f32, depth: f32, h: f32) {
    let rim = |i: f32| {
        let a = i * PI / 24.;
        v(width * a.cos(), 0., -depth * a.sin())
    };
    for i in 0..24 {
        let j = i as f32;
        let (u, w) = (rim(j), rim(j + 1.));
        let glaze = [JADE, 0x26777b, 0x388e86, 0x2a6868][i % 4];
        let rows = [
            (-1., 0.41, BLUE),
            (-0.88, 0.47, BRASS),
            (-0.78, 0.48, ENAMEL),
            (-0.62, 0.73, glaze),
            (-0.29, 0.93, glaze),
            (-0.24, 0.94, GOLD),
            (-0.15, 0.94, COPPER),
            (-0.08, 1., BRASS),
            (0.04, 1., GOLD),
            (0.085, 0.965, CREAM),
            (0.06, 0.91, JADE),
            (0., 0.91, BLUE),
        ];
        for pair in rows.windows(2) {
            let (y, r, c) = pair[0];
            let (z, s, _) = pair[1];
            let a = q + Y * (h * y);
            let e = q + Y * (h * z);
            let out = (u + w) * (z - y) + Y * (r - s);
            b.face(
                &[a + u * r, a + w * r, e + w * s, e + u * s],
                &[tint(c, 0.79), c, c, tint(c, 1.08)],
                out,
            );
        }
        let foot = q - Y * h;
        b.face(&[foot, foot + u * 0.41, foot + w * 0.41], &[BLUE], -Y);
        b.face(
            &[q, q + u * 0.91, q + w * 0.91],
            &[BLUE, 0x52b6b7, PATINA],
            Y,
        );
        let tile = |t: f32, y: f32, r: f32| q + rim(j + t) * r + Y * (h * y);
        b.face(
            &[
                tile(0.5, -0.6, 0.76),
                tile(0.12, -0.42, 0.87),
                tile(0.5, -0.31, 0.94),
                tile(0.88, -0.42, 0.87),
            ],
            &[GOLD, CREAM, CREAM, if i % 2 == 0 { CREAM } else { PATINA }],
            u + w,
        );
    }
}

// Uneven filaments run over the lip and narrow as they fall. Break the
// reflection into short strokes so it reads as water even at the gate.
fn cascade(b: &mut Paint, a: Vec3, e: Vec3, r: f32) {
    let at = |t: f32, s: f32| {
        let fall = t * t;
        let width = r * (1. - 0.39 * t + 0.11 * (t * 15. + s).sin());
        v(
            a.x + (e.x - a.x) * t + width * (s + 0.07 * (t * 18.).sin()),
            a.y + (e.y - a.y) * fall,
            a.z + (e.z - a.z) * t - width * (1. - s * s) * 0.49,
        )
    };
    for i in 0..12 {
        let t = i as f32 / 12.;
        let u = (i + 1) as f32 / 12.;
        let colors = [0x4fb4be, 0x87e1da, 0xb9f5e8, 0x53c4ca, 0x3085a0];
        for (j, c) in colors.into_iter().enumerate() {
            let s = j as f32 * 0.4 - 1.;
            let gleam = if (i + j * 3) % 7 == 0 { FOAM } else { c };
            b.face(
                &[at(t, s), at(u, s), at(u, s + 0.4), at(t, s + 0.4)],
                &[c, gleam, gleam, c],
                -Z,
            );
        }
    }
    for (t, s, len) in [
        (0.18, -0.38, 0.23),
        (0.49, 0.24, 0.11),
        (0.77, -0.46, 0.13),
        (0.91, 0.42, 0.056),
    ] {
        let pt = |t, s| at(t, s) - Z * 0.009;
        b.face(
            &[
                pt(t, s),
                pt(t + len * 0.42, s + 0.18),
                pt(t + len, s),
                pt(t + len * 0.42, s - 0.16),
            ],
            &[FOAM],
            -Z,
        );
    }
    for i in 0..9 {
        let t = i as f32 * 2.4;
        let delta = v(t.cos(), 0., t.sin()) * r;
        let q = e + delta * 0.73 + Y * 0.02;
        b.oval(
            q,
            v(0.57, 0.51, 0.46) * r,
            if i % 2 == 0 { FOAM } else { 0x7ddee0 },
            5,
        );
        let tip = q + delta * 0.89 + Y * r * (1.1 + t.sin() * 0.72);
        b.face(
            &[q - X * r * 0.29, q + X * r * 0.31, tip],
            &[PATINA, FOAM, FOAM],
            -Z,
        );
        b.oval(tip + Y * 0.047, v(0.13, 0.24, 0.13) * r, FOAM, 4);
    }
    for i in 0..3 {
        let start = i as f32 * 2.;
        b.band(
            e + Y * 0.009,
            X,
            -Z * 0.55,
            r * 1.37,
            r * 1.57,
            start,
            start + 1.27,
            0xaff1e4,
        );
    }
}

fn planter(b: &mut Paint, d: &mut Dice, q: Vec3, trail: f32) {
    b.profile(
        q,
        &[
            (-0.42, 0.096, GOLD),
            (-0.34, 0.12, BLUE),
            (-0.27, 0.23, COPPER),
            (-0.14, 0.31, 0xe57e48),
            (-0.095, 0.31, CREAM),
            (-0.052, 0.27, JADE),
            (-0.012, 0.32, GOLD),
            (0.024, 0.32, DARK),
        ],
        12,
    );
    for i in 0..7 {
        let t = PI * i as f32 / 6.;
        let u = X * t.cos() - Z * t.sin();
        let w = u.cross(Y) * 0.05;
        let p = q + u * 0.303 - Y * 0.18;
        b.face(
            &[
                p + w,
                p + Y * 0.043 + u * 0.014,
                p - w,
                p - Y * 0.08 - u * 0.065,
            ],
            &[CREAM, GOLD, CREAM, CREAM],
            u,
        );
    }
    tuft(b, d, q, 0.48);
    for (x, scale) in [(-0.18, 0.63), (0.02, 1.), (0.17, 0.41)] {
        ivy(b, d, q + v(x, 0.022, -0.24), trail * scale);
    }
}

// Broad folded leaves in the pots, smaller alternating leaves on the runners.
fn leaf(b: &mut Paint, a: Vec3, tip: Vec3, radius: f32, c: u32) {
    let w = (tip - a).cross(Z).normalize_or_zero() * radius;
    let shoulder = a.lerp(tip, 0.4);
    let mid = shoulder - Z * radius * 0.69;
    for (sign, k) in [(-1., 0.74), (1., 1.)] {
        let edge = shoulder + w * sign;
        let shade = tint(c, k);
        b.face(&[a, edge, mid], &[0x285445, shade, c], -Z);
        b.face(&[mid, edge, tip], &[c, shade, tint(c, 1.26)], -Z);
    }
}

fn tuft(b: &mut Paint, d: &mut Dice, q: Vec3, size: f32) {
    for i in 0..23 {
        let t = i as f32 * 2.4;
        let spread = t.sin() * d.between(0.49, 1.);
        let mut tip = q + v(
            spread,
            d.between(0.51, 1.14) - spread.abs() * 0.81,
            -d.r() * 0.64,
        ) * size;
        tip.x = tip.x.clamp(-1.84, 1.84);
        let c = d.pick(&[0x397961, 0x569446, 0x82ae45, 0xacc958, 0x427c48]);
        leaf(b, q, tip, size * d.between(0.11, 0.24), c);
    }
}

fn ivy(b: &mut Paint, d: &mut Dice, root: Vec3, len: f32) {
    let n = (len * 8.).ceil() as usize;
    let phase = d.r() * TAU;
    let mut p = root;
    let flower = d.pick(&[0xf96646, 0xff9e37, 0xffc249, 0xf45b45]);
    for i in 0..n {
        let t = (i + 1) as f32 / n as f32;
        let next = root + v(0.093 * (t * 6. + phase).sin(), -t * len, -0.105 - t * 0.09);
        let w = X * 0.012;
        b.face(&[p - w, p + w, next + w, next - w], &[0x718338], -Z);
        let scale = (1.18 - 0.54 * t) * d.between(0.81, 1.21);
        for s in [-1., 1.] {
            let mut tip = p + v(s * d.between(0.12, 0.26), -d.between(0.13, 0.31), -0.123) * scale;
            tip.x = tip.x.clamp(-1.84, 1.84);
            let c = d.pick(&[0x4f8a57, 0x71a345, 0x92b746, 0xb6c859]);
            leaf(b, p, tip, 0.096 * scale, c);
        }
        if i % 4 == 1 {
            let center = p + v(0.06 * phase.cos(), -0.11, -0.164);
            for j in 0..5 {
                let theta = phase + j as f32 * TAU / 5.;
                let u = v(theta.cos(), theta.sin(), 0.23) * scale;
                let w = u.cross(Z) * 0.042;
                let edge = center + u * 0.068;
                b.face(
                    &[center, edge + w, center + u * 0.109, edge - w],
                    &[COPPER, flower, CREAM, flower],
                    -Z,
                );
            }
            b.oval(center - Z * 0.015, Vec3::splat(0.033 * scale), GOLD, 5);
        }
        p = next;
    }
}
