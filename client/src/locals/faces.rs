use super::*;

pub(super) fn head(b: &mut Paint, trade: Trade) {
    let (_, trim, skin, hair) = trade.palette();
    let jaw = match trade {
        Gardener => 0.119,
        Courier => 0.095,
        Potter => 0.108,
        Miller => 0.141,
    };
    let jaw_start = b.len();
    shell(
        b,
        Vec3::ZERO,
        &[
            (-0.162, jaw * 0.61, 0.107, tint(skin, 0.86)),
            (-0.124, jaw, 0.145, skin),
            (-0.067, 0.165, 0.177, skin),
            (0.048, 0.189, 0.18, skin),
            (0.119, 0.163, 0.15, skin),
            (0.17, 0.107, 0.095, hair),
        ],
    );
    // Carry reflected light across the cheek into the jaw without a hard
    // horizontal lighting seam through the mouth. Preserve the hair planes.
    b.normals_from(jaw_start, |q| (q - Y * 0.013) * v(0.95, 1.22, 1.));
    b.oval(
        v(0., 0.042, -0.067),
        v(0.203, 0.181, 0.168),
        tint(hair, 0.81),
        12,
    );
    for s in SIDES {
        let ear = v(s * 0.178, -0.031, -0.002);
        b.oval(ear, v(0.045, 0.054, 0.04), skin, 8);
        b.oval(
            ear + v(s * 0.013, 0., 0.026),
            v(0.021, 0.03, 0.015),
            tint(skin, 0.74),
            7,
        );
        if !matches!(trade, Miller) {
            let stud = ear + v(s * 0.012, -0.043, 0.028);
            b.oval(stud, Vec3::splat(0.017), GOLD, 7);
            if matches!(trade, Potter) {
                b.oval(stud - Y * 0.035, v(0.021, 0.032, 0.021), trim, 7);
            }
        }
        // Warm cheek planes, freckles, or laugh lines.
        let cheek = v(s * 0.114, -0.054, 0.134);
        let across = v(s * 0.033, 0., -0.02);
        b.face(
            &[
                cheek - across,
                cheek + Y * 0.014,
                cheek + across,
                cheek - Y * 0.018,
            ],
            &[skin, 0xd66950, skin, 0xd66950],
            Z,
        );
        if matches!(trade, Gardener | Courier) {
            for (x, y) in [(-0.022, 0.001), (-0.006, -0.011), (0.009, 0.)] {
                b.oval(
                    cheek + v(s * x, y, 0.004 - 0.56 * x),
                    Vec3::splat(0.0048),
                    tint(skin, 0.56),
                    5,
                );
            }
        } else {
            b.beam(
                cheek + Y * 0.014,
                cheek + across + Y * 0.005,
                0.007,
                tint(skin, 0.71),
            );
        }
    }
    let nose = match trade {
        Gardener => v(0.023, 0.017, 0.020),
        Courier => v(0.021, 0.018, 0.024),
        Potter => v(0.031, 0.034, 0.043),
        Miller => v(0.041, 0.033, 0.039),
    };
    let tip = v(0., -0.044, 0.171);
    let nose_start = b.len();
    b.oval(tip, nose, tint(skin, 0.94), 8);
    b.normals_from(nose_start, |q| (q - tip) / (nose * nose));
    match trade {
        Gardener => gardener(b, hair),
        Courier => courier(b, hair),
        Potter => potter(b, hair),
        Miller => miller(b, hair),
    }
}

fn gardener(b: &mut Paint, hair: u32) {
    for s in SIDES {
        let lock = v(s * 0.169, 0.069, 0.048);
        b.oval(lock, v(0.041, 0.088, 0.056), hair, 8);
        fold(
            b,
            lock + Y * 0.1,
            v(s * 0.169, 0.052, 0.112),
            v(s * 0.177, -0.014, 0.081),
            X * 0.021,
            Z * 0.029,
            0xa24a30,
        );
        // The two braids fall behind the ears, tied with copper-green bows.
        for j in 0..4 {
            let q = v(
                s * (0.172 + 0.008 * (j % 2) as f32),
                -0.035 - j as f32 * 0.052,
                -0.086,
            );
            b.oval(q, v(0.059, 0.058, 0.055) * (1. - 0.09 * j as f32), hair, 7);
        }
        let tie = v(s * 0.181, -0.22, -0.086);
        b.oval(tie, v(0.048, 0.024, 0.049), JADE, 7);
        b.spar(
            tie - Y * 0.012,
            tie + v(s * 0.049, -0.085, 0.),
            0.026,
            0.045,
            hair,
            6,
        );
        fold(
            b,
            v(-s * 0.014, 0.16, 0.097),
            v(s * 0.077, 0.113, 0.153),
            v(s * 0.159, 0.05, 0.107),
            v(0.015 * s, 0.038, 0.),
            Z * 0.044,
            hair,
        );
    }
    // Wide straw brim, turned edge, grosgrain band and a single poppy.
    shell(
        b,
        v(0., 0.027, -0.024),
        &[
            (0.112, 0.332, 0.285, 0xffc65d),
            (0.127, 0.341, 0.295, 0xffe299),
            (0.148, 0.245, 0.239, 0xd18a3a),
            (0.157, 0.223, 0.217, 0x227666),
            (0.202, 0.211, 0.207, 0xffc355),
            (0.268, 0.161, 0.152, 0xffdf8d),
            (0.286, 0.104, 0.107, 0xffdf8d),
        ],
    );
    let q = v(-0.174, 0.22, 0.12);
    for i in 0..6 {
        let (s, c) = (i as f32 * PI / 3.).sin_cos();
        let u = v(c, s, 0.);
        fold(
            b,
            q,
            q + u * 0.048,
            q + u * 0.09 + Z * 0.019,
            v(-s, c, 0.) * 0.032,
            Z * 0.031,
            0xf45131,
        );
    }
    b.oval(q + Z * 0.031, Vec3::splat(0.036), 0xffdc60, 8);
}

fn courier(b: &mut Paint, hair: u32) {
    let plum = 0x67405a;
    let tie = v(0.138, 0.18, -0.124);
    // Comb the hair diagonally into the knot. Break the hairline at the
    // temple and leave one loose curl behind the opposite ear.
    for (x, tip, shade) in [
        (-0.163, -0.178, hair),
        (-0.099, -0.162, plum),
        (-0.04, -0.133, 0x492e46),
        (0.02, -0.088, plum),
        (0.081, -0.009, hair),
        (0.138, 0.078, 0x573149),
    ] {
        let crown = v(x, 0.244 - x * x * 2.9, 0.071);
        fold(
            b,
            tie,
            crown,
            v(tip, 0.089 + tip * 0.26, 0.164 - tip * tip * 2.1),
            v(0.061, 0.015 - 2. * x * 0.061, -0.014),
            v(-0.009, 0.019, 0.052),
            shade,
        );
        fold(
            b,
            v(x, -0.083, -0.17 + 2.5 * x * x),
            v(x, 0.092 + x * 0.21, -0.239 + 2.6 * x * x),
            tie,
            v(0.042, -0.023, x * 0.15),
            v(0.018, 0.02, -0.018),
            shade,
        );
    }
    for s in SIDES {
        let side = v(s * 0.173, 0.072, 0.057);
        b.oval(side, v(0.043, 0.085, 0.069), hair, 7);
        fold(
            b,
            side + Y * 0.062,
            side + v(s * 0.013, -0.042, 0.044),
            v(s * 0.155, -0.061 + s * 0.017, 0.104),
            X * 0.022,
            Z * 0.017,
            plum,
        );
    }
    b.oval(tie, Vec3::splat(0.069), GOLD, 7);
    for (x, y, z, r) in [
        (0.058, 0.086, -0.039, 0.098),
        (0.108, 0.015, -0.106, 0.094),
        (0.065, -0.066, -0.146, 0.075),
        (0.119, -0.13, -0.161, 0.041),
    ] {
        let curl = tie + v(x, y, z);
        b.oval(curl, Vec3::splat(r), hair, 7);
        fold(
            b,
            curl + X * r,
            curl + Y * r,
            curl - X * r,
            Z * r * 0.68,
            Y * r * 0.11,
            plum,
        );
    }
    for x in [0.121, 0.157] {
        b.beam(v(x, 0.098, 0.152), v(x + 0.036, 0.145, 0.101), 0.017, GOLD);
    }
}

fn potter(b: &mut Paint, hair: u32) {
    let silver = 0xc4c3c7;
    b.oval(v(0., 0.117, -0.027), v(0.206, 0.122, 0.184), silver, 10);
    for s in SIDES {
        b.oval(v(s * 0.157, 0.079, 0.041), v(0.054, 0.105, 0.089), hair, 8);
        fold(
            b,
            v(0., 0.197, 0.085),
            v(s * 0.091, 0.134, 0.143),
            v(s * 0.178, 0.041, 0.096),
            v(s * 0.028, 0.04, 0.),
            Z * 0.038,
            hair,
        );
        let lens = v(s * 0.073, -0.016, 0.2);
        b.band(lens, X, Y, 0.054, 0.067, 0., TAU, DARK);
        b.band(lens + Z * 0.002, X, Y, 0.056, 0.064, 0., TAU, GOLD);
        b.beam(lens + X * s * 0.063, v(s * 0.19, 0.009, 0.012), 0.011, WOOD);
    }
    b.beam(v(-0.019, 0., 0.201), v(0.019, 0., 0.201), 0.011, GOLD);
    b.oval(v(0., 0.193, -0.101), v(0.112, 0.086, 0.116), JADE, 9);
    b.oval(v(0., 0.257, -0.123), v(0.138, 0.108, 0.126), hair, 11);
    let pin = v(0.212, 0.293, -0.126);
    b.spar(v(-0.179, 0.176, -0.121), pin, 0.006, 0.014, COPPER, 7);
    b.oval(pin, Vec3::splat(0.032), JADE, 8);
}

fn miller(b: &mut Paint, hair: u32) {
    // Square jaw with a split, curled moustache and flame-shaped beard.
    shell(
        b,
        Vec3::ZERO,
        &[
            (-0.234, 0.046, 0.082, tint(hair, 0.72)),
            (-0.197, 0.124, 0.144, hair),
            (-0.128, 0.168, 0.167, hair),
            (-0.073, 0.178, 0.156, hair),
        ],
    );
    for s in SIDES {
        b.oval(v(s * 0.16, 0.014, 0.048), v(0.034, 0.133, 0.054), hair, 8);
        let end = v(s * 0.165, -0.052, 0.139);
        fold(
            b,
            v(0., -0.082, 0.193),
            v(s * 0.077, -0.092, 0.186),
            end,
            Y * 0.031,
            Z * 0.04,
            0xc7582b,
        );
        fold(
            b,
            v(s * 0.109, -0.124, 0.128),
            v(s * 0.073, -0.171, 0.138),
            v(s * 0.013, -0.245, 0.081),
            v(0.041, -s * 0.015, 0.),
            Z * 0.028,
            0xa84326,
        );
    }
    shell(
        b,
        Vec3::ZERO,
        &[
            (0.088, 0.207, 0.2, 0x2b574c),
            (0.122, 0.216, 0.213, 0x81af8c),
            (0.152, 0.22, 0.213, LINEN),
            (0.188, 0.19, 0.196, LINEN),
        ],
    );
    b.oval(v(-0.061, 0.199, -0.045), v(0.241, 0.121, 0.23), LINEN, 10);
    b.oval(v(-0.211, 0.155, -0.034), v(0.101, 0.089, 0.157), LINEN, 8);
}

// A pair of painted almond-shaped lids. The whole assembly squashes about
// the eye line on a blink, leaving the dark upper lash visible.
pub(super) fn eyes(b: &mut Paint, trade: Trade, pupil: Option<f32>) {
    let (h, iris) = match trade {
        Gardener => (0.032, 0x238172),
        Courier => (0.030, 0xbd6325),
        Potter => (0.025, 0x516388),
        Miller => (0.026, 0x488379),
    };
    for s in SIDES {
        if pupil.is_some_and(|side| side != s) {
            continue;
        }
        // Contiguous rings curve around the cheek. In profile this keeps
        // highlights on the eyeball, with a dark, thicker line above.
        let pt = |x: f32, y: f32, z: f32| v(s * (0.073 + x), y, (0.16 - x * 0.54).min(0.174) + z);
        let rim = |dx: f32, dy: f32, w: f32, h: f32, z: f32| -> [Vec3; 12] {
            std::array::from_fn(|i| {
                let (sn, cs) = (i as f32 * TAU / 12.).sin_cos();
                let inset = if pupil.is_none() {
                    0.003 * cs - 0.40 * cs * cs * sn * h
                } else {
                    0.
                };
                pt(dx + cs * w, dy + sn * h + inset, z)
            })
        };
        // Split the existing iris from the whites. Keep each on its cheek
        // tangent so the glint follows a sideways glance, even mid-blink.
        let mut band = |outer: [Vec3; 12], inner: [Vec3; 12], c| {
            for i in 0..12 {
                let j = (i + 1) % 12;
                b.face(&[outer[i], outer[j], inner[j], inner[i]], &[c], Z);
            }
        };
        if pupil.is_some() {
            let edge = rim(0., 0.002, 0.026, h * 0.86, 0.007);
            let iris_ring = rim(0., 0.002, 0.022, h * 0.74, 0.008);
            let center = rim(0., 0.004, 0.014, h * 0.59, 0.009);
            band(edge, iris_ring, INK);
            band(iris_ring, center, iris);
            b.face(&center, &[INK], Z);
            b.face(
                &rim(0.008 * s, h * 0.39, 0.007, 0.007, 0.010),
                &[0xffffff],
                Z,
            );
            continue;
        }
        let lash = rim(0., 0.003, 0.047, h + 0.005, 0.002);
        let white = rim(0., 0., 0.043, h, 0.004);
        band(rim(0., 0.003, 0.049, h + 0.006, -0.012), lash, INK);
        band(lash, white, INK);
        for i in 0..12 {
            b.face(
                &[white[i], white[(i + 1) % 12], pt(0., 0., 0.005)],
                &[0xfff6dc],
                Z,
            );
        }
        if matches!(trade, Gardener | Courier) {
            b.face(
                &[
                    pt(0.018, h * 0.84, 0.004),
                    pt(0.062, h * 0.96, 0.006),
                    pt(0.042, 0.007, 0.006),
                ],
                &[INK],
                Z,
            );
        }
    }
}

pub(super) fn lids(b: &mut Paint) {
    for s in SIDES {
        let q = v(s * 0.074, -0.013, 0.163);
        b.beam(v(s * 0.031, 0., 0.175), q, 0.009, INK);
        b.beam(q, v(s * 0.119, 0., 0.139), 0.009, INK);
    }
}

pub(super) fn brows(b: &mut Paint, trade: Trade) {
    let hair = trade.palette().3;
    let thickness = if matches!(trade, Potter | Miller) {
        0.018
    } else {
        0.011
    };
    for s in SIDES {
        let slant = match trade {
            Gardener => 0.004,
            Courier => -0.008,
            Potter => 0.013,
            Miller => -0.009,
        };
        let y = if matches!(trade, Courier) {
            s * 0.01
        } else {
            0.
        };
        fold(
            b,
            v(s * 0.025, y + slant, 0.179),
            v(s * 0.074, y + 0.01, 0.163),
            v(s * 0.133, y - 0.011, 0.13),
            Y * thickness,
            Z * 0.014,
            hair,
        );
    }
}

pub(super) fn mouth(b: &mut Paint, trade: Trade) {
    let w = if matches!(trade, Potter) {
        0.036
    } else {
        0.047
    };
    b.face(
        &[
            v(-w, 0.011, -0.005),
            v(0., 0.005, 0.),
            v(w, 0.011, -0.005),
            v(w * 0.52, -0.01, 0.),
            v(0., -0.016, 0.003),
            v(-w * 0.52, -0.01, 0.),
        ],
        &[0x572031],
        Z,
    );
    b.face(
        &[
            v(-w * 0.46, -0.007, 0.004),
            Z * 0.004,
            v(w * 0.46, -0.007, 0.004),
            v(0., -0.013, 0.005),
        ],
        &[0xef7662],
        Z,
    );
}
