use super::*;
use std::f32::consts::{PI, TAU};

pub fn buildings(m: &Layout) -> Paint {
    let mut b = Paint::default();
    let mut d = Dice(stream(m.seed, 37));
    // A rope across the millrace walk hangs from the two ends of
    // the crossing, independent of which houses grow on either side.
    let line = |x: f32| v(x, 4.087 + x * x * 0.043, VILLAGE_Z + 3.92);
    let radius = 2.64;
    for end in [-radius, radius] {
        let top = line(end);
        let foot = v(end, ground(end, top.z) - 0.12, top.z);
        b.surface(8);
        b.spar(foot, top + 0.26 * Y, 0.11, 0.08, WOOD, 8);
        b.surface(0);
        for h in [-0.14, 0.08] {
            b.spar(top + Y * h, top + Y * (h + 0.05), 0.093, 0.093, COPPER, 8);
        }
        b.profile(
            foot,
            &[(0., 0.18, DARK), (0.38, 0.19, BLUE), (0.47, 0.14, COPPER)],
            8,
        );
    }
    for j in 0..32 {
        let x = radius * (j as f32 / 16. - 1.);
        b.beam(line(x), line(x + radius / 16.), 0.021, DARK);
    }
    for center in [-1.64, 1.94] {
        let q = line(center);
        b.spar(q - X * 0.54, q + X * 0.54, 0.028, 0.028, WOOD, 8);
        for sign in [-1., 1.] {
            let end = q + X * sign * 0.54;
            b.oval(end, Vec3::splat(0.056), GOLD, 7);
            b.beam(end, line(center + sign * 0.54), 0.021, COPPER);
        }
    }
    for j in -4..=4 {
        let x = 0.221 * j as f32 + 0.15;
        let q = line(x);
        let point = q - Y * (0.09 + 0.11 * (j as f32 * 1.57).cos().abs());
        b.spar(q, point, 0.009, 0.012, WOOD, 5);
        b.oval(
            point,
            v(0.037, 0.07, 0.037),
            if j % 2 == 0 { GOLD } else { JADE },
            7,
        );
    }

    arch(&mut b, 39.52, height(GATE), 1.81, 3.25);
    for x in [-1., 1.] {
        let post = v(x * 2.07, height(GATE), 39.15);
        b.spar(post, post + Y * 4.44, 0.18, 0.17, WOOD, 8);
        for y in [0.2, 1., 3.9, 4.37] {
            b.spar(post + Y * y, post + Y * (y + 0.1), 0.203, 0.203, COPPER, 8);
        }
    }
    let q = v(m.plate.x, height(m.plate.z) + 0.02, m.plate.z);
    let r = m.half_plate;
    for i in 0..9 {
        let z = r * ((i as f32 + 0.5) / 4.5 - 1.);
        b.block(
            q + Z * z,
            v(r * 2., 0.042, r / 4.5 - 0.013),
            d.pick(&[0xb67035, 0x995329, 0xbb8043]),
        );
    }
    for s in [-1., 1.] {
        b.block(
            q + X * s * (r - 0.11) + Y * 0.03,
            v(0.14, 0.04, r * 2.1),
            BLUE,
        );
        for a in [-1., 1.] {
            b.oval(
                q + X * s * (r - 0.11) + Z * a * (r - 0.16) + Y * 0.06,
                v(0.055, 0.03, 0.055),
                GOLD,
                7,
            )
        }
    }
    b.band(q + Y * 0.036, X, -Z, 0.59, 0.66, 0., TAU, GOLD);
    let end = q + X * m.side * (r + 0.16) + Z * 0.8;
    let top = end + Y * 4.75;
    b.beam(end, top, 0.21, WOOD);
    b.beam(top, top - X * m.side * 0.95, 0.18, WOOD);
    b.beam(top - Y * 0.88, top - X * m.side * 0.8, 0.12, DARK);
    let q = v(m.latch.x, height(m.latch.z) + 1.12, m.latch.z);
    b.beam(q - Y * 1.1, q + Y * 0.36, 0.25, WOOD);
    b.block(q, v(0.43, 0.31, 0.37), BLUE);
    for n in 0..2 {
        let post = if n == 0 { m.pen } else { m.den };
        let q = v(post.x, height(post.z), post.z);
        let s = if n == 0 { m.side } else { -m.side };
        for x in [-1., 1.] {
            for z in [-1., 1.] {
                let a = q + v(x * 0.96, 0., z * 0.92);
                b.beam(a, a + Y * 1.68, 0.12, WOOD);
            }
        }
        for i in 0..4 {
            b.block(q + v(s, 0.2 + i as f32 * 0.35, 0.), v(0.09, 0.28, 2.), WOOD)
        }
        b.slab(
            q + Y * 1.72,
            X * 2.62 - Y * s * 0.48,
            Y * 0.21,
            Z * 2.7,
            if n == 0 { COPPER } else { BLUE },
        );
    }
    b
}
fn arch(b: &mut Paint, z: f32, h: f32, r: f32, base: f32) {
    // Wedge stones span the entry. A gilded broken sun is carved through the blue archivolt.
    let q = v(0., h + base, z);
    for i in 0..17 {
        let a = PI * i as f32 / 17. + 0.006;
        let end = a + PI / 17. - 0.012;
        let dir = |t: f32| X * t.cos() + Y * t.sin();
        let (u, w) = (dir(a), dir(end));
        let c = if i == 8 {
            GOLD
        } else if i % 2 == 0 {
            0xca8851
        } else {
            0xd8a265
        };
        let s = r + if i == 8 { 0.77 } else { 0.49 };
        let front = q - Z * 0.22;
        let pts = [front + u * r, front + w * r, front + w * s, front + u * s];
        b.face(&pts, &[c], -Z);
        for j in 0..4 {
            let a = pts[j];
            let t = pts[(j + 1) % 4];
            b.face(
                &[a, t, t + Z * 0.52, a + Z * 0.52],
                &[tint(c, 0.79)],
                a + t - q * 2.,
            );
        }
    }
    b.band(q - Z * 0.239, X, Y, r - 0.03, r + 0.15, 0., PI, BLUE);
    b.band(q - Z * 0.25, X, Y, r + 0.082, r + 0.118, 0., PI, GOLD);
    for i in 0..15 {
        let a = (i as f32 + 0.5) * PI / 15.;
        let u = X * a.cos() + Y * a.sin();
        let t = q + u * (r + 0.28) - Z * 0.24;
        b.slab(t, (u.cross(Z)) * 0.106, u * 0.105, Z * 0.04, JADE);
    }
    for s in [-1., 1.] {
        let foot = v(s * (r + 0.25), h, z - 0.04);
        b.block(foot + Y * base * 0.5, v(0.5, base, 0.32), 0xd6a366);
        b.block(foot + Y * base, v(0.71, 0.21, 0.61), BLUE);
        for y in [base - 0.17, base + 0.12] {
            b.block(foot + Y * y, v(0.68, 0.076, 0.59), GOLD)
        }
    }
}
pub fn moving(m: &Layout) -> Vec<(Paint, Thing)> {
    let mut shapes = vec![];
    let mut b = Paint::default();
    b.profile(
        Vec3::ZERO,
        &[
            (0., 0.33, WOOD),
            (0.09, 0.36, BLUE),
            (0.16, 0.37, WOOD),
            (0.49, 0.41, 0xa76733),
            (0.84, 0.37, BLUE),
            (0.92, 0.36, WOOD),
            (1., 0.33, WOOD),
        ],
        16,
    );
    for i in 0..16 {
        let t = i as f32 * TAU / 16.;
        let n = X * t.cos() + Z * t.sin();
        b.beam(n * 0.36 + Y * 0.15, n * 0.409 + Y * 0.51, 0.013, DARK);
        b.beam(n * 0.409 + Y * 0.51, n * 0.37 + Y * 0.85, 0.013, DARK)
    }
    b.band(Y * 1.01, X, -Z, 0.24, 0.31, 0., TAU, GOLD);
    shapes.push((b, Thing::Weight));
    let mut b = Paint::default();
    for i in 0..10 {
        b.block(
            v((i as f32 - 4.5) * 0.356, 1.76, 0.),
            v(0.345, 3.54, 0.28),
            if i % 2 == 0 { 0x874931 } else { 0x9f572b },
        )
    }
    for h in [0.22, 3.31] {
        b.block(Y * h, v(3.61, 0.22, 0.42), BLUE);
        for i in -3..=3 {
            b.oval(v(0.5 * i as f32, h, -0.23), Vec3::splat(0.052), GOLD, 6)
        }
    }
    for s in [-1., 1.] {
        b.beam(v(0., 0.29, -0.19), v(s * 1.64, 3.25, -0.19), 0.16, WOOD);
    }
    let q = v(0., 1.86, -0.35);
    b.spar(q, q - Z * 0.11, 0.62, 0.57, BLUE, 20);
    b.band(q - Z * 0.12, X, Y, 0.31, 0.41, 0., TAU, GOLD);
    for i in 0..12 {
        let a = i as f32 * PI / 6.;
        let u = X * a.cos() + Y * a.sin();
        b.beam(
            q + u * 0.44 - Z * 0.14,
            q + u * 0.55 - Z * 0.14,
            0.049,
            GOLD,
        )
    }
    shapes.push((b, Thing::Gate));
    let mut b = Paint::default();
    b.beam(-Y * 0.48, Y * 0.48, 0.105, COPPER);
    b.oval(Y * 0.5, Vec3::splat(0.135), GOLD, 10);
    shapes.push((b, Thing::Latch));
    let mut b = Paint::default();
    for s in [-1., 1.] {
        b.band(Z * s * 0.29, X, Y, 1.58, 1.75, 0., TAU, WOOD);
        b.band(Z * s * 0.31, X, Y, 1.71, 1.78, 0., TAU, COPPER)
    }
    for i in 0..18 {
        let a = i as f32 * TAU / 18.;
        let u = v(a.cos(), a.sin(), 0.);
        b.slab(u * 1.73, Z * 0.78, u * 0.38, u.cross(Z) * 0.08, WOOD);
        if i % 2 == 0 {
            b.beam(Vec3::ZERO, u * 1.68, 0.16, WOOD)
        }
    }
    b.spar(-Z * 0.47, Z * 0.55, 0.29, 0.26, JADE, 12);
    mill::rim(&mut b);
    shapes.push((b, Thing::Wheel));
    let mut b = Paint::default();
    b.spar(-Y * 1.83, Y * 0.34, 0.052, 0.035, COPPER, 8);
    b.spar(-X * 0.7, X * 0.7, 0.044, 0.034, GOLD, 7);
    b.face(
        &[X * 0.82, X * 0.37 + Y * 0.24, X * 0.43, X * 0.37 - Y * 0.24],
        &[GOLD],
        Z,
    );
    b.face(
        &[
            -X * 0.35,
            -X * 0.8 + Y * 0.35,
            -X * 0.67,
            -X * 0.8 - Y * 0.27,
        ],
        &[JADE],
        Z,
    );
    shapes.push((b, Thing::Vane));
    {
        let k = Thing::Showcase;
        let mut b = Paint::default();
        b.spar(Vec3::ZERO, Y * 0.5, 0.12, 0.045, JADE, 8);
        let q = Y * 0.54;
        b.band(q, X, Y, 0.18, 0.28, 0., TAU, GOLD);
        b.oval(q, Vec3::splat(0.118), COPPER, 9);
        for i in 0..8 {
            let a = i as f32 * PI / 4.;
            let u = X * a.cos() + Y * a.sin();
            b.spar(q + u * 0.23, q + u * 0.43, 0.074, 0.005, GOLD, 5);
        }
        shapes.push((b, k))
    }
    let _ = m;
    shapes
}
