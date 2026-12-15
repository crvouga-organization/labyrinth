//! The same pattern grades around a stockier frame. The dipped skirt seams,
//! bias-cut cuffs and seams at knee and elbow bend with the underlying limb.
use super::*;

fn hem(style: Cut) -> f32 {
    if matches!(
        style.hair,
        Cap::Knot | Cap::Turban | Cap::Kerchief | Cap::Straw
    ) {
        0.55
    } else if matches!(style.work, Cargo::Map | Cargo::Book) {
        0.51
    } else {
        0.70
    }
}

pub(super) fn coat(b: &mut Block, style: Cut) {
    let Cut {
        build: w,
        dye,
        facing,
        hide,
        hair,
        work,
        ..
    } = style;
    let apron = matches!(work, Cargo::Tray | Cargo::Clay | Cargo::Bread);
    let broad = matches!(hair, Cap::Knot | Cap::Turban | Cap::Kerchief | Cap::Straw);
    let hem = hem(style);
    let edge = if broad { 0.274 } else { 0.233 };
    let depth = if broad { 0.215 } else { 0.184 };
    let skirt = tint(dye, 0.78);
    let rings = [
        (hem, edge, depth, -0.021, tint(facing, 0.76)),
        (hem + 0.019, edge + 0.002, depth + 0.002, -0.021, BRASS),
        (hem + 0.025, edge, depth, -0.021, skirt),
        (
            hem + 0.056,
            edge - 0.004,
            depth - 0.004,
            -0.019,
            tint(dye, 0.54),
        ),
        (hem + 0.071, edge - 0.007, depth - 0.009, -0.017, skirt),
        (0.834, 0.213, 0.163, -0.009, dye),
        (0.908, 0.192, 0.141, -0.007, dye),
        (0.968, 0.156, 0.117, -0.005, tint(dye, 0.74)),
        (1.009, 0.149, 0.115, -0.004, tint(dye, 0.63)),
        (1.056, 0.155, 0.123, 0.003, dye),
        (1.138, 0.16, 0.12, 0.009, dye),
        (1.235, 0.187, 0.13, 0.013, dye),
        (1.295, 0.205, 0.125, 0.006, tint(dye, 1.06)),
        (1.346, 0.204, 0.093, -0.004, tint(dye, 0.88)),
        (1.381, 0.104, 0.08, -0.002, tint(dye, 0.6)),
        (1.386, 0.049, 0.05, 0., tint(dye, 0.6)),
    ];
    b.patch(36, rings.len(), true, |u, row| {
        let a = u * TAU;
        let (mut p, c) = profile(&rings, row, a);
        let loose = ((0.95 - p.y) / (0.95 - hem)).clamp(0., 1.);
        let crease = (a * 10. + 1.8 * loose + 1.4 * (a * 2.).sin()).sin();
        let ribs = (a * 7. - 0.78 * p.y).cos();
        let fold = (0.54 * crease + 0.46 * ribs) * (0.016 * loose + 0.004);
        p.x = p.x * w + a.sin() * fold;
        p.z = p.z * w.sqrt() + a.cos() * fold;
        p.y -= loose * (0.035 * (1. - a.cos()) + 0.012 * (a * 3. + 1.6).sin());
        let panel = apron && a.cos() > 0.38 && row <= 8;
        let c = if panel {
            let linen = if matches!(work, Cargo::Clay) {
                0xd0a385
            } else {
                FLAX
            };
            if row == 1 { facing } else { linen }
        } else {
            c
        };
        let cloth = match work {
            Cargo::Parcel if row > 8 => paint(FLAX, dye, 0.45),
            Cargo::Tray if row >= 9 && a.cos() > 0.88 => FLAX,
            Cargo::Bread | Cargo::Clay if row >= 8 && a.cos() > 0.57 => FLAX,
            Cargo::Catch if matches!(row, 10 | 12) => paint(dye, FLAX, 0.28),
            Cargo::Book | Cargo::Map if row <= 1 => tint(facing, 0.74),
            _ => c,
        };
        let cloth = if row <= 4 {
            style
                .habitat
                .border(&mut p, (u * 36.).round() as usize, row, cloth)
        } else {
            cloth
        };
        let pigment = tint(cloth, 0.972 + 0.054 * ribs + 0.096 * crease - 0.14 * loose);
        let bind = if row <= 7 {
            let leg = LEGS[usize::from(p.x >= 0.)][0];
            between(
                Hip,
                leg,
                (loose * 1.27).min(1.) * (0.73 + 0.27 * a.sin().abs()),
            )
        } else {
            between(Hip, Chest, (p.y - 0.995) / 0.252)
        };
        (p, pigment, bind)
    });
    // The belt and its hammered brass buckle share a pivot with the waist.
    let edge = tint(LEATHER, 0.66);
    b.loft(
        Vec3::ZERO,
        on(Hip),
        22,
        &[
            (0.956, 0.158 * w, 0.124 * w.sqrt(), -0.005, edge),
            (0.963, 0.169 * w, 0.132 * w.sqrt(), -0.005, facing),
            (0.975, 0.165 * w, 0.129 * w.sqrt(), -0.005, LEATHER),
            (
                1.022,
                0.16 * w,
                0.124 * w.sqrt(),
                -0.004,
                tint(LEATHER, 1.23),
            ),
            (1.028, 0.16 * w, 0.124 * w.sqrt(), -0.004, BRASS),
            (1.033, 0.143 * w, 0.114 * w.sqrt(), -0.004, edge),
        ],
    );
    let stud = v(0.032, 0.991, 0.124 * w.sqrt());
    b.bead(Hip, stud, v(0.041, 0.034, 0.014), BRASS, 8);
    b.bead(Hip, stud + Z * 0.012, v(0.022, 0.017, 0.006), facing, 8);
    // The neck turns progressively from the collar to the skull.
    b.patch(14, 5, true, |u, i| {
        let y = 1.32 + i as f32 * 0.037;
        let r = [0.086, 0.073, 0.068, 0.067, 0.081][i];
        let (s, c) = (TAU * u).sin_cos();
        (
            v(s * r, y, c * r - 0.006),
            tint(hide, 0.64 + 0.052 * i as f32),
            between(Chest, Head, (y - 1.35) / 0.099),
        )
    });
    if !matches!(work, Cargo::Basket | Cargo::Catch) {
        tailor::layer(b, style, &rings);
        return;
    }
    // Drape the yoke on the actual coat cross-section. A fixed scarf
    // radius would cut into the chest of the broadest workers.
    let fall = match work {
        Cargo::Catch => 0.58,
        Cargo::Basket if matches!(hair, Cap::Knot) => 0.72,
        _ => 1.,
    };
    let collar = |a: f32, i: usize| {
        let h = [1.321, 1.326, 1.351, 1.364, 1.381, 1.398][i]
            + a.sin().powi(2) * [0.054, 0.05, 0.032, 0.025, 0.015, 0.004][i]
            - a.cos().max(0.).powi(4) * [0.124, 0.115, 0.094, 0.075, 0.038, 0.002][i] * fall;
        if i == 5 {
            return v(0.082 * a.sin(), h, 0.085 * a.cos() - 0.004);
        }
        let hi = rings
            .partition_point(|&(y, ..)| y < h)
            .clamp(1, rings.len() - 2);
        let lo = hi - 1;
        let t = ((h - rings[lo].0) / (rings[hi].0 - rings[lo].0)).clamp(0., 1.);
        let width = (rings[lo].1 * (1. - t) + rings[hi].1 * t) * w;
        let depth = (rings[lo].2 * (1. - t) + rings[hi].2 * t) * w.sqrt();
        let z = rings[lo].3 * (1. - t) + rings[hi].3 * t;
        let gap = [0.009, 0.014, 0.011, 0.016, 0.01, 0.012][i];
        v(
            a.sin() * (width + gap) * (1. - 0.08 * a.sin().powi(2)),
            h,
            a.cos() * (depth + gap) + z,
        )
    };
    b.patch(36, 6, true, |u, i| {
        let a = TAU * u;
        let p = collar(a, i);
        let sailor = matches!(work, Cargo::Catch);
        (
            p,
            if sailor {
                [FLAX, FLAX, tint(dye, 0.62), facing, tint(dye, 0.58), FLAX][i]
            } else {
                [
                    BRASS,
                    BRASS,
                    facing,
                    tint(facing, 0.9),
                    tint(facing, 0.68),
                    FLAX,
                ][i]
            },
            between(Hip, Chest, (p.y - 0.995) / 0.252),
        )
    });
    let offset = if matches!(hair, Cap::Knot) { 0.36 } else { 0. };
    let knot = collar(offset, 2) + v(0.006, 0., 0.006);
    let pin = 0.5 + fall * 0.5;
    if matches!(work, Cargo::Catch) {
        // A reef knot stays below the chin, leaving both shoulders free.
        b.bead(Chest, knot, v(0.023, 0.019, 0.018), facing, 7);
        for s in SIDE {
            b.stroke(Chest, 5, 7, |t| {
                (
                    knot + v(s * (0.012 + 0.021 * t), -0.092 * t, 0.003 + 0.022 * t),
                    0.006 + 0.007 * t,
                    if t > 0.82 { FLAX } else { facing },
                )
            });
        }
        return;
    }
    b.bead(Chest, knot, v(0.035, 0.045, 0.015) * pin, BRASS, 8);
    b.bead(
        Chest,
        knot + Z * 0.013,
        v(0.023, 0.026, 0.009) * pin,
        tint(facing, 0.82),
        8,
    );
    // Split tail slung back over the shoulder. Skin the collar attachment
    // with the chest so it stays connected even in a strong gust.
    for n in 0..2 {
        let q = b.pivot(Scarf);
        b.patch(6, 14, false, |u, i| {
            let t = i as f32 / 13.;
            let x = (u - 0.5) * 0.083 * (1. + 0.43 * t);
            let y = t * (0.3 + 0.1 * n as f32) * fall.sqrt() - x * t * (0.29 + n as f32 * 0.49);
            let point = q + v(
                x + (0.07 - 0.137 * n as f32) * t,
                -y,
                0.066 * (1. - 7. * t).max(0.) - 0.008 - 0.059 * t - 0.024 * (PI * t).sin()
                    + 0.011 * (TAU * u + 3. * t).cos(),
            );
            let dye = match i {
                11 => BRASS,
                13 => tint(facing, 0.63),
                _ => tint(facing, 0.83 + 0.16 * (u * TAU).sin()),
            };
            let bind = if i < 5 {
                between(Chest, Scarf, t * 3.4)
            } else {
                between(Scarf, Tip, (t - 0.34) / 0.49)
            };
            (point, dye, bind)
        });
    }
}

pub(super) fn limbs(b: &mut Block, style: Cut) {
    let Cut {
        dye,
        build: w,
        hide,
        facing,
        ..
    } = style;
    let trouser = paint(0x24283c, dye, 0.21);
    for (i, s) in SIDE.into_iter().enumerate() {
        let [leg, calf, foot] = LEGS[i];
        let x = b.pivot(leg).x;
        let rings = [
            (0.146, 0.056, 0.064, 0., LEATHER),
            (0.227, 0.068, 0.073, -0.012, trouser),
            (0.312, 0.076, 0.081, -0.014, tint(trouser, 1.17)),
            (0.386, 0.071, 0.069, 0., trouser),
            (0.445, 0.066, 0.079, 0.003, tint(trouser, 0.81)),
            (0.476, 0.071, KNEE_RADIUS, 0.006, tint(trouser, 1.12)),
            (0.512, 0.071, 0.078, 0., trouser),
            (0.557, 0.082, 0.087, -0.002, tint(trouser, 0.76)),
            (0.679, 0.098, 0.106, -0.004, trouser),
            (0.821, 0.106, 0.118, 0., trouser),
            (0.904, 0.095, 0.092, 0., tint(trouser, 0.65)),
        ];
        b.patch(14, rings.len(), true, |u, j| {
            let (mut p, col) = profile(&rings, j, u * TAU);
            // Taper the hidden lining within the cut of the coat. A full
            // cylinder through the hip would pierce the skirt on a climb.
            let lining = (1. - (p.y - hem(style) + 0.023) / 0.168).clamp(0.12, 1.);
            p.x = x + p.x * w.sqrt() * lining;
            p.z *= lining;
            (p, col, between(calf, leg, (p.y - 0.417) / 0.127))
        });
        // A turned sole, lifted toe and overlapping ankle gusset.
        let sole = 0x352335;
        let boot = tint(LEATHER, 1.18);
        let boot_rows = [
            (0.001, 0.002, 0.002, 0.043, sole),
            (0.002, 0.058, 0.118, 0.043, sole),
            (0.005, 0.074, 0.143, 0.052, sole),
            (0.024, 0.075, 0.144, 0.052, 0x98613b),
            (0.032, 0.074, 0.142, 0.052, LEATHER),
            (0.068, 0.073, 0.138, 0.049, boot),
            (0.089, 0.068, 0.099, 0.017, tint(boot, 0.95)),
            (0.126, 0.058, 0.077, 0.003, LEATHER),
            (0.160, 0.068, 0.074, 0., tint(LEATHER, 0.74)),
            (0.184, 0.079, 0.082, 0., boot),
            (0.219, 0.079, 0.084, 0., LEATHER),
            (0.258, 0.087, 0.089, -0.005, BRASS),
            (0.271, 0.091, 0.092, -0.007, tint(LEATHER, 1.24)),
            (0.274, 0.069, 0.073, -0.006, tint(LEATHER, 0.67)),
        ];
        b.patch(15, boot_rows.len(), true, |u, j| {
            let (mut p, col) = profile(&boot_rows, j, TAU * u);
            p.y += (p.z - 0.117).max(0.) * 0.14;
            p.x += x - s * 0.053 * p.z;
            (p, col, between(foot, calf, (p.y - 0.071) / 0.11))
        });
        b.bead(
            calf,
            v(x + s * 0.079, 0.219, 0.003),
            v(0.011, 0.015, 0.014),
            BRASS,
            6,
        );

        let [upper, lower, hand] = ARMS[i];
        let x = b.pivot(upper).x;
        let rings = [
            (0.745, 0.024, 0.027, 0., hide),
            (0.786, 0.032, 0.032, 0., hide),
            (0.811, 0.041, 0.038, 0., tint(hide, 1.05)),
            (0.878, 0.052, 0.05, 0., tint(hide, 0.95)),
            (0.956, 0.059, 0.057, 0., tint(hide, 0.74)),
            (0.972, 0.079, 0.075, 0., tint(facing, 0.62)),
            (0.98, 0.083, 0.077, 0., BRASS),
            (1.005, 0.078, 0.073, 0., facing),
            (1.028, 0.079, 0.073, 0., FLAX),
            (1.045, 0.069, 0.071, 0., tint(dye, 0.78)),
            (1.071, 0.073, 0.077, -0.005, tint(dye, 1.06)),
            (1.106, 0.073, 0.079, -0.006, dye),
            (1.171, 0.079, 0.084, -0.005, dye),
            (1.231, 0.084, 0.091, 0., tint(dye, 1.08)),
            (1.287, 0.083, 0.087, 0., dye),
            (1.314, 0.083, 0.089, -0.001, dye),
            (1.341, 0.079, 0.079, 0., tint(dye, 1.03)),
            (1.36, 0.071, 0.064, 0., tint(dye, 1.06)),
            (1.366, 0.021, 0.024, 0., tint(dye, 0.96)),
            (1.367, 0.005, 0.006, 0., tint(dye, 0.95)),
        ];
        b.patch(14, rings.len(), true, |u, j| {
            let a = TAU * u;
            let (mut p, col) = profile(&rings, j, a);
            let col = tailor::sleeve(&mut p, style, j, a, col);
            let flare = (a * 5. + 8. * p.y).cos() * 0.003;
            let cap = ((p.y - 1.287) / 0.081).clamp(0., 1.);
            p.x = x + p.x * w.sqrt() + flare * a.sin() - s * (0.011 + 0.029 * cap);
            p.y -= cap * (s * a.sin() * 0.029) * (p.z.hypot(p.x - x + 0.04 * s) / 0.066).min(1.);
            p.z += flare * a.cos();
            let bind = if p.y > 1.2 {
                between(
                    upper,
                    Chest,
                    ((p.y - 1.244) * 5.8) * ((0.72 - s * a.sin()).clamp(0., 1.)),
                )
            } else if p.y < 0.815 {
                between(hand, lower, (p.y - 0.74) / 0.074)
            } else {
                between(lower, upper, (p.y - 0.984) / 0.119)
            };
            (p, col, bind)
        });
        // A cupped palm and tapered fingers curl around the two handles.
        let h = b.pivot(hand);
        b.bead(
            hand,
            h + v(s * 0.008, -0.009, 0.),
            v(0.03, 0.05, 0.047),
            hide,
            8,
        );
        for finger in 0..4 {
            let z = (finger as f32 - 1.5) * 0.021;
            let start = h + v(s * 0.022, -0.024, z);
            let mid = h + v(s * 0.023, -0.091, z);
            let end = h + v(-s * 0.039, -0.051, z);
            let flex = |t| {
                if hand == HandL {
                    between(hand, FingersL, t * 0.84)
                } else {
                    on(hand)
                }
            };
            b.sweep(5, 4, flex, |t| {
                (
                    arc(start, mid, end, t),
                    0.0114 - 0.0022 * t,
                    tint(hide, 1.04 - 0.13 * t),
                )
            });
        }
        b.seam(
            hand,
            [
                h + v(s * 0.029, -0.004, 0.026),
                h + v(0., -0.017, 0.065),
                h + v(-s * 0.042, -0.039, 0.04),
            ],
            0.019,
            tint(hide, 1.04),
        );
    }
}
