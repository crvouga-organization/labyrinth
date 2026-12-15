//! The lower houses store grain in their lofts. The upper ones dry flowers
//! and peppers on the sunny gables, with narrow vents under the ridge.
use super::*;

pub(super) fn finish(b: &mut Paint, q: Vec3, r: f32, w: f32, h: f32, sage: bool) {
    let timber = if sage { 0x69412f } else { 0x633830 };
    let paint = if sage { 0x285c60 } else { 0x973f2e };
    let loft = h > 3.5;
    let downhill = q.z + wire::COUNTRY > -50.;
    let stack = q + v(-r * 0.48, h + 1., w * if downhill { -0.6 } else { 0.58 });
    if loft || !sage {
        b.block(stack, v(0.62, 2.9, 0.68), 0xac7352);
        for j in 0..6 {
            let sill = stack + Y * (0.28 + 0.185 * j as f32);
            b.block(sill, v(0.64, 0.02, 0.7), 0xd4a780);
            for s in [-1., 1.] {
                let seam = sill + Z * (s * 0.344) + Y * 0.097;
                b.block(
                    seam + X * (if j % 2 == 0 { 0.11 } else { -0.18 }),
                    v(0.019, 0.18, 0.008),
                    0xe6b585,
                );
            }
        }
        b.block(stack + Y * 1.45, v(0.8, 0.16, 0.81), timber);
        for side in [-1., 1.] {
            b.profile(
                stack + v(0., 1.53, side * 0.18),
                &[
                    (0., 0.164, 0x773b27),
                    (0.33, 0.139, 0xba5e37),
                    (0.4, 0.19, 0xec965e),
                    (0.42, 0.12, DARK),
                ],
                8,
            );
        }
    }
    // Ends of the ridge pole shelter the joint below the eaves.
    b.beam(
        q + v(0., h + 1.94, -w - 0.52),
        q + v(0., h + 1.94, w + 0.52),
        0.18,
        paint,
    );
    for s in [-1., 1.] {
        // The wheel, bearings and millhouse facade are built by the mill.
        if q.z + wire::COUNTRY > -34. && q.x < 0. && s < 0. {
            continue;
        }
        let n = Z * s;
        let base = q + n * (w + 0.037);
        let top = base + Y * h;
        let rise = 1.77;
        b.block(top, v(r * 2. + 0.16, 0.17, 0.18), timber);
        for sign in [-1., 1.] {
            let end = base + X * (sign * (r - 0.08));
            b.beam(end, end + Y * h, 0.149, timber);
            b.beam(
                end + Y * (h - 1.),
                end + Y * h - X * sign * 0.88,
                0.096,
                timber,
            );
            b.beam(top + X * sign * r, top + Y * rise, 0.14, timber);
            b.beam(
                top + X * sign * r * 0.45,
                top + X * sign * r * 0.45 + Y * 0.97,
                0.083,
                timber,
            );
        }
        let vent = top + Y * 0.575 + n * 0.035;
        b.block(vent, v(0.8, 0.88, 0.12), DARK);
        for i in -2..=2 {
            b.slab(
                vent + n * 0.07 + Y * i as f32 * 0.158,
                X * 0.76,
                Y * 0.044,
                n * 0.154 - Y * 0.094,
                paint,
            );
        }
        let count = if r > 2.5 { 2 } else { 1 };
        for i in 0..count {
            let center = base
                + X * (if count == 1 {
                    0.
                } else {
                    (2 * i - 1) as f32 * r * 0.46
                })
                + Y * (h * 0.51);
            b.block(center, v(1.2, 1.42, 0.14), timber);
            b.block(center + n * 0.08, v(1.06, 1.24, 0.05), BLUE);
            for j in -1..=1 {
                b.block(
                    center + Y * j as f32 * 0.55 + n * 0.12,
                    v(1.05, 0.052, 0.073),
                    0xe1ab65,
                );
            }
            for j in [-1., 1.] {
                b.block(
                    center + X * j * 0.17 + n * 0.12,
                    v(0.052, 1.12, 0.074),
                    0xe1ab65,
                );
                let blind = center + X * j * 0.77 + n * 0.05;
                for k in [-1., 0., 1.] {
                    b.block(
                        blind + X * k * 0.129,
                        v(0.124, 1.3, 0.087),
                        tint(paint, 1. + k * 0.055),
                    );
                }
                for t in [-1., 1.] {
                    b.block(
                        blind + Y * t * 0.42 + n * 0.066,
                        v(0.46, 0.05, 0.032),
                        timber,
                    );
                }
            }
            let ledge = center - Y * 0.72;
            b.block(ledge + n * 0.10, v(1.48, 0.15, 0.33), 0xb78257);
            if !downhill && s < 0. {
                b.slab(
                    center + Y * 0.85 + n * 0.26,
                    X * 1.56,
                    Y * 0.09,
                    n * 0.64 - Y * 0.29,
                    paint,
                );
                for k in -2..=2 {
                    let a = center + Y * 0.647 + n * 0.54 + X * k as f32 * 0.26;
                    let l = 0.18 + 0.077 * ((k + 3) * 7 % 4) as f32;
                    b.beam(a, a - Y * l, 0.017, 0xc68b49);
                    for j in 0..4 {
                        let e = a - Y * (l - j as f32 * 0.046) + X * (j % 2) as f32 * 0.065;
                        b.spar(
                            e + Y * 0.025,
                            e - Y * 0.11 - X * 0.039,
                            0.039,
                            0.007,
                            if k % 2 == 0 { 0xb53320 } else { 0xe97d22 },
                            6,
                        );
                    }
                }
            }
        }
        if loft {
            b.block(top - Y * 0.28, v(r * 2., 0.11, 0.14), paint);
            for i in -6..=6 {
                let a = top - Y * 0.141 + X * (i as f32 * r / 6.7) + n * 0.085;
                b.face(
                    &[a - X * 0.07, a - Y * 0.069, a + X * 0.07, a + Y * 0.069],
                    &[0xe0a054],
                    n,
                );
            }
        }
    }
}
