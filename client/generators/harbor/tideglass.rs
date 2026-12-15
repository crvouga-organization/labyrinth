use super::*;

// Openwork reliquary. The old brass tide cage protects a deep-water pearl.
// Mirror the crown in its foot with a third-turn offset between the two.
pub(super) fn carve(b: &mut Paint) {
    let q = Y * HALF_HEIGHT;
    b.profile(
        Vec3::ZERO,
        &[
            (0., 0.177, BRONZE),
            (0.023, 0.207, GOLD),
            (0.043, 0.204, BOTTLE),
            (0.069, 0.158, GOLD),
            (0.092, 0.18, BRONZE),
            (0.134, 0.115, BRONZE),
        ],
        18,
    );
    b.oval(q, v(0.192, 0.218, 0.192), 0x0ca5a4, 18);
    for level in [-1., 1.] {
        let rim = q + Y * (level * 0.154);
        ring(b, rim, X, Z, 0.202, 0.022, 24, GOLD);
        for j in 0..6 {
            let a = TAU * j as f32 / 6.;
            let u = radial(a);
            let w = u.cross(Y);
            let shell = |t: f32| {
                let r = 0.124 + 0.146 * (t * PI * 0.6).sin();
                q + Y * level * (0.25 - 0.25 * t) + u * r + w * (0.055 * (t * PI).sin() * level)
            };
            let mut foot = shell(0.);
            for k in 1..=6 {
                let next = shell(k as f32 / 6.);
                b.beam(foot, next, 0.029, if k < 3 { BRONZE } else { GOLD });
                foot = next;
            }
            let seat = q + u * 0.269;
            if level > 0. {
                b.oval(seat, v(0.039, 0.053, 0.039), GOLD, 7);
                b.oval(seat + u * 0.024, v(0.017, 0.032, 0.017), 0xa8202c, 7);
            }
            let tip = q + Y * level * 0.224;
            let gap = radial(a + PI / 6.);
            b.face(
                &[
                    tip + gap * 0.14 - w * 0.042,
                    tip + gap * 0.14 + w * 0.042,
                    tip + gap * 0.241 - Y * level * 0.142,
                ],
                &[COPPER, IVORY, GOLD],
                gap,
            );
        }
    }
    b.profile(
        q,
        &[
            (0.19, 0.103, BOTTLE),
            (0.212, 0.16, GOLD),
            (0.237, 0.141, BRONZE),
            (0.25, 0.082, IVORY),
            (0.277, 0.055, GOLD),
            (0.307, 0.05, BRONZE),
            (0.326, 0.012, GOLD),
        ],
        16,
    );
    for j in 0..6 {
        let u = radial(TAU * j as f32 / 6. + 0.18);
        b.oval(
            q + u * 0.182 + Y * 0.047,
            v(0.014, 0.027, 0.014),
            0xb4fff4,
            6,
        );
    }
}

pub(super) fn clasps(b: &mut Paint) {
    for j in 0..6 {
        let u = radial(j as f32 * TAU / 6.);
        let toe = u * 0.38;
        let knuckle = u * 0.31 + Y * 0.18;
        b.beam(toe, knuckle, 0.057, BRONZE);
        b.beam(knuckle, u * 0.24 + Y * 0.23, 0.046, GOLD);
        b.oval(knuckle, Vec3::splat(0.04), GOLD, 7);
    }
}
