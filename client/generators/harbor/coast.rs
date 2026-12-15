use super::*;

pub(super) fn tower(b: &mut Paint) {
    // Limewash, painted courses of red oxide and an octagonal copper gallery.
    let o = v(BEACON.x, LIGHT, BEACON.z);
    let stone = 0x6c6d61;
    b.profile(
        o,
        &[
            (-24., 2.33, stone),
            (-20., 2.19, 0x9b8d77),
            (-18.8, 2.04, IVORY),
            (-18.5, 1.94, 0xd4ba94),
            (-18.32, 1.82, IVORY),
            (-15., 1.74, RED),
            (-12.46, 1.65, IVORY),
            (-8., 1.54, RED),
            (-5.74, 1.46, IVORY),
            (-3.15, 1.39, 0xd3b185),
            (-3., 1.47, BOTTLE),
            (-2.82, 1.62, 0x327c78),
            (-2.1, 2.04, PITCH),
            (-1.84, 2.09, 0x487572),
            (-1.74, 1.42, RED),
            (-1.31, 1.34, GOLD),
            (-1.18, 1.33, 0xffcb72),
            (1.18, 1.33, PITCH),
            (1.3, 1.75, BOTTLE),
            (1.46, 1.8, JADE),
            (2.06, 1.42, 0x58a196),
            (2.59, 0.55, BOTTLE),
            (2.84, 0.22, GOLD),
            (3.09, 0.18, GOLD),
        ],
        24,
    );
    b.oval(o + Y * 3.2, v(0.28, 0.38, 0.28), GOLD, 10);
    for i in 0..12 {
        let a = TAU * i as f32 / 12.;
        let u = radial(a);
        let w = u.cross(Y);
        b.beam(
            o + u * 1.35 - Y * 1.24,
            o + u * 1.35 + Y * 1.25,
            0.091,
            PITCH,
        );
        b.beam(
            o + u * 1.96 - Y * 1.84,
            o + u * 1.96 - Y * 0.81,
            0.065,
            PITCH,
        );
        b.beam(
            o + u * 1.47 - Y * 3.2,
            o + u * 1.97 - Y * 2.14,
            0.117,
            BOTTLE,
        );
        b.beam(
            o + u * 1.82 + Y * 1.4,
            o + u * 0.41 + Y * 2.7,
            0.066,
            0x286b68,
        );
        if i % 3 == 0 {
            for (y, r) in [(-4.47, 1.45), (-10.33, 1.59), (-16.5, 1.76)] {
                let q = o + Y * y + u * r;
                b.slab(q, w * 0.66, Y * 1.51, u * 0.12, 0xd8b890);
                b.slab(q + u * 0.072, w * 0.445, Y * 1.31, u * 0.085, PITCH);
                b.beam(
                    q - w * 0.27 + u * 0.12,
                    q + w * 0.27 + u * 0.12,
                    0.08,
                    BRONZE,
                );
                b.slab(q - Y * 0.82, w * 0.82, Y * 0.165, u * 0.39, 0xb47545);
            }
        }
    }
    for y in [-1.42, -0.83] {
        ring(b, o + Y * y, X, Z, 1.97, 0.068, 24, PITCH);
    }
    let door = o - Y * 19.48 - X * 2.05;
    b.block(door, v(0.3, 2.46, 1.46), PITCH);
    b.block(door - X * 0.165, v(0.11, 2.29, 1.24), BOTTLE);
    for k in [-1., 1.] {
        b.beam(
            door - X * 0.24 + Y * k * 0.68 - Z * 0.61,
            door - X * 0.24 + Y * k * 0.68 + Z * 0.61,
            0.075,
            BRONZE,
        );
    }
}

pub(super) fn quay(b: &mut Paint, d: &mut Dice) {
    let q = v(PIER.center.x, PIER.top, PIER.center.z);
    let length = 2. * PIER.half.z;
    for i in 0..50 {
        let a = q + Z * (length * ((i as f32 + 0.5) / 50. - 0.5));
        let c = d.pick(&[0x89644e, 0x916b4d, 0x946e54, 0xa67e59, 0x735544]);
        b.block(
            a - Y * 0.058,
            v(
                2. * PIER.half.x + d.between(-0.062, 0.073),
                0.116,
                length / 50. - 0.012,
            ),
            c,
        );
        for side in [-1., 1.] {
            let f = a + X * (side * 1.17) + Y * 0.003;
            b.face(
                &[f - X * 0.023, f + Z * 0.024, f + X * 0.022, f - Z * 0.023],
                &[PITCH],
                Y,
            );
        }
        for _ in 0..3 {
            let f = a + v(d.between(-0.92, 0.92), 0.001, d.between(-0.11, 0.11));
            b.face(
                &[f - X * 0.48, f + X * 0.28 + Z * 0.012, f + X * 0.45],
                &[c, tint(c, 0.55), c],
                Y,
            );
        }
    }
    for s in [-1., 1.] {
        let rib = q + X * (s * 1.18) - Y * 0.24;
        b.block(rib, v(0.24, 0.27, length), PITCH);
        for j in 0..6 {
            let a = q + X * (s * 1.57) + Z * (j as f32 * 2.8 - 7.);
            let h = d.between(0.42, 0.64);
            b.spar(a - Y * 3.4, a + Y * h, 0.172, 0.138, 0x5a3e32, 9);
            b.spar(
                a + Y * (h - 0.18),
                a + Y * (h - 0.043),
                0.153,
                0.16,
                BOTTLE,
                10,
            );
            b.spar(
                a + Y * (h - 0.036),
                a + Y * (h + 0.007),
                0.153,
                0.151,
                LINE,
                9,
            );
            if j < 4 {
                line(b, a + Y * 0.31, a + Y * 0.31 + Z * 2.8, 0.29, 0.043, LINE);
                for k in 1..4 {
                    let pt = a + v(
                        s * 0.07,
                        0.04 + 0.064 * (k as f32 - 2.).abs(),
                        k as f32 * 0.7,
                    );
                    b.oval(
                        pt,
                        v(0.092, 0.142, 0.104),
                        if k % 2 == 1 { RED } else { IVORY },
                        7,
                    );
                }
            }
        }
    }
    // Tar and forged hardware at the waterline. The narrow fishing
    // lanterns face the sea, leaving an open gantry towards the village.
    for s in [-1., 1.] {
        let f = q + v(s * 1.72, 0., 4.12);
        b.spar(f - Y * 3., f + Y * 3.21, 0.17, 0.082, WOOD, 9);
        b.beam(
            f + Y * 2.86 - X * s * 0.59,
            f + Y * 2.86 + X * s * 0.34,
            0.14,
            BOTTLE,
        );
        let lamp = f + Y * 2.26 - X * s * 0.46;
        b.profile(
            lamp,
            &[
                (0., 0.082, PITCH),
                (0.14, 0.213, 0xffbd62),
                (0.475, 0.163, BOTTLE),
                (0.528, 0.224, PITCH),
                (0.64, 0.048, PITCH),
            ],
            8,
        );
    }
}

// Nearby surf uses metre samples, then the spacing grows geometrically.
// Vertex alpha 2 identifies water. Red is proximity to the tide line.
pub(super) fn inlet(b: &mut Paint) {
    let mut axis = Vec::from_iter(-24..=24)
        .into_iter()
        .map(|x| x as f32)
        .collect::<Vec<_>>();
    for span in [26., 29., 33., 41., 56., 96., 160., 320., 480.] {
        axis.push(span);
        axis.insert(0, -span);
    }
    let edge = wire::region::MILL_START + 6.;
    let rows = (0..=40)
        .map(|j| edge - j as f32)
        .chain([edge - 44., edge - 52., edge - 66., edge - 88., edge - 118.])
        .collect::<Vec<_>>();
    let point = |x: f32, z: f32| {
        let a = v(x, SEA, z);
        let h = if z < wire::region::MILL_START {
            wire::region::source_sample(0, x, z)
        } else {
            wire::ground(x, z)
        };
        (
            a,
            (((1. - (SEA - h) / 3.6).clamp(0., 1.) * 255.) as u32) << 16,
        )
    };
    for row in rows.windows(2) {
        for span in axis.windows(2) {
            let a = point(span[0], row[0]);
            let c = point(span[1], row[0]);
            let e = point(span[1], row[1]);
            let f = point(span[0], row[1]);
            b.face(&[a.0, c.0, e.0, f.0], &[a.1, c.1, e.1, f.1], Y);
        }
    }
    for color in &mut b.colors {
        color[3] = 2.;
    }
}
