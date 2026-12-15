use super::*;

// Stations of a broad-beamed fishing cutter, measured at the deck. The
// gunwale rises where the hull narrows. The bow opens directly onto the pier.
fn breadth(t: f32) -> f32 {
    HALF.x * (1. - 0.215 * t.abs().powi(4) - 0.055 * t)
}
fn station(t: f32, side: f32, level: f32) -> Vec3 {
    let sheer = 0.26 + 0.27 * t * t + 0.11 * t;
    v(
        side * (breadth(t) - 0.46 * (1. - level).powi(2)),
        -1.47 + (sheer + 1.47) * level,
        t * (HALF.z - 0.38 * (1. - level)),
    )
}
pub(super) fn cutter(b: &mut Paint, d: &mut Dice) {
    b.block(-Y * 0.14, v(2.75, 0.23, 8.99), PITCH);
    for side in [-1., 1.] {
        for j in 0..18 {
            let lo = j as f32 / 9. - 1.;
            let hi = (j + 1) as f32 / 9. - 1.;
            let hull = |t: f32, h: f32| station(t, side, h);
            for (a, z, c) in [
                (0., 0.31, 0x572e24),
                (0.31, 0.41, 0x914126),
                (0.41, 0.68, BOTTLE),
                (0.68, 0.76, IVORY),
                (0.76, 0.93, BLUE),
                (0.93, 0.96, GOLD),
                (0.96, 1., RED),
            ] {
                let color = tint(c, d.between(0.90, 1.06));
                b.face(
                    &[hull(lo, a), hull(lo, z), hull(hi, z), hull(hi, a)],
                    &[tint(color, 0.79), color, color, tint(color, 0.84)],
                    X * side,
                );
            }
            let a = hull(lo, 1.);
            let z = hull(hi, 1.);
            let shift = -X * side * 0.095;
            b.face(
                &[
                    a + shift,
                    z + shift,
                    v(z.x + shift.x, -0.1, z.z),
                    v(a.x + shift.x, -0.1, a.z),
                ],
                &[BOTTLE, JADE, PITCH, PITCH],
                -X * side,
            );
            b.beam(a + shift * 0.5, z + shift * 0.5, 0.155, 0xaf6740);
            b.beam(
                a + shift - Y * 0.014,
                z + shift - Y * 0.014,
                0.045,
                0xf4ce76,
            );
            if j % 2 == 0 {
                let foot = v(a.x + shift.x * 1.5, 0., a.z);
                b.beam(foot, a + shift * 1.6, 0.13, WOOD);
                b.oval(a + shift * 1.6 + Y * 0.018, Vec3::splat(0.045), GOLD, 6);
            }
        }
        for z in [-3.52, 0.4, 3.39] {
            let foot = X * side * (breadth(z / HALF.z) - 0.26) + Z * z;
            b.spar(foot, foot + Y * 0.91, 0.087, 0.091, PITCH, 8);
            for h in [0.49, 0.68, 0.73, 0.875] {
                b.spar(
                    foot + Y * h,
                    foot + Y * (h + 0.043),
                    0.101,
                    0.101,
                    if h < 0.8 { LINE } else { GOLD },
                    8,
                );
            }
            if z < 3. {
                let next = if z < 0. { 0.4 } else { 3.39 };
                line(
                    b,
                    foot + Y * 0.74,
                    v(side * (breadth(next / HALF.z) - 0.26), 0.74, next),
                    0.26,
                    0.033,
                    LINE,
                );
            }
        }
    }
    // Sawn planks carry a darker, hand-cut seam along one edge.
    for i in 0..36 {
        let z = -HALF.z + i as f32 * 0.25;
        let a = breadth(z / HALF.z) - 0.054;
        let c = d.pick(&[0xb47a53, 0xbd8154, 0xa86946, 0xb57443, 0xb77a4e]);
        b.block(v(0., -0.019, z + 0.125), v(2. * a, 0.038, 0.242), c);
        for s in [-1., 1.] {
            let p = v(s * (a - 0.27), 0.001, z + 0.17);
            b.face(
                &[p - X * 0.014, p + Z * 0.018, p + X * 0.014, p - Z * 0.018],
                &[PITCH],
                Y,
            );
            let p = v(d.between(-1., 1.), 0.001, z + 0.04);
            b.face(
                &[p - X * 0.49, p + Z * 0.02, p + X * 0.37],
                &[c, tint(c, 0.64), c],
                Y,
            );
        }
    }
    // Stern mast and a furled lateen. Keep rigging out of the main approach.
    let mast = v(-1.12, 0., -3.15);
    b.spar(mast, mast + Y * 6.1, 0.158, 0.065, WOOD, 10);
    for h in [0.38, 1.1, 2.47, 5.61] {
        b.spar(mast + Y * h, mast + Y * (h + 0.14), 0.172, 0.16, BRONZE, 10);
    }
    let yard = mast + Y * 2.2 - Z * 0.14;
    b.spar(yard - X * 0.52, yard + X * 2.81, 0.087, 0.062, BOTTLE, 8);
    for i in 0..12 {
        let a = yard + X * (i as f32 * 0.25 - 0.32) + Y * (0.21 + 0.04 * (i as f32).cos());
        b.oval(
            a,
            v(0.24, 0.204, 0.183),
            if i % 5 == 0 { RED } else { IVORY },
            9,
        );
    }
    for a in [-0.24, 0.37, 1.07, 1.83, 2.28] {
        let q = yard + X * a;
        b.beam(
            q - Y * 0.09 - Z * 0.126,
            q + Y * 0.36 - Z * 0.135,
            0.048,
            LINE,
        );
    }
    for end in [
        v(1.65, 0.58, -2.58),
        v(-1.88, 0.48, 2.94),
        v(-1.5, 0.4, -4.15),
    ] {
        line(b, mast + Y * 5.94, end, 0.14, 0.031, LINE);
    }
    b.block(v(0., -0.44, -4.428), v(3.16, 1.64, 0.135), BOTTLE);
    b.block(v(0., 0.39, -4.428), v(3.31, 0.092, 0.2), BRONZE);
    b.block(v(0., -0.69, 4.416), v(2.83, 1.35, 0.12), BOTTLE);
    // Negative space in the bow matches the Tideglass.
    let hub = X * SOCKET.x + Z * SOCKET.z;
    b.profile(
        hub,
        &[
            (0., 0.465, PITCH),
            (0.045, 0.47, GOLD),
            (0.074, 0.45, BRONZE),
            (0.094, 0.39, BOTTLE),
            (LIP, 0.363, BOTTLE),
        ],
        24,
    );
    b.band(hub + Y * (LIP + 0.003), X, -Z, 0.24, 0.265, 0., TAU, GOLD);
    for i in 0..6 {
        let u = radial(TAU * i as f32 / 6.);
        let toe = hub + u * 0.411;
        let jaw = toe + Y * 0.287 - u * 0.038;
        b.beam(toe, jaw, 0.084, BOTTLE);
        b.beam(toe + Y * 0.055 + u * 0.04, jaw + u * 0.042, 0.032, GOLD);
        b.oval(jaw, Vec3::splat(0.062), GOLD, 8);
        let p = hub + Y * (LIP + 0.004);
        b.face(
            &[
                p + u * 0.05,
                p + u * 0.17 + u.cross(Y) * 0.037,
                p + u * 0.23,
                p + u * 0.17 - u.cross(Y) * 0.037,
            ],
            &[BRONZE, GOLD, IVORY, GOLD],
            Y,
        );
    }
}
