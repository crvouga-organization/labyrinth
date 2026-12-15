//! Landmarks and atmospheric layers on the village to mill walk.
use super::*;
use std::f32::consts::{PI, TAU};
pub fn backdrop(m: &Layout) -> Paint {
    let mut b = Paint::default();
    let mut d = Dice(stream(m.seed, 773));
    // Three receding ridgelines, low shoulders kept clear of the line to the mill.
    for (i, r, shade, sun) in [
        (0., 134., 0x5e799d, 0xb7bac3),
        (1., 113., 0x365675, 0x78949a),
        (2., 92., 0x305559, 0x698354),
    ] {
        let peak = |j: i32| {
            let a = j as f32 * TAU / 224.;
            let u = v(a.cos(), 0., a.sin());
            let detail = (a * 33. + i * 9.).sin() * 0.75 + (a * 67.).sin() * 0.24;
            let h = (14. - 4.3 * i)
                + (a * 7. + i * 3.).sin() * 2.1
                + (a * 12. - i * 2.).cos() * 1.1
                + detail;
            v(0., h, -8.) + u * r
        };
        for j in 0..224 {
            let a = peak(j);
            let e = peak(j + 1);
            let f = v(a.x * 0.87, -12., -8. + (a.z + 8.) * 0.87);
            let g = v(e.x * 0.87, -12., -8. + (e.z + 8.) * 0.87);
            let c = if a.y > e.y { shade } else { sun };
            b.face(&[a, e, g, f], &[c, c, shade, shade], -a);
            if i > 1. && j % 2 == 0 {
                for _ in 0..4 {
                    let q = a.lerp(e, d.r());
                    let h = d.between(0.8, 3.4);
                    b.spar(
                        q - Y * 0.3,
                        q + Y * h,
                        0.55,
                        0.025,
                        d.pick(&[0x496452, 0x436357, 0x3e5251]),
                        5,
                    );
                }
            }
        }
    }
    // An orchard fringe makes the village feel set into the hillside.
    for i in -16..=16 {
        let x = i as f32 * 0.91;
        let z = d.between(-78., -74.);
        let q = v(x, ground(x, z) - 0.3, z);
        let h = d.between(2., 5.);
        b.spar(q, q + Y * h, 0.16, 0.09, DARK, 6);
        for _ in 0..5 {
            let f = q + Y * h + v(d.between(-1., 1.), d.r(), d.between(-1., 1.));
            b.oval(
                f,
                v(1.35, 0.91, 1.25),
                d.pick(&[0x80a34f, 0xa3a634, 0x57874f]),
                6,
            );
        }
    }
    for i in [0] {
        let q = v(7.4, 5.4, -75.);
        let h = if i == 0 { 5.5 } else { d.between(2., 4.) };
        b.block(q + Y * h * 0.5, v(3.7, h, 3.1), 0xe9bb80);
        for x in [-1., 1.] {
            let e = q + Y * h + X * x * 2.2;
            b.slab(
                e - X * x * 1.1 + Y * 0.64,
                X * 2.2 - Y * x * 1.52,
                Z * 4.,
                Y * 0.2,
                if i == 0 { JADE } else { COPPER },
            );
            b.block(
                q + Y * h * 0.5 + X * x * 1.65 + Z * 1.57,
                v(0.17, h, 0.15),
                WOOD,
            );
        }
        let f = q + Y * h + Z * 1.56;
        b.face(&[f - X * 2., f + X * 2., f + Y * 1.4], &[0xe5b16d], Z);
        if i == 0 {
            let a = f - Y * 1.43;
            b.block(a, v(2., 2.36, 0.16), BLUE);
            b.profile(
                a + Z * 0.2 - Y * 0.55,
                &[
                    (0., 0.66, GOLD),
                    (0.16, 0.66, COPPER),
                    (0.42, 0.43, 0xc58437),
                    (0.95, 0.37, GOLD),
                    (1.2, 0.1, DARK),
                ],
                12,
            );
            b.spar(a + Y, a + Y * 1.55, 0.05, 0.05, DARK, 8);
            b.oval(a - Y * 0.56, Vec3::splat(0.17), GOLD, 7);
            b.beam(a - X * 1.56 - Y * 1.3, a + X * 1.56 - Y * 1.3, 0.18, WOOD);
        }
    }
    for i in -9..10 {
        let x = i as f32 * 5.;
        for j in 0..7 {
            let z = 59. + j as f32 * 4.;
            let h = 5. + (x * 0.2 + z * 0.23).cos() * 1.5 + j as f32 * 1.02;
            b.block(v(x, h * 0.5, z), v(5.2, h, 0.75), 0x8e988a);
            if d.r() < 0.7 {
                b.block(v(x, h * 0.5, z + 2.), v(0.82, h, 4.6), 0x9c9584)
            }
        }
    }
    b
}
fn cypress(b: &mut Paint, d: &mut Dice, q: Vec3, h: f32) {
    b.spar(q, q + Y * h * 0.8, 0.18, 0.075, WOOD, 8);
    for i in 0..12 {
        let t = i as f32 / 12.;
        let a = i as f32 * 2.4;
        let u = X * a.cos() + Z * a.sin();
        let r = (1. - t * 0.75) * 0.65;
        let pt = q + Y * (0.23 + t * 0.75) * h;
        b.oval(
            pt + u * r * 0.33,
            v(r, 1.14, r),
            d.pick(&[0x517749, 0x63864b, 0x53713b, 0x364f43]),
            7,
        );
    }
}
fn creeper(b: &mut Paint, d: &mut Dice, a: Vec3, length: f32, n: Vec3) {
    let u = n.cross(Y);
    let mut q = a;
    for j in 0..(length * 8.) as usize {
        let end = q - Y * 0.127 + u * (j as f32 * 0.63).cos() * 0.065;
        b.beam(q, end, 0.022, 0x655733);
        for s in [-1., 1.] {
            let pt = q + n * 0.032 + u * s * d.between(0.03, 0.21);
            let w = u * d.between(0.056, 0.118);
            let c = d.pick(&[0x82a04d, 0x82a938, 0x445e42, 0x6a9338]);
            b.face(
                &[pt + Y * 0.08, pt + w, pt - Y * 0.16 + n * 0.057, pt - w],
                &[c, tint(c, 0.78), tint(c, 1.24), c],
                n,
            );
            if d.r() < 0.08 {
                b.oval(
                    pt + n * 0.08,
                    v(0.045, 0.078, 0.045),
                    d.pick(&[0xfab63a, 0xde5428]),
                    5,
                )
            }
        }
        q = end;
    }
}
pub fn landmarks(m: &Layout) -> Paint {
    let mut b = Paint::default();
    let mut d = Dice(stream(m.seed, 611));
    for (x, z, h) in [
        (-9.9, -47.2, 5.4),
        (-10.35, -64.4, 5.3),
        (3.8, -51.8, 4.7),
        (-7.8, 31., 5.),
        (7.3, 43., 7.),
        (-2.96, 51., 5.75),
        (2.55, 50., 6.9),
    ] {
        cypress(&mut b, &mut d, v(x, ground(x, z), z), h)
    }
    for (z, y, r) in [(39.44, 6.05, 1.81)] {
        let q = v(0., y, z);
        let apex = q + Y * (r + 1.33);
        // Close the spandrel and carry the lintel over the whole throat.
        for j in 0..22 {
            let rim = |i: i32| {
                let a = i as f32 * PI / 22.;
                q + (X * a.cos() + Y * a.sin()) * r
            };
            let a = rim(j);
            let e = rim(j + 1);
            let h = v(a.x, apex.y, a.z);
            let t = v(e.x, apex.y, e.z);
            b.face(&[a, e, t, h], &[0x905535, 0x875235, 0xc39867, 0xd3a471], -Z);
            b.face(&[a, e, e + Z * 0.48, a + Z * 0.48], &[BLUE], -Y);
        }
        for s in [-1., 1.] {
            let col = q + X * s * (r + 0.71);
            b.block(col + Y * 0.32, v(0.65, 5.4, 0.55), 0xc48c58);
            b.block(col + Y * 2.92, v(0.88, 0.19, 0.81), BLUE);
            b.block(col + Y * 2.74, v(0.78, 0.085, 0.72), GOLD);
            b.block(col + Y * 1.14 - Z * 0.32, v(0.18, 2.7, 0.052), JADE);
            for _ in 0..5 {
                let a = apex + X * s * d.between(1.46, 3.75) - Z * 0.56;
                let len = d.between(0.64, 3.5);
                creeper(&mut b, &mut d, a, len, -Z);
            }
        }
        b.block(apex, v(7.87, 0.28, 1.12), BLUE);
        b.block(apex - Y * 0.18, v(7.64, 0.09, 1.), GOLD);
        b.block(apex + Y * 0.21, v(8.07, 0.21, 1.19), 0xb87642);
        for i in -12..=12 {
            b.spar(
                apex + X * i as f32 * 0.3 + Y * 0.36 - Z * 0.68,
                apex + X * i as f32 * 0.3 + Y * 0.61 + Z * 0.5,
                0.155,
                0.15,
                JADE,
                7,
            );
        }
        let seal = apex - Y * 0.51 - Z * 0.26;
        b.spar(seal, seal - Z * 0.08, 0.52, 0.48, BLUE, 24);
        b.band(seal - Z * 0.095, X, Y, 0.235, 0.345, 0., TAU, GOLD);
        for i in 0..12 {
            let a = i as f32 * PI / 6.;
            let u = X * a.cos() + Y * a.sin();
            b.beam(
                seal + u * 0.38 - Z * 0.11,
                seal + u * 0.48 - Z * 0.11,
                0.052,
                CREAM,
            )
        }
    }
    // A dark iron watercourse and little landings mark the two bends.
    for (z, x) in [(15.9, 0.), (21.4, m.bend), (24.6, 0.)] {
        let q = v(x, height(z), z);
        for s in [-1., 1.] {
            let a = q + X * s * 1.59;
            b.spar(a, a + Y * 0.7, 0.21, 0.16, 0x74655a, 7);
            b.spar(a + Y * 0.62, a + Y * 0.74, 0.185, 0.18, JADE, 8);
            b.oval(a + Y * 0.76, v(0.13, 0.09, 0.13), GOLD, 7);
        }
    }
    for _ in 0..430 {
        let z = d.between(8.25, 25.6);
        let x = d.between(-9., 9.);
        let point = p(x, z);
        if m.blocks.iter().any(|r| r.contains(point, 0.08))
            || !m.blocks.iter().any(|r| r.contains(point, 0.71))
        {
            continue;
        }
        let q = v(x, height(z), z);
        b.oval(
            q,
            v(0.21, 0.13, 0.19) * d.between(0.28, 1.14),
            d.pick(&[0x5e644b, 0x675e54, 0x676858]),
            6,
        );
        for i in 0..6 {
            let a = i as f32;
            let u = v(a.cos(), 0., a.sin());
            let w = u.cross(Y) * 0.067;
            b.face(
                &[q - w, q + u * 0.22 + Y * d.between(0.13, 0.58), q + w],
                &[0x324841, 0x96b26d, LEAF],
                Y,
            );
        }
    }
    let stream = v(-5.6, 0.1, WHEEL.z - 0.6);
    b.block(stream, v(3.3, 0.13, 2.), 0x367583);
    for _ in 0..56 {
        let q = stream + v(d.between(-1.45, 1.45), 0.076, d.between(-0.89, 0.89));
        b.block(
            q,
            v(d.between(0.1, 0.5), 0.018, 0.037),
            d.pick(&[0x8edbd3, 0x65c5bd, 0x449ea2]),
        );
    }
    for z in [42.86, 44.94] {
        b.block(
            v(-5.6, 0.15, z + mill::PLACEMENT.z),
            v(3.5, 0.34, 0.19),
            0x786555,
        )
    }
    // A row of shaped paving stones, set at the actual ramp angle.
    for i in 0..75 {
        let z = -3. + i as f32 * 0.64;
        if z < 8. {
            continue;
        }
        if (11.8..24.1).contains(&z) || (33.0..37.0).contains(&z) {
            continue;
        }
        let x = d.between(-0.56, 0.56);
        let q = v(x, height(z) + 0.012, z);
        let c = d.pick(&[0xc8a16d, 0xd8af76, 0xc39d68, 0xe0b585]);
        let w = d.between(0.15, 0.48);
        let pts: Vec<_> = (0..7)
            .map(|j| {
                let t = TAU * j as f32 / 7.;
                let u = t.cos() * w;
                let a = t.sin() * w * 0.61;
                q + v(u, height(z + a) - height(z), a) * d.between(0.8, 1.14)
            })
            .collect();
        b.face(&pts, &[tint(c, 0.9), c, c, tint(c, 1.09), c, c, c], Y);
    }
    b
}
