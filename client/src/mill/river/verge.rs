//! Short bank strokes. Use the existing Poly Haven CC0 Mossy Rock and
//! Cliff Side glazes (family 1, hashes in generators/glazes/sources.json).
//! Blade roots use the same fixed-to-flexible wind weights as wild/grass.
use super::Edge;
use lab_paint::{Dice, Paint, Vec3, X, Y, Z, tint, v};
use wire::{P, p, region};

fn ground(seed: u64, q: P) -> Vec3 {
    v(q.x, region::height(seed, q.x, q.z), q.z)
}

fn horizontal(q: P) -> Vec3 {
    v(q.x, 0., q.z)
}

/// A small fan of water-worn facets. Each skirt enters the actual bank,
/// even across a change of triangle. Limit relief to 11 cm above support.
pub(super) fn shingle(b: &mut Paint, seed: u64, edge: &Edge, dice: &mut Dice, scour: f32) {
    let along = p(-edge.dry.z, edge.dry.x);
    let along = if along.dot(edge.current) < 0. {
        along * -1.
    } else {
        along
    };
    let size = dice.between(0.15, 0.21) + 0.07 * scour;
    let color = dice.pick(&[0x938b79, 0x827c6d, 0x737974, 0x9c896f, 0x69716f]);
    b.surface(1);
    // A downstream tail of finer gravel, with more exposed on the
    // upstream side where the current cuts into the bank.
    for side in [0., 1., -1.] {
        if side < 0. && dice.r() > 0.38 + 0.59 * scour {
            continue;
        }
        let (q, radius) = if side == 0. {
            (edge.at + edge.dry * dice.between(-0.04, 0.08), size)
        } else {
            (
                edge.at
                    + along * (side * size * dice.between(0.93, 1.32))
                    + edge.dry * dice.between(-0.09, 0.13 + 0.31 * scour),
                size * dice.between(0.30, 0.59),
            )
        };
        let axis = (along + edge.dry * dice.between(-0.57, 0.57)).unit();
        let across = p(-axis.z, axis.x) * dice.between(0.51, 0.82);
        let cap = ground(seed, q).y + radius * dice.between(0.33, 0.54);
        let top = tint(color, dice.between(0.94, 1.21));
        let first = b.len() as u32;
        for i in 0..6 {
            let angle = (i as f32 + dice.between(-0.13, 0.13)) * std::f32::consts::FRAC_PI_3;
            let spoke = axis * angle.cos() + across * angle.sin();
            let ray = spoke * (radius * dice.between(0.83, 1.10));
            let rim = ground(seed, q + ray) - Y * 0.018;
            let mut shoulder = ground(seed, q + ray * 0.64);
            shoulder.y = cap.clamp(shoulder.y + 0.014, shoulder.y + 0.11);
            let out = horizontal(spoke);
            let wet = (1. - (shoulder.y - edge.stage) * 4.2).clamp(0., 1.);
            b.exposure(0.39, 0.97, 0.);
            b.point(rim, (Y * 0.39 + out).normalize(), tint(color, 0.71));
            b.exposure(0.04, 0.69 * wet, scour);
            let normal = Y + out * 0.37 - horizontal(edge.dry) * (edge.slope * 0.51);
            b.point(shoulder, normal.normalize(), top);
        }
        for i in 0..6 {
            let a = first + 2 * i;
            let c = first + 2 * ((i + 1) % 6);
            b.indices.extend([a, c, c + 1, a, c + 1, a + 1]);
            if (1..5).contains(&i) {
                b.indices.extend([first + 1, a + 1, c + 1]);
            }
        }
    }
}

pub(super) fn sedges(b: &mut Paint, seed: u64, edge: &Edge, dice: &mut Dice, vigour: f32) {
    // The same wet band spreads farther across a gently sloping shelf.
    let reach = 0.18 / edge.slope.max(0.5);
    let root = edge.at + edge.dry * dice.between(0.055, reach);
    let height = 0.17 + 0.43 * vigour;
    let green = dice.pick(&[0x67823c, 0x577f45, 0x788c40, 0x558052]);
    let spike = dice.r() < vigour * 0.62;
    b.surface(0);
    for i in 0..(6. + 5. * vigour).round() as usize {
        let angle = i as f32 * 2.4 + dice.between(-0.38, 0.38);
        let radial = p(angle.cos(), angle.sin());
        let spread = dice.r();
        let base = root + radial * (0.016 + 0.06 * spread);
        let fan = p(-radial.z, radial.x) * dice.between(0.014, 0.029);
        let foot = ground(seed, base) - Y * 0.021;
        let h = height * (1. - spread * 0.52);
        let bend =
            horizontal(radial * (0.065 + 0.2 * spread) - edge.dry * 0.052) * (height / 0.4).min(1.);
        let mid = foot + Y * (h * 0.78) + bend * 0.32;
        let mut tip = foot + Y * h + bend;
        // A spreading leaf can cross a steeper triangle than its root.
        // Leave some room for the shared gust to bow it towards the bank.
        tip.y = tip
            .y
            .max(region::height(seed, tip.x, tip.z) + 0.015 + 0.14 * h);
        let normal = (Y + horizontal(radial) * 0.56).normalize();
        let first = b.len() as u32;
        let mut point = |q, pigment, flex| {
            b.point(q, normal, pigment);
            b.colors.last_mut().unwrap()[3] = 1. - flex;
        };
        for side in [0.63, -0.63] {
            point(ground(seed, base + fan * side) - Y * 0.018, 0x334736, 0.);
        }
        point(mid - horizontal(fan), green, 0.16 * h);
        point(mid + horizontal(fan), tint(green, 1.13), 0.16 * h);
        point(tip, dice.pick(&[0xc3bd62, 0x97b858, 0xb4c66d]), 0.56 * h);
        b.indices
            .extend([0, 1, 2, 0, 2, 3, 3, 2, 4].map(|i| first + i));
    }
    if spike {
        let foot = ground(seed, root) - Y * 0.024;
        let neck = foot + Y * height - horizontal(edge.dry) * 0.079;
        let tip = neck + Y * 0.12 - horizontal(edge.dry) * 0.024;
        for axis in [X, Z] {
            let start = b.len();
            let stem = axis * 0.007;
            let head = axis * 0.021;
            b.face(
                &[foot - stem, foot + stem, neck + stem, neck - stem],
                &[0x53632e, 0x718539, 0xb49c4b, 0xb49c4b],
                Y,
            );
            b.face(
                &[neck - head, neck + head, tip + stem, tip - stem],
                &[0x6f4129, 0x885330, 0xc18d48, 0xb27c3d],
                Y,
            );
            b.breeze_from(start + 2, height * 0.45);
            b.breeze_from(start + 6, height * 0.58);
            b.normals_from(start, |_| Y + axis * 0.43);
        }
    }
}
