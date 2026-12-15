use super::*;

// A torn fan and two trailing shoots in the lee of the broken coping.
// Rigid, opaque leaves: no cards, alpha test or separate foliage pass.
pub(super) fn hang(mesh: &mut Vec<Face>, d: &mut Dice, length: f32, root: (f32, i8, f32)) {
    let (x, side, rise) = root;
    let threshold = d.between(51., 230.) as u8;
    let span = (2. / length).min((1. - x.abs()) / 0.7);
    let shoot = |u: f32, z, y, color| corner(x + u * span, side, z, y, 0., color);
    let mut leaf = |a, b, c| mesh.push((3 * side, 0, 0, threshold, [a, b, c, c]));
    let root = corner(x, side, 0., 255, rise, 0x656632);
    for hand in [-1., 1.] {
        let step = if hand < 0. {
            d.between(16., 30.)
        } else {
            d.between(8., 20.)
        };
        let mut previous = (root, root);
        let mut u = hand * d.between(0.05, 0.17);
        let leaves = if hand < 0. { 5 } else { 4 };
        for j in 0..leaves {
            let h = 249 - (j as f32 * step) as u8;
            let light = d.pick(&[0x737d3e, 0x949345, 0x5f7137, 0x87894c]);
            let base = shoot(u, 0.024, h, 0x34422b);
            let spread = 1. - j as f32 * 0.11;
            let fork = shoot(u - hand * 0.14 * spread, 0.027, h - 3, 0x404a2b);
            leaf(previous.0, base, fork);
            if j > 0 {
                leaf(previous.0, fork, previous.1);
            }
            let sign = if j % 2 == 0 { hand } else { -hand };
            let spread = d.between(0.18, 0.32) * sign * spread;
            let a = shoot(u + spread, d.between(0.044, 0.077), h + 3, light);
            let tip = shoot(u + spread * 0.83, d.between(0.07, 0.124), h - 19, 0x465632);
            let b = shoot(u - spread * 0.27, 0.049, h - 8, 0x536131);
            leaf(base, a, tip);
            leaf(base, tip, b);
            u = (u + hand * d.between(-0.053, 0.102)).clamp(-0.4, 0.4);
            previous = (base, fork);
        }
    }
}
