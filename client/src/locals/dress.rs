use super::*;

pub(super) fn body(b: &mut Paint, trade: Trade) {
    let (coat, trim, skin, _) = trade.palette();
    let w = trade.shoulder();
    let (waist, depth) = waist(trade);
    b.spar(Y * 0.4, Y * 0.643, 0.084, 0.074, skin, 10);
    shell(
        b,
        Vec3::ZERO,
        &[
            (0.032, waist + 0.011, depth - 0.009, coat),
            (0.078, waist, depth - 0.014, coat),
            (0.294, w + 0.008, depth, coat),
            (0.401, w, depth - 0.021, coat),
            (0.48, 0.099, 0.091, trim),
        ],
    );
    shell(
        b,
        Vec3::ZERO,
        &[
            (0.045, waist + 0.023, depth + 0.005, tint(trim, 0.62)),
            (0.059, waist + 0.021, depth + 0.005, trim),
            (0.115, waist + 0.016, depth + 0.003, trim),
        ],
    );
    match trade {
        Gardener => {
            // A pair of folded petals under the chin.
            for s in SIDES {
                fold(
                    b,
                    v(0., 0.482, 0.101),
                    v(s * 0.098, 0.41, 0.132),
                    v(s * 0.031, 0.314, 0.172),
                    X * 0.082,
                    Z * 0.024,
                    LINEN,
                );
            }
            b.spar(Y * 0.465, Y * 0.509, 0.134, 0.108, trim, 10);
            b.spar(Y * 0.5, Y * 0.523, 0.113, 0.1, LINEN, 10);
            for h in [0.165, 0.233, 0.301] {
                b.oval(v(0., h, 0.159), Vec3::splat(0.018), COPPER, 7);
            }
        }
        Courier => {
            // A cross-body satchel, sealed with the mill's mark.
            b.oval(v(-0.145, 0.034, -0.136), v(0.12, 0.141, 0.084), WOOD, 8);
            for s in SIDES {
                let a = v(0.144, 0.438, s * 0.066);
                let c = v(-0.021, 0.261, s * 0.147);
                b.beam(a, c, 0.049, DARK);
                b.beam(c, v(-0.159, 0.076, s * 0.083), 0.049, DARK);
            }
            shell(
                b,
                Vec3::ZERO,
                &[
                    (0.327, 0.259, 0.177, 0xb1273b),
                    (0.358, 0.271, 0.193, 0xeb3835),
                    (0.418, 0.225, 0.192, 0xff6949),
                    (0.459, 0.171, 0.157, 0xc63832),
                    (0.487, 0.159, 0.159, 0xff7048),
                    (0.535, 0.129, 0.137, 0xff7048),
                ],
            );
            let q = v(-0.065, 0.371, 0.192);
            b.spar(q - Z * 0.038, q, 0.058, 0.059, BLUE, 10);
            sun(b, q + Z * 0.004, 0.041, trim);
        }
        Potter => {
            // Overlapping lapels on an indigo wrap with a wide obi.
            for s in SIDES {
                let a = v(s * 0.093, 0.443, 0.103);
                let c = v(0., 0.287, 0.184 + s * 0.006);
                b.beam(a, c, 0.05, trim);
                b.beam(c, v(-s * 0.141, 0.086, 0.144), 0.05, trim);
            }
            b.oval(v(-0.077, 0.083, 0.178), v(0.071, 0.044, 0.045), COPPER, 7);
            shell(
                b,
                Vec3::ZERO,
                &[
                    (0.402, 0.163, 0.128, tint(coat, 0.76)),
                    (0.474, 0.14, 0.121, coat),
                    (0.509, 0.114, 0.11, trim),
                ],
            );
        }
        Miller => {
            // Bib and broad canvas apron. The back straps cross at the yoke.
            for s in SIDES {
                b.beam(
                    v(s * 0.111, 0.328, 0.186),
                    v(s * 0.151, 0.458, 0.081),
                    0.052,
                    LINEN,
                );
                let cross = v(0., 0.287, -0.215);
                let back = v(s * 0.117, 0.396, -0.181);
                b.beam(v(s * 0.151, 0.458, -0.081), back, 0.049, LINEN);
                b.beam(back, cross, 0.049, LINEN);
                b.beam(cross, v(-s * 0.168, 0.084, -0.141), 0.049, LINEN);
            }
            let mut top = v(0.127, 0.356, 0.209);
            for (bottom, c) in [
                (v(0.139, 0.244, 0.219), LINEN),
                (v(0.19, 0.09, 0.225), LINEN),
            ] {
                let mirror = v(-1., 1., 1.);
                b.face(&[top, top * mirror, bottom * mirror, bottom], &[c], Z);
                top = bottom;
            }
            sun(b, v(0., 0.211, 0.229), 0.085, trim);
            for s in SIDES {
                b.oval(v(s * 0.104, 0.329, 0.211), Vec3::splat(0.019), COPPER, 6);
            }
        }
    }
}

fn waist(trade: Trade) -> (f32, f32) {
    match trade {
        Gardener => (0.17, 0.162),
        Courier => (0.158, 0.143),
        Potter => (0.206, 0.186),
        Miller => (0.237, 0.215),
    }
}

// The lower garment swings with the thighs while its top sits inside the sash.
pub(super) fn hem(b: &mut Paint, trade: Trade) {
    let (coat, trim, _, _) = trade.palette();
    let (w, d) = waist(trade);
    let (r, length, depth) = match trade {
        Gardener => (0.318, 0.233, 0.278),
        Courier => (0.268, 0.103, 0.201),
        Potter => (0.311, 0.287, 0.293),
        Miller => (0.277, 0.112, 0.211),
    };
    shell(
        b,
        Vec3::ZERO,
        &[
            (-length, r, depth, trim),
            (0.018 - length, r, depth, CREAM),
            (0.038 - length, r - 0.004, depth - 0.004, tint(coat, 0.85)),
            (0.061 - length, r - 0.009, depth - 0.01, coat),
            (-0.007, 0.233_f32.max(w + 0.025), 0.188_f32.max(d), coat),
            (0.068, w + 0.004, d - 0.02, coat),
        ],
    );
    match trade {
        Gardener => {
            let q = v(-0.13, -0.006, 0.16);
            b.oval(q, v(0.101, 0.116, 0.066), WOOD, 8);
            sun(b, q + Z * 0.067, 0.048, CREAM);
            for s in SIDES {
                fold(
                    b,
                    v(s * 0.066, 0.052, -0.146),
                    v(s * 0.122, -0.028, -0.193),
                    v(s * 0.114, -0.184, -0.268),
                    X * 0.049,
                    -Z * 0.031,
                    trim,
                );
            }
        }
        Courier | Miller => {}
        Potter => {
            for s in SIDES {
                for j in 0..2 {
                    let p = v(
                        s * (0.106 + 0.073 * j as f32),
                        -0.19,
                        0.255 - 0.044 * j as f32,
                    );
                    fold(
                        b,
                        p - v(0., 0.057, -0.008),
                        p,
                        p + v(0., 0.057, -0.008),
                        v(0.036, 0., -0.021 * s),
                        Z * 0.013,
                        trim,
                    );
                }
            }
        }
    }
}

pub(super) fn apron(b: &mut Paint) {
    let mut top = X * 0.19;
    for (bottom, c) in [
        (v(0.197, -0.129, 0.034), LINEN),
        (v(0.206, -0.258, 0.045), 0xf0cf96),
        (v(0.204, -0.28, 0.047), ROSE),
        (v(0.201, -0.315, 0.047), 0xe6bd82),
    ] {
        let mirror = v(-1., 1., 1.);
        b.face(&[top, top * mirror, bottom * mirror, bottom], &[c], Z);
        top = bottom;
    }
}

pub(super) fn scarf(b: &mut Paint) {
    // Split tails hang from one knot. Both turn outward over the shoulder
    // blades and twist back in near the gold selvedge.
    for s in SIDES {
        let end = v(0.035 + s * 0.089, -0.349 - s * 0.067, -0.089);
        let mid = v(0.014 + s * 0.064, -0.171, -0.114);
        let twist = v(0.044, 0.01 * s, -0.018 * s);
        let mut a = Vec3::ZERO;
        let mut width = X * 0.026;
        for (q, span, shade) in [
            (v(s * 0.043, -0.068, -0.082), X * 0.047, 0xe54437),
            (mid, v(0.055, 0., 0.018 * s), 0xfe6340),
            (end.lerp(mid, 0.34), twist, 0xf54e39),
            (end.lerp(mid, 0.25), twist, GOLD),
            (end, twist, 0xcc4039),
        ] {
            b.face(&[a - width, a + width, q + span, q - span], &[shade], -Z);
            a = q;
            width = span;
        }
    }
}

pub(super) fn arm(b: &mut Paint, trade: Trade, s: f32, joint: Joint) {
    let (coat, trim, skin, _) = trade.palette();
    let thick = match trade {
        Gardener => 0.108,
        Courier => 0.092,
        Potter => 0.116,
        Miller => 0.135,
    };
    match joint {
        Joint::Upper => {
            b.oval(Vec3::ZERO, Vec3::splat(thick), coat, 9);
            let cuff = if matches!(trade, Gardener | Miller) {
                LINEN
            } else {
                trim
            };
            shell(
                b,
                Vec3::ZERO,
                &[
                    (-ARM, 0.074, 0.074, tint(cuff, 0.76)),
                    (-0.242, thick, thick, cuff),
                    (-0.197, thick + 0.009, thick + 0.009, coat),
                    (-0.133, thick + 0.012, thick + 0.012, coat),
                    (0., thick, thick, coat),
                ],
            );
            b.oval(-Y * ARM, Vec3::splat(0.073), skin, 7);
        }
        Joint::Lower => {
            let sleeve = match trade {
                Potter => tint(coat, 0.81),
                Courier => DARK,
                _ => skin,
            };
            b.spar(Vec3::ZERO, -Y * ARM, 0.073, 0.049, sleeve, 9);
            b.spar(-Y * 0.195, -Y * 0.235, 0.068, 0.062, trim, 9);
            b.spar(-Y * 0.228, -Y * 0.245, 0.066, 0.062, GOLD, 9);
        }
        Joint::End => {
            // Finger tips point up in a wave. The other hand closes around a grip.
            b.oval(Vec3::ZERO, v(0.067, 0.072, 0.049), skin, 8);
            b.oval(v(-s * 0.061, 0.015, 0.019), v(0.028, 0.046, 0.028), skin, 6);
            for i in 0..4 {
                let t = i as f32 - 1.5;
                let from = v(t * 0.027, 0.026, 0.);
                let to = if s < 0. {
                    v(t * 0.035, 0.117 - 0.013 * t.abs(), 0.01)
                } else {
                    v(t * 0.026, 0.052, 0.052)
                };
                b.spar(from, to, 0.018, 0.014, skin, 6);
            }
        }
    }
}

pub(super) fn leg(b: &mut Paint, trade: Trade, joint: Joint) {
    let (_, trim, _, _) = trade.palette();
    let (pants, boot) = match trade {
        Gardener => (0x30636c, 0x813b2b),
        Courier => (0x313253, 0x633031),
        Potter => (0x35305d, 0x3f303b),
        Miller => (0x564043, 0x763e2b),
    };
    match joint {
        Joint::Upper => {
            b.spar(-Y * 0.035, -Y * LEG, 0.081, 0.079, pants, 9);
            b.oval(-Y * LEG, Vec3::splat(0.087), pants, 8);
        }
        Joint::Lower => shell(
            b,
            Vec3::ZERO,
            &[
                (-LEG, 0.065, 0.071, boot),
                (-0.239, 0.079, 0.083, boot),
                (-0.156, 0.09, 0.095, trim),
                (-0.122, 0.098, 0.101, CREAM),
                (-0.098, 0.097, 0.101, pants),
                (0., 0.081, 0.082, pants),
            ],
        ),
        Joint::End => {
            shell(
                b,
                Z * 0.042,
                &[
                    (-0.081, 0.098, 0.154, INK),
                    (-0.052, 0.102, 0.161, WOOD),
                    (-0.036, 0.103, 0.162, boot),
                    (0.011, 0.091, 0.139, boot),
                    (0.045, 0.071, 0.085, boot),
                ],
            );
            b.slab(
                v(0., 0.022, 0.114),
                X * 0.076,
                Y * 0.023,
                v(0., -0.01, 0.034),
                GOLD,
            );
        }
    }
}
