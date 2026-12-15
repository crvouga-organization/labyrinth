//! Broken translucent-looking curls are narrow ribbons with an open
//! centre. They lie on the existing river surface, without a second bed.
use super::*;

const LACE: u32 = 0xe4f3d7;
const MINT: u32 = 0xaadcd3;
const HAZE: u32 = 0x72bfb6;

/// +Z follows the local current after placement.
pub(super) fn wake(d: Drive, side: f32) -> Paint {
    let mut b = Paint::default();
    let mut dice = Dice(if side > 0. { 3031 } else { 3023 });
    for (i, width) in [(0, 0.048), (1, 0.022), (2, 0.012)] {
        let start = 0.031 * i as f32;
        let offset = [0., 0.046, 0.112][i];
        let mut last = None;
        for j in 0..=24 {
            let t = j as f32 / 24.;
            let angle = 2.79 * t - 0.27;
            let x = side * (angle.sin() * (d.half_span + offset) + start);
            let z = (1. - angle.cos()) * (0.171 + offset) + 0.014 * (angle * 5.).sin() + start;
            let q = v(x, 0.009 + 0.008 * (t * std::f32::consts::PI).sin(), z);
            let normal = v(side * angle.sin(), 0., -angle.cos());
            let w = width * (1. - (2. * t - 1.).abs()) * dice.between(0.33, 1.21);
            if let Some((a, r)) = last {
                if dice.r() > (0.29 * i as f32 + 0.03) {
                    b.face(&[a, a + r, q + normal * w, q], &[MINT, LACE, MINT, HAZE], Y);
                }
            }
            last = Some((q, normal * w));
        }
    }
    b
}

/// A few connected filaments and beads peel off each board. Their parent
/// moves with the free trajectory after detachment from the raised lip.
pub(super) fn drops(d: Drive, group: usize) -> Paint {
    let mut b = Paint::default();
    let mut dice = Dice(1409 + 53 * group as u64);
    for j in 0..9 {
        let u = (j as f32 + dice.r()) / 9.;
        let x = d.half_span * (u * 2. - 1.);
        let h = dice.between(0.019, 0.073);
        let w = h * dice.between(0.11, 0.28);
        let q = v(x, -dice.between(0., 0.031), dice.between(-0.018, 0.018));
        let top = q + Y * h * 0.57;
        let tail = q - Y * h * 0.43;
        let edge = [q - X * w, q - Z * w, q + X * w, q + Z * w];
        for i in 0..4 {
            let a = edge[i];
            let c = edge[(i + 1) % 4];
            let n = a + c - q * 2.;
            b.face(&[top, a, c], &[MINT, LACE, MINT], n);
            b.face(&[tail, a, c], &[HAZE, MINT, LACE], n);
        }
    }
    b
}
