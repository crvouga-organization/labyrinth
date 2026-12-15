mod gables;
use super::*;
use std::f32::consts::{PI, TAU};
pub fn buildings(m: &Layout) -> Paint {
    let mut b = Paint::default();
    let mut d = Dice(stream(m.seed, 37));
    for (i, a) in wire::terrain::homes().iter().enumerate() {
        cottage(&mut b, &mut d, a, matches!(i, 0 | 3 | 5 | 6 | 8))
    }
    // Sockets in the eave posts carry the two linen panels.
    let line = |x: f32| v(x, 4.087 + x * x * 0.043, VILLAGE_Z + 3.92);
    for j in -21..23 {
        let x = j as f32 * 0.15;
        b.beam(line(x), line(x + 0.15), 0.021, DARK);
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

    arch(&mut b, 39.52, 2.8, 1.81, 3.25);
    for (x, z, s) in [
        (-2.34, 0.8, 1.),
        (-2.46, 2.4, 0.72),
        (2.6, 2.9, 1.14),
        (2.19, 3.5, 0.57),
        (2.7, 4., 0.93),
        (-2.23, -0.32, 1.12),
        (2.86, 1.4, 0.64),
    ] {
        let z = z + VILLAGE_Z;
        pot(&mut b, v(x, ground(x, z), z), s);
        for _ in 0..7 {
            let pt = v(
                x + d.between(-0.18, 0.18),
                ground(x, z) + 0.42 * s,
                z + d.between(-0.18, 0.18),
            );
            landscape::flower(&mut b, &mut d, pt)
        }
    }
    for x in [-1., 1.] {
        let a = v(x * 2.08, 0., VILLAGE_Z + 4.2);
        b.profile(
            a,
            &[
                (0., 0.42, BLUE),
                (0.46, 0.31, JADE),
                (0.52, 0.34, GOLD),
                (0.59, 0.24, DARK),
                (2.24, 0.16, COPPER),
                (2.35, 0.25, BLUE),
                (2.51, 0.24, CREAM),
                (2.93, 0.24, JADE),
                (3.14, 0.025, GOLD),
            ],
            8,
        );
        let post = v(x * 2.07, 2.8, 39.15);
        b.spar(post, post + Y * 4.44, 0.18, 0.17, WOOD, 8);
        for y in [0.2, 1., 3.9, 4.37] {
            b.spar(post + Y * y, post + Y * (y + 0.1), 0.203, 0.203, COPPER, 8);
        }
    }
    for (q, _s) in [(m.prize, 1.), (village(2.8, -1.8), 1.)] {
        b.profile(
            v(q.x, ground(q.x, q.z), q.z),
            &[
                (0., 0.51, BLUE),
                (0.12, 0.48, COPPER),
                (0.19, 0.36, JADE),
                (0.76, 0.31, BLUE),
                (0.86, 0.48, GOLD),
                (0.91, 0.48, JADE),
                (1.04, 0.44, GOLD),
            ],
            12,
        );
    }
    let q = v(m.plate.x, 2.82, m.plate.z);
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
    let a = top - X * m.side * 0.73;
    let mid = v(m.side * 2.14, 7.34, 39.16);
    for (start, finish) in [(a - Y * 4.63, a), (a, mid), (mid, v(0., 8.45, 39.64))] {
        b.spar(start, finish, 0.042, 0.042, 0xc38543, 7);
        b.spar(finish - Z * 0.12, finish + Z * 0.12, 0.235, 0.235, BLUE, 12);
        b.spar(finish - Z * 0.15, finish - Z * 0.13, 0.158, 0.158, GOLD, 12);
    }
    let q = v(m.latch.x, 3.92, m.latch.z);
    b.beam(q - Y * 1.1, q + Y * 0.36, 0.25, WOOD);
    b.block(q, v(0.43, 0.31, 0.37), BLUE);
    for n in 0..2 {
        let post = if n == 0 { m.pen } else { m.den };
        let q = v(post.x, 2.8, post.z);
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
fn pot(b: &mut Paint, q: Vec3, s: f32) {
    let mut rows = [
        (0., 0.18, DARK),
        (0.09, 0.23, COPPER),
        (0.35, 0.34, 0xde7442),
        (0.45, 0.33, CREAM),
        (0.51, 0.28, JADE),
        (0.56, 0.23, GOLD),
        (0.61, 0.24, DARK),
    ];
    for row in &mut rows {
        row.0 *= s;
        row.1 *= s
    }
    b.profile(q, &rows, 12);
}
fn cottage(b: &mut Paint, d: &mut Dice, a: &Block, sage: bool) {
    let side = -a.center.x.signum();
    let r = a.half.x;
    let w = a.half.z;
    let floor = ground(a.center.x, a.center.z);
    let h = a.top - floor;
    let q = v(a.center.x, floor, a.center.z);
    // Stone courses support a level floor. Extend only the exposed ends.
    b.block(q - Y * 0.82, v(r * 2., 1.64, w * 2.), 0x685549);
    for side in [-1., 1.] {
        for (normal, span, offset, width) in [(X * side, Z, r, w), (Z * side, X, w, r)] {
            let base = q + normal * (offset + 0.008);
            for j in 0..6 {
                let mut x = -width;
                while x < width {
                    let length = d.between(0.41, 0.95).min(width - x);
                    let center = base + span * (x + length * 0.5) + Y * (0.064 - 0.278 * j as f32);
                    if center.y + 0.36 >= ground(center.x, center.z) {
                        b.slab(
                            center,
                            span * (length - 0.009),
                            Y * 0.265,
                            normal * 0.068,
                            d.pick(&[0x98816c, 0xa8997b, 0xb39779, 0x847164]),
                        );
                    }
                    x += length;
                }
            }
        }
    }
    gables::finish(b, q, r, w, h, sage);
    let wall = if sage { 0xecc181 } else { 0xf7d69f };
    b.block(q + Y * h * 0.5, v(r * 2., h, w * 2.), wall);
    for s in [-1., 1.] {
        let face = q + Z * w * s + Y * h;
        b.face(
            &[face - X * r, face + X * r, face + Y * 1.91],
            &[wall],
            Z * s,
        );
        let edge = q + X * r * s + Y * h;
        b.block(edge, v(0.21, 0.24, w * 2. + 0.42), DARK);
        let rise = -X * s * (r + 0.56) + Y * 2.2;
        let start = edge + X * s * 0.56 - Y * 0.35;
        b.slab(
            start + rise * 0.5,
            rise,
            Y * 0.14,
            Z * (2. * w + 0.96),
            DARK,
        );
        for j in 0..8 {
            let t = j as f32 / 8.;
            let mut z = -w - 0.46;
            while z < w + 0.44 {
                let len = d.between(0.29, 0.54).min(w + 0.46 - z);
                let c = if sage {
                    d.pick(&[0x296166, 0x377672, 0x458579, 0x336d75])
                } else {
                    d.pick(&[0xa63c28, 0xb74e2f, 0xc95e3a, 0xb7472d])
                };
                b.slab(
                    start + rise * (t + 0.0625) + Z * (z + len * 0.5) + Y * 0.112,
                    rise * 0.144 + Y * 0.04,
                    Y * 0.083,
                    Z * (len - 0.009),
                    c,
                );
                z += len;
            }
        }
        for sz in [-1., 1.] {
            b.beam(
                start + Z * sz * (w + 0.46),
                start + rise + Z * sz * (w + 0.46),
                0.155,
                WOOD,
            );
        }
    }
    let u = q + X * side * (r + 0.04);
    let door = u + X * side * 0.135;
    b.block(door + Y * 1.08, v(0.18, 2.18, 1.21), DARK);
    for i in -3..=3 {
        b.block(
            door + X * side * 0.096 + Z * i as f32 * 0.14 + Y * 1.01,
            v(0.044, 2., 0.134),
            if sage { 0x32605a } else { 0x924737 },
        );
    }
    for h in [0.32, 1.68] {
        b.block(door + X * side * 0.129 + Y * h, v(0.035, 0.09, 0.93), WOOD);
    }
    b.oval(
        door + X * side * 0.18 + Y + Z * 0.32,
        Vec3::splat(0.059),
        GOLD,
        8,
    );
    for j in 0..4 {
        let step = door + X * side * (0.25 + 0.29 * j as f32) - Y * (0.05 + j as f32 * 0.143);
        if step.y + 0.12 > ground(step.x, step.z) {
            b.block(step, v(0.33, 0.23, 1.54), 0xc3ae8f);
        }
    }
    for i in [0, 1, 3, 4] {
        let z = (i as f32 / 2. - 1.) * w;
        let post = u + Z * z;
        b.beam(post, post + Y * h, 0.155, WOOD);
        for s in [-1., 1.] {
            b.beam(
                post + Y * (h - 0.68),
                post + Y * (h - 0.08) + Z * s * 0.54,
                0.115,
                WOOD,
            )
        }
    }
    for y in [0.21, 0.48, h - 0.23] {
        b.block(u + Y * y, v(0.15, 0.14, w * 2.), WOOD)
    }
    for k in [-1., 1.] {
        let center = u + Z * k * w * 0.58 + Y * 1.57 + X * side * 0.105;
        b.block(center, v(0.13, 1.33, 1.24), DARK);
        b.block(center + X * side * 0.075, v(0.055, 1.17, 1.08), BLUE);
        for i in -1..=1 {
            b.block(
                center + X * side * 0.12 + Z * (i as f32 * 0.48),
                v(0.08, 1.15, 0.047),
                GOLD,
            );
            b.block(
                center + X * side * 0.12 + Y * (i as f32 * 0.51),
                v(0.08, 0.05, 1.06),
                GOLD,
            );
        }
        for s in [k] {
            let panel = center + Z * s * 0.87;
            for i in 0..4 {
                b.block(
                    panel + Z * (i as f32 - 1.5) * 0.12,
                    v(0.135, 1.28, 0.113),
                    JADE,
                )
            }
            for j in [-1., 1.] {
                b.block(
                    panel + Y * j * 0.5 + X * side * 0.08,
                    v(0.07, 0.08, 0.54),
                    BLUE,
                )
            }
        }
        let boxpos = center - Y * 0.69 + X * side * 0.12;
        b.block(boxpos, v(0.36, 0.26, 1.52), WOOD);
        for _ in 0..15 {
            let pt = boxpos + Z * d.between(-0.68, 0.68);
            landscape::flower(b, d, pt)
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
    b.spar(Vec3::ZERO, -Y * 2.12, 0.046, 0.046, 0xbe8448, 7);
    shapes.push((b, Thing::Rope));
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
    for k in [Thing::Prize, Thing::Showcase] {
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
