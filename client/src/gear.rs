//! Held and resting fruit are instances of the same mesh. The cuff and fingers are separate bands.
use super::*;
pub(super) fn apple(b: &mut Paint) {
    let fruit = 0xe6361c;
    for s in [-1., 1.] {
        b.oval(
            v(s * 0.036, 0.005, 0.),
            v(0.096, 0.113, 0.113),
            if s > 0. { fruit } else { 0xc41c20 },
            10,
        );
    }
    b.spar(Y * 0.054, Y * 0.18 - X * 0.035, 0.016, 0.009, DARK, 7);
    let a = Y * 0.141 - X * 0.024;
    b.face(
        &[
            a,
            a + v(-0.054, 0.056, 0.043),
            a + v(-0.14, 0.041, 0.02),
            a + v(-0.059, -0.004, -0.035),
        ],
        &[LEAF, 0x87ae37, 0xa9c34c, 0x59782b],
        Y,
    );
    for i in 0..5 {
        let x = 0.044 + i as f32 * 0.008;
        b.oval(
            v(x, 0.06 - i as f32 * 0.008, -0.09 - i as f32 * 0.002),
            Vec3::splat(0.005),
            0xfbb978,
            4,
        );
    }
}
pub(super) fn grip(fruit: bool) -> Paint {
    let mut b = Paint::default();
    if fruit {
        apple(&mut b);
    }
    let leather = 0x854531;
    let hide = 0xc5814b;
    let wrist = v(0.088, -0.166, -0.055);
    b.spar(v(0.29, -0.45, -0.32), wrist, 0.104, 0.072, BLUE, 10);
    for (i, c) in [JADE, GOLD, JADE].into_iter().enumerate() {
        let u = v(0.38, -0.65, -0.57);
        let q = wrist + u * i as f32 * 0.023;
        b.spar(q, q + u * 0.024, 0.082, 0.082, c, 10);
    }
    b.oval(
        wrist + v(-0.036, 0.045, 0.021),
        v(0.096, 0.057, 0.094),
        leather,
        9,
    );
    for i in 0..4 {
        let a = i as f32 * 0.039 - 0.048;
        let joint = v(a, -0.11, 0.095);
        b.spar(v(a, -0.13, -0.014), joint, 0.024, 0.019, hide, 7);
        b.spar(
            joint,
            joint + v(-0.018, 0.063 - i as f32 * 0.008, 0.016),
            0.02,
            0.015,
            hide,
            7,
        );
    }
    b.spar(wrist, v(0.082, -0.044, -0.102), 0.04, 0.028, hide, 9);
    b.oval(v(0.066, -0.027, -0.105), v(0.034, 0.045, 0.028), hide, 7);
    b
}
