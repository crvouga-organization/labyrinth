//! Shape the orbital rim, cheeks, nose and chin on the same connected
//! surface. Blinks, travelling gaze, brows and lips have separate pivots.
use super::*;

const PROFILE: [(f32, f32, f32, f32); 22] = [
    // height, width, depth, forward offset
    (1.404, 0.012, 0.014, 0.063),
    (1.412, 0.041, 0.049, 0.062),
    (1.431, 0.069, 0.077, 0.047),
    (1.452, 0.089, 0.092, 0.036),
    (1.463, 0.095, 0.099, 0.032),
    (1.471, 0.099, 0.102, 0.029),
    (1.479, 0.104, 0.106, 0.026),
    (1.489, 0.11, 0.112, 0.019),
    (1.497, 0.116, 0.117, 0.015),
    (1.503, 0.119, 0.12, 0.012),
    (1.514, 0.123, 0.121, 0.009),
    (1.53, 0.126, 0.124, 0.004),
    (1.545, 0.128, 0.127, -0.001),
    (1.561, 0.128, 0.129, -0.002),
    (1.575, 0.129, 0.134, -0.003),
    (1.596, 0.131, 0.137, -0.007),
    (1.62, 0.131, 0.138, -0.013),
    (1.647, 0.121, 0.131, -0.02),
    (1.671, 0.106, 0.11, -0.021),
    (1.696, 0.075, 0.078, -0.019),
    (1.709, 0.039, 0.037, -0.019),
    (1.712, 0.005, 0.006, -0.019),
];

fn cheek(style: Cut, x: f32, y: f32) -> f32 {
    let field = |xc: f32, w: f32, h: f32, yc: f32| {
        let r = ((x.abs() - xc) / w).powi(2) + ((y - yc) / h).powi(2);
        (-r).exp()
    };
    let nose = (0.018 + 0.011 * style.age + (style.build - 1.) * 0.015)
        * field(0., 0.023, 0.019, 1.504)
        + 0.007 * field(0.016, 0.012, 0.009, 1.499);
    let bridge = 0.013 * field(0., 0.019, 0.045, 1.527);
    let cheekbone = 0.008 * field(0.071, 0.036, 0.024, 1.512);
    let socket = 0.005 * field(0.053, 0.026, 0.024, 1.546);
    nose + bridge + cheekbone - socket
}

fn width(style: Cut, w: f32, y: f32) -> f32 {
    let jaw = ((1.53 - y) / 0.094).clamp(0., 1.);
    w * (1.
        + (style.build - 1.) * (0.15 + 0.65 * jaw)
        + style.features.jaw * jaw
        + style.habitat.contour(jaw, y))
}

fn skin(style: Cut, x: f32, y: f32, offset: f32) -> Vec3 {
    let i = PROFILE
        .partition_point(|&(h, ..)| h < y)
        .clamp(1, PROFILE.len() - 1);
    let a = PROFILE[i - 1];
    let b = PROFILE[i];
    let t = ((y - a.0) / (b.0 - a.0)).clamp(0., 1.);
    let w = width(style, a.1 + (b.1 - a.1) * t, y);
    let c = (1. - (x / w).powi(2)).max(0.).sqrt();
    let z = a.3 + (b.3 - a.3) * t + c * (a.2 + (b.2 - a.2) * t) + cheek(style, x, y);
    v(x, y, head::front(style, x, y, w, z) + offset)
}

fn skull(b: &mut Block, s: Cut) {
    b.patch(32, PROFILE.len(), true, |u, row| {
        // Slightly more samples around the bridge of the nose and lids.
        let a = u * TAU - 0.53 * (u * TAU).sin();
        let (sin, cos) = a.sin_cos();
        let (y, w, d, z) = PROFILE[row];
        let radius = width(s, w, y);
        let x = radius * sin;
        let forward = cos.clamp(0., 1.);
        let front = forward.powi(2);
        let relief = cheek(s, x, y) * forward.mul_add(1.62, 0.).min(1.);
        let sunburn =
            (-(((x.abs() - 0.071) / 0.041).powi(2) + ((y - 1.509) / 0.023).powi(2))).exp();
        let orbit = (-(((x.abs() - 0.056) / 0.033).powi(2) + ((y - 1.553) / 0.019).powi(2))).exp();
        let tone = paint(s.hide, 0xd35138, sunburn * front * 0.48);
        let tone = paint(tone, 0x823f39, orbit * front * 0.34);
        let shade = 1.03
            - 0.31 * ((1.459 - y) / 0.055).clamp(0., 1.)
            - 0.19 * ((y - 1.563) / 0.073).clamp(0., 1.)
            - 0.062 * (1. - forward);
        let depth = z + d * cos + relief;
        let depth = if cos > 0. {
            head::front(s, x, y, radius, depth)
        } else {
            depth
        };
        (v(x, y, depth), tint(tone, shade), on(Head))
    });
}

pub(super) fn sculpt(b: &mut Block, s: Cut) {
    skull(b, s);
    let more_years = s.age > 0.5;
    for (side_index, side) in SIDE.into_iter().enumerate() {
        ancestry::pinna(b, s, side);
        let ear = v(side * 0.124, 1.517, -0.004);
        if !matches!(s.hair, Cap::Beard | Cap::Hood | Cap::Watch) {
            b.bead(
                Head,
                ear + v(side * 0.009, -0.036, 0.014),
                Vec3::splat(0.01),
                BRASS,
                6,
            );
            b.bead(
                Head,
                ear + v(side * 0.01, -0.056, 0.015),
                v(0.008, 0.016, 0.009),
                s.facing,
                6,
            );
        }
        let at = |x: f32, y: f32, d: f32| skin(s, x * side, y, d);
        if matches!(s.habitat, Habitat::Crag) {
            // A shadowed underside and a narrow sunlit bevel meet above
            // the moving brow. Taper both ends back into the forehead.
            b.patch(5, 3, false, |u, row| {
                let t = if side > 0. { u } else { 1. - u };
                let x = 0.017 + t * 0.099;
                let y = 1.588 + 0.012 * t + [0., 0.008, 0.024][row];
                let lift = [0., 0.013, 0.020, 0.016, 0.022, 0.][(t * 5.).round() as usize];
                let color = [tint(s.hide, 0.49), 0xf3ce96, s.hide][row];
                (at(x, y, [-0.003, lift, -0.004][row]), color, on(Head))
            });
        }
        b.seam(
            Head,
            [
                at(0.009, 1.492, 0.0005),
                at(0.015, 1.491, 0.0017),
                at(0.020, 1.494, 0.0008),
            ],
            0.00185,
            paint(s.hide, 0x682824, 0.72),
        );
        if more_years {
            for i in 0..2 {
                let y = 1.538 - 0.011 * i as f32;
                b.seam(
                    Head,
                    [
                        at(0.082, y, 0.001),
                        at(0.093, y - 0.004, 0.003),
                        at(0.102, y - 0.005, 0.001),
                    ],
                    0.0018,
                    tint(s.hide, 0.77),
                );
            }
        } else {
            for (x, y) in [
                (0.063, 1.512),
                (0.071, 1.518),
                (0.084, 1.51),
                (0.092, 1.517),
            ] {
                b.bead(
                    Head,
                    at(x, y, 0.001),
                    Vec3::splat(0.0017),
                    tint(s.hide, 0.7),
                    4,
                );
            }
        }
        let eye = 0.0164 - 0.004 * s.age + 0.003 * (1. - s.build) + s.features.lid * 0.42;
        let middle = 1.546;
        let x0 = 0.052;
        let wide = 0.0278 + (s.build - 1.) * 0.007;
        // Almond eye against a persistent ink seam. Moving lids collapse
        // the white and iris into that seam rather than popping on or off.
        b.patch(14, 6, false, |u, j| {
            let k = (u * 2. - 1.) * side;
            let x = x0 + wide * k;
            let lift = 0.002 + 0.998 * (1. - k * k).max(0.).powf(0.79);
            let y = middle
                + (0.0028 - 0.005 * s.age + s.features.lid) * k
                + lift * eye * [-0.86, -0.66, 0.03, 0.65, 0.89, 1.08][j];
            let dye = match j {
                5 => paint(s.hide, s.locks, 0.43),
                4 => INK,
                3 => 0xb7947d,
                0 => paint(s.hide, 0x752d31, 0.4),
                _ => 0xf7e4ca,
            };
            (at(x, y, 0.0028 + lift * 0.002), dye, on(Blink))
        });
        b.seam(
            Head,
            [
                at(0.025, middle - 0.001, 0.001),
                at(0.052, middle - 0.003, 0.002),
                at(0.079, middle + 0.001, 0.001),
            ],
            0.0015,
            INK,
        );
        let iris = [IrisL, IrisR][side_index];
        let hue = if matches!(s.hair, Cap::Kerchief | Cap::Beard | Cap::Plait) {
            0x407477
        } else {
            0x804731
        };
        b.patch(14, 5, true, |u, j| {
            let angle = u * TAU;
            let r = [1., 0.84, 0.56, 0.49, 0.017][j];
            // Keep both iris normals facing out when mirroring the eye.
            let x = x0 - side * 0.0129 * r * angle.sin();
            let y = middle + r * eye * 0.75 * angle.cos();
            let dye = [INK, tint(hue, 1.36 - 0.52 * angle.cos()), hue, INK, INK][j];
            (at(x, y, 0.0058 + (1. - r) * 0.0015), dye, on(iris))
        });
        b.bead(
            iris,
            at(x0 - 0.004 * side, middle + 0.0045, 0.008),
            Vec3::splat(0.0026),
            0xfff8e9,
            5,
        );
        let brow = [BrowL, BrowR][side_index];
        let ridge = |t: f32| {
            1.572 + (0.007 + s.features.arc) * (t * PI).sin() - 0.006 * t
                + (s.build - 1.) * 0.044 * (t - 0.5)
        };
        b.patch(8, 3, false, |u, j| {
            let t = if side > 0. { u } else { 1. - u };
            let y = ridge(t) + (j as f32 - 1.) * (0.004 + 0.004 * s.age) * (1. - t * t * 0.86);
            let col = if j == 2 {
                tint(s.locks, 1.2)
            } else {
                paint(s.locks, INK, 0.42)
            };
            (at(0.021 + t * 0.069, y, 0.003), col, on(brow))
        });
    }
    b.patch(16, 7, false, |u, j| {
        let k = 2. * u - 1.;
        let corners =
            (0.0058 - 0.008 * s.age + 0.014 * (1. - s.build) + s.features.arc) * k * k + k * 0.0017;
        let taper = 0.03 + 0.97 * (1. - k * k);
        let arch = -0.0017 * (10. * k).cos();
        let y =
            1.471 + corners + [-0.009, -0.005, -0.0019, 0., 0.002, 0.004, 0.007 + arch][j] * taper;
        let lip = [
            tint(s.hide, 0.84),
            paint(s.hide, 0xdb7056, 0.59),
            0x67272c,
            0x31182a,
            0x80333a,
            0x632938,
            paint(s.hide, 0xa8453a, 0.63),
        ][j];
        let expression = between(Head, Mouth, 1. - k.abs() * 0.67);
        (
            skin(s, k * s.features.mouth, y, 0.0032 + taper * 0.0014),
            lip,
            expression,
        )
    });
}

#[test]
fn tying_a_hood_changes_exposed_ears_without_reshaping_the_skull() {
    for habitat in Habitat::ALL {
        for i in 0..FAMILIES {
            let pattern = fitting(i, 19_837, habitat);
            let mut head = Block::new(pattern);
            skull(&mut head, pattern);
            let n = head.0.mesh.len();
            let dress = |hair| {
                let s = Cut { hair, ..pattern };
                let mut b = Block::new(s);
                sculpt(&mut b, s);
                assert_eq!(&b.0.mesh.points[..n], &head.0.mesh.points);
                let exposed = b.0.mesh.len();
                hair::arrange(&mut b, s);
                exposed
            };
            assert!(dress(Cap::Kerchief) > dress(Cap::Hood));
        }
    }
}
