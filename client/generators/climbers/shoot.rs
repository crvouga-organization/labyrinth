//! Grow a connected fan against a vertical support. Lateral shoots seek
//! light, overshoot the last firm joint, then trail under their own weight.
//! The two meshes visit the same stems, nodes and flowering spurs.
use lab_paint::{Dice, Paint, Vec3, X, Y, Z, bedding::climbers::*, tint, v};

struct Family {
    shade: u32,
    mature: u32,
    tip: u32,
    bloom: Option<(u32, u32)>,
    drop: f32,
}
const FAMILIES: [Family; KINDS] = [
    // Persistent shade favours broad, waxy leaves. Light green new wood.
    Family {
        shade: 0x163e38,
        mature: 0x438250,
        tip: 0xc0cb5b,
        bloom: None,
        drop: 0.64,
    },
    // Flowering curtains above moist, brighter ground.
    Family {
        shade: 0x194338,
        mature: 0x5c9446,
        tip: 0xcbe574,
        bloom: Some((0x8966b9, 0xffdcfd)),
        drop: 1.28,
    },
    // The most exposed, well drained stones have copper-tipped brambles.
    Family {
        shade: 0x553923,
        mature: 0xb5472d,
        tip: 0xffb23c,
        bloom: Some((0xe5842c, 0xffed8b)),
        drop: 0.38,
    },
];

fn mix(x: u32, y: u32, t: f32) -> u32 {
    let channel = |i: u32| {
        let a = ((x >> i) & 255) as f32;
        let b = ((y >> i) & 255) as f32;
        (a + t.clamp(0., 1.) * (b - a)).round() as u32
    };
    channel(16) << 16 | channel(8) << 8 | channel(0)
}

fn strip(b: &mut Paint, a: Vec3, c: Vec3, r0: f32, r1: f32, base: u32, end: u32) {
    let cross = Z.cross(c - a).normalize();
    b.face(
        &[
            a - cross * r0,
            a + cross * r0,
            c + cross * r1,
            c - cross * r1,
        ],
        &[base, base, end, end],
        Z,
    );
}

// A small crease separates the two halves. The brighter tip can flutter
// while the petiole stays fixed to the wood.
fn leaf(b: &mut Paint, root: Vec3, delta: Vec3, color: u32, light: u32, width: f32, flex: f32) {
    let side = Z.cross(delta).normalize() * width;
    let mid = root + delta * 0.42 + Z * 0.019;
    let tip = root + delta;
    let ink = tint(color, 0.58);
    let start = b.len();
    for sign in [-1., 1.] {
        let shoulder = root + side * sign + delta * 0.32;
        let edge = tip.lerp(shoulder, 0.47) + side * sign * 0.24;
        let wash = tint(color, 1. + 0.13 * sign);
        b.face(
            &[mid, root, shoulder, edge, tip],
            &[color, ink, wash, wash, light],
            Z,
        );
        let n = (Y * 0.63 + Z + side.normalize() * sign * 0.47 + delta * 1.2).normalize();
        b.normals_from(b.len() - 5, |_| n);
    }
    for (i, rgba) in b.colors[start..].iter_mut().enumerate() {
        rgba[3] = 1. - flex * [0.38, 0., 0.28, 0.67, 1.][i % 5];
    }
}

fn flowers(d: &mut Dice, model: &mut Model, root: Vec3, drop: f32, colors: (u32, u32)) {
    let [fine, far] = model;
    let (dark, pale) = colors;
    let bottom = root - Y * drop + X * d.between(-0.11, 0.11) + Z * 0.045;
    let length = bottom - root;
    let middle = root + length * 0.36;
    let hue = mix(dark, pale, 0.51);
    strip(far, root, middle, 0.023, 0.102, dark, hue);
    strip(far, middle, bottom, 0.102, 0.012, hue, pale);
    strip(fine, root, bottom, 0.018, 0.006, dark, hue);
    let petals = (drop * 16.).ceil() as usize + 3;
    for i in 0..petals {
        let m = i as f32 / petals as f32;
        let x = if i % 2 == 0 { -1. } else { 1. };
        let origin = root + length * m;
        let w = (1. - 0.72 * m) * d.between(0.067, 0.102);
        let end = origin + v(x * w, -0.12 + 0.05 * m, d.between(0.025, 0.050));
        let lip = origin.lerp(end, 0.62);
        let hue = tint(mix(dark, pale, m), d.between(0.87, 1.08));
        let initial = fine.len();
        fine.face(
            &[origin, lip - X * w * 0.64, end, lip + X * w * 0.64],
            &[dark, hue, pale, hue],
            Z,
        );
        fine.normals_from(initial, |_| v(x * 0.37, 0.4, 0.87));
        fine.colors[initial + 2][3] = 0.95;
    }
}

fn grow(
    d: &mut Dice,
    model: &mut Model,
    origin: Vec3,
    end: Vec3,
    drop: f32,
    family: &Family,
    flower: bool,
) -> Vec3 {
    let reach = end - origin;
    let steps = 10;
    let spur = d.between(0.48, 0.84);
    let mut last = origin;
    let mut fork = origin;
    let phase = d.between(0., 6.);
    let kink = d.between(0.08, 0.23);
    let mut far = (origin, 0.05, family.shade);
    for j in 1..=steps {
        let t = j as f32 / steps as f32;
        let tip = origin
            + reach * t
            + v(
                kink * (phase + t * 8.).sin() * (t * 4.).min(1.),
                (0.66 * reach.x.abs() + 0.18) * t * (1. - t) - drop * t.powi(3),
                0.031 * t + 0.01 * (6. * t + phase).sin(),
            );
        if j == 4 {
            fork = tip;
        }
        let wood = mix(0x533927, family.shade, t);
        let near = &mut model[0];
        strip(
            near,
            last,
            tip,
            0.023 - 0.014 * t,
            0.019 - 0.012 * t,
            wood,
            family.shade,
        );
        let along = (tip - last).normalize();
        let outer = Z.cross(along).normalize();
        let size = 0.24 + 0.13 * (std::f32::consts::PI * t).sin();
        let color = mix(family.shade, family.mature, t * 1.5);
        let light = mix(family.mature, family.tip, t.powi(2));
        for side in [-1., 1.] {
            let at = last.lerp(tip, if side < 0. { 0.18 } else { 0.78 });
            let span = size * d.between(0.69, 1.14);
            let delta =
                (outer * side + along * d.between(0.28, 1.32) - Y * 0.24).normalize() * span;
            // As stems lift clear of the support the leaf folds flatter.
            // Keep the last few centimetres free for a gust at the loose tip.
            let depth = d.between(0.043, 0.102).min(0.184 - at.z);
            let dir = v(delta.x, delta.y, depth);
            leaf(
                near,
                at,
                dir,
                tint(color, d.between(0.87, 1.15)),
                light,
                span * d.between(0.32, 0.57),
                0.06 + t * 0.11,
            );
        }
        if j % 2 == 0 {
            let width = if j == steps { 0.025 } else { size * 0.66 };
            let shade = mix(color, light, 0.38);
            strip(&mut model[1], far.0, tip, far.1, width, far.2, shade);
            let n = model[1].len();
            model[1].normals_from(n - 4, |_| v(0., 0.6, 0.8));
            far = (tip, width, shade);
        }
        if flower
            && j == (spur * steps as f32).round() as usize
            && let Some(colors) = family.bloom
        {
            let length = family.drop * d.between(0.44, 0.8);
            flowers(d, model, tip, length.min((tip.y * 0.75).max(0.18)), colors);
        }
        last = tip;
    }
    fork
}

pub(super) fn model(id: usize) -> Model {
    let family = &FAMILIES[id / FORMS];
    let mut d = Dice(wire::stream(0x73686f6f74, id as u64));
    let mut m: Model = Default::default();
    let lean = d.between(-0.82, 0.82);
    let angle = d.between(0., 6.);
    let mut last = v(0., -0.09, 0.);
    // The leading stem follows the support. Only a few buds get enough
    // light to form leaders. Each forks again at an actual leaf node.
    let buds = [
        d.between(2., 5.) as usize,
        d.between(5., 9.) as usize,
        d.between(9., 13.) as usize,
        14,
    ];
    let mut side = if d.r() < 0.5 { 1. } else { -1. };
    for i in 1..=14 {
        let t = (i as f32 + d.between(-0.34, 0.34)).min(14.) / 14.;
        let tip = v(
            lean * t + (angle + t * 9.).sin() * 0.27,
            4.15 * t,
            0.042 + 0.009 * (6. * t).sin(),
        );
        for b in &mut m {
            strip(
                b,
                last,
                tip,
                0.047 - t * 0.033,
                0.043 - t * 0.033,
                0x372b21,
                0x68432f,
            );
        }
        last = tip;
        if !buds.contains(&i) {
            continue;
        }
        let reach = d.between(1.20, 2.40) * (0.35 + 0.65 * (t * 2.6).sin());
        let climb = d.between(0.04, 1.55).min(4.68 - tip.y);
        let end = tip + X * side * reach + Y * climb;
        let trail = family.drop * d.between(0.58, 1.14);
        let flower = t > 0.3 && d.r() > 0.17;
        let bud = grow(
            &mut d,
            &mut m,
            tip,
            end,
            trail.min(tip.y * 0.74),
            family,
            flower,
        );
        let sign = if bud.x * side > 0.68 || d.r() < 0.55 {
            -side
        } else {
            side
        };
        let target = v(
            (bud.x + sign * d.between(0.72, 2.03)).clamp(-2.67, 2.67),
            (bud.y + d.between(-0.62, 1.32)).clamp(0.88, 4.68),
            bud.z,
        );
        let trail = family.drop * d.between(0.46, 1.29);
        grow(
            &mut d,
            &mut m,
            bud,
            target,
            trail.min(target.y * 0.66),
            family,
            bud.y > 1.3,
        );
        if d.r() > 0.2 {
            side = -side;
        }
    }
    m
}
