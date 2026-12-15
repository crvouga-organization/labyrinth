//! The Return • original relief drawn here in metres for Saffron Mill.
//! The sickle wings, wind scrolls and tile cuts are hand-authored curves and
//! courses. The twelve rays echo the village seal. No imported art or tracing.
use super::*;
use std::f32::consts::TAU;

const INK: u32 = 0x112035;
const SEA: u32 = 0x155361;
const FOAM: u32 = 0x9bd7ba;

pub(super) fn build(m: &Layout) -> Paint {
    let mut b = Paint::default();
    let mut kiln = Dice(stream(m.seed, 417));
    let u = X * m.bend.signum();
    let sun = v(0., wire::works_bed(m.seed) + 3.43, 16.43) - u * 0.09;
    medallion(&mut b, &mut kiln, sun, u);
    wind(&mut b, sun, u);

    // The near wing breaks the rim. Let the last two birds escape the seal.
    for (x, y, scale, angle, bank, lift) in [
        (-0.81, -0.46, 0.43, 0.08, 0.81, 0.15),
        (0.12, -0.02, 1.06, 0.28, 1., 0.18),
        (0.70, 0.73, 0.40, 0.65, 0.72, 0.14),
        (1.37, 1.06, 0.29, 0.38, 1.13, 0.12),
        (1.97, 1.22, 0.21, -0.08, 0.62, 0.035),
    ] {
        let root = sun + u * x + Y * y - Z * lift;
        swift(&mut b, root, u, scale, angle, bank);
    }
    moss(&mut b, &mut kiln, sun, u);
    b
}

// The two edges of a cut meet at the tip. Keep the final triangle even
// there, and return the sides into the substrate for the view round the bend.
fn cut(b: &mut Paint, left: [Vec3; 4], right: [Vec3; 4], glaze: [u32; 2], depth: f32) {
    let sample = |[a, h, k, d]: [Vec3; 4], t: f32| {
        let s = 1. - t;
        a * (s * s * s) + h * (3. * s * s * t) + k * (3. * s * t * t) + d * (t * t * t)
    };
    let [c, e] = glaze;
    let wall = |b: &mut Paint, a: Vec3, d: Vec3, out: Vec3| {
        if depth > 0. {
            b.face(
                &[a, d, d + Z * depth, a + Z * depth],
                &[tint(c, 0.72), tint(c, 0.72), INK, INK],
                out,
            );
        }
    };
    let (mut a, mut d) = (left[0], right[0]);
    wall(b, a, d, a + d - left[1] - right[1]);
    for i in 1..=10 {
        let t = i as f32 / 10.;
        let (p, q) = (sample(left, t), sample(right, t));
        b.face(&[a, d, p], &[c, e, c], -Z);
        b.face(&[d, q, p], &[e, e, c], -Z);
        wall(b, a, p, a - d + p - q);
        wall(b, d, q, d - a + q - p);
        (a, d) = (p, q);
    }
    wall(b, a, d, a + d - left[2] - right[2]);
}

// Unfired clay shows at the foot of each bevel. Shared corners keep even
// the skew cuts in register. Only the glaze and the height vary by kiln load.
fn shard(b: &mut Paint, kiln: &mut Dice, corners: [Vec3; 4], c: u32) {
    let center = corners.iter().copied().sum::<Vec3>() * 0.25;
    let rise = kiln.between(0.012, 0.021);
    let foot = corners.map(|p| p.lerp(center, 0.045));
    let top = corners.map(|p| p.lerp(center, 0.13) - Z * rise);
    let c = tint(c, kiln.between(0.955, 1.045));
    b.face(&top, &[c, tint(c, 0.97), c, tint(c, 1.055)], -Z);
    for i in 0..4 {
        let j = (i + 1) % 4;
        let shade = tint(c, 0.79);
        b.face(
            &[foot[i], foot[j], top[j], top[i]],
            &[shade, shade, c, c],
            foot[i] + foot[j] - center * 2. - Z,
        );
    }
}

fn medallion(b: &mut Paint, kiln: &mut Dice, q: Vec3, u: Vec3) {
    let ray = |a: f32| u * a.cos() + Y * a.sin();
    // Copper back, rolled lip and a warm grout bed under the amber glass.
    let section = [
        (1.59, -0.18, BLUE),
        (1.67, -0.04, JADE),
        (1.65, 0., 0x85bf9e),
        (1.60, 0.025, SEA),
        (1.31, 0.025, COPPER),
        (1.28, 0.060, GOLD),
        (1.23, 0.060, 0xb96030),
        (1.21, 0.042, 0xcf7c38),
    ];
    for i in 0..96 {
        let (a, d) = (ray(TAU * i as f32 / 96.), ray(TAU * (i + 1) as f32 / 96.));
        for pair in section.windows(2) {
            let [(r, h, c), (s, k, _)] = [pair[0], pair[1]];
            b.face(
                &[
                    q + a * r - Z * h,
                    q + d * r - Z * h,
                    q + d * s - Z * k,
                    q + a * s - Z * k,
                ],
                &[c],
                a * (k - h) + Z * (s - r),
            );
        }
        let o = q - Z * 0.042;
        b.face(&[o, o + a * 1.21, o + d * 1.21], &[0xcf7c38], -Z);
    }

    // Stagger the cuts and reverse the rake between successive courses.
    let mut inner = 0.035;
    for (row, (outer, count, rake)) in [
        (0.22, 8, 0.20),
        (0.41, 13, -0.13),
        (0.58, 18, 0.11),
        (0.76, 24, 0.06),
        (0.94, 30, -0.07),
        (1.115, 35, -0.04),
        (1.21, 44, 0.025),
        (1.60, 48, 0.046),
    ]
    .into_iter()
    .enumerate()
    {
        let rim = row == 7;
        let step = TAU / count as f32;
        let o = q - Z * if rim { 0.025 } else { 0.042 };
        for i in 0..count {
            let t = step * (i as f32 + row as f32 * 0.47);
            let corner = |a| [o + ray(a) * inner, o + ray(a + rake) * outer];
            let [a, d] = corner(t);
            let [p, r] = corner(t + step);
            let c = if rim {
                kiln.pick(&[0x196471, 0x268477, 0x397c79, 0x275568])
            } else if row == 6 {
                kiln.pick(&[CREAM, 0xffda83, 0xffcc68])
            } else {
                // A pool of darker honey settles low in the disc.
                let h = (d.y - q.y + 0.3 - 0.28 * outer).clamp(-1., 1.);
                [0xe57936, 0xf39537, GOLD, 0xffc154, 0xffd673, 0xffe398][((h + 1.) * 2.99) as usize]
            };
            shard(b, kiln, [a, d, r, p], c);
        }
        inner = if row == 6 { 1.31 } else { outer };
    }

    // Split sun. Long hammered tongues curl into the short glazed ones.
    for (i, reach) in [
        2.28, 1.76, 2.12, 2.38, 1.95, 1.79, 1.74, 1.82, 1.94, 1.83, 1.78, 2.04,
    ]
    .into_iter()
    .enumerate()
    {
        let t = TAU * i as f32 / 12. + 0.09;
        let (r, tangent) = (ray(t), ray(t + TAU * 0.25));
        let p = |x: f32, y: f32| q + r * (1.30 + (reach - 1.30) * x) + tangent * y - Z * 0.073;
        let (base, tip) = (p(0., -0.08), p(1., 0.12));
        cut(
            b,
            [base, p(0.18, -0.30), p(0.70, -0.05), tip],
            [base, p(0.39, 0.23), p(0.79, -0.04), tip],
            [COPPER, GOLD],
            0.25,
        );
        let g = |x, y| p(x, y) - Z * 0.009;
        let (a, d) = (g(0.08, -0.07), g(0.84, 0.045));
        cut(
            b,
            [a, g(0.25, -0.19), g(0.56, -0.06), d],
            [a, g(0.34, 0.10), g(0.67, -0.018), d],
            [GOLD, CREAM],
            0.,
        );
        let jewel = q + ray(t + 0.24) * 1.455 - Z * 0.053;
        b.oval(jewel, v(0.047, 0.047, 0.034), FOAM, 6);
    }
}

fn swift(b: &mut Paint, q: Vec3, u: Vec3, scale: f32, angle: f32, bank: f32) {
    let (sin, cos) = angle.sin_cos();
    let p = |x: f32, y: f32| q + scale * (u * (x * cos - y * sin) + Y * (x * sin + y * cos));
    let little = scale < 0.35;
    let depth = if little { 0.22 } else { 0.145 };
    let back = if little { 0x4eb4a1 } else { 0x214061 };

    // Two separate outer tail feathers, with daylight through the fork.
    for s in [-1., 1.] {
        let t = |x, y: f32| p(x, s * y) + Z * 0.012;
        let tip = t(if s > 0. { -0.84 } else { -0.74 }, 0.225);
        cut(
            b,
            [t(-0.22, 0.09), t(-0.45, 0.01), t(-0.63, 0.17), tip],
            [t(-0.26, -0.05), t(-0.50, -0.01), t(-0.58, 0.008), tip],
            [INK, back],
            depth,
        );
    }

    // The extended wing bows forward, the far one folds back at the wrist.
    // Feather channels follow the sweep of both edges into the primary.
    for s in [-1., 1.] {
        let near = s > 0.;
        let w = |x, y: f32| p(x, y * if near { 1. } else { -bank }) - Z * (s * 0.005);
        let tip = if near { w(-0.73, 1.19) } else { w(-0.95, 1.02) };
        let lead = [
            w(0.21, 0.06),
            w(if near { 0.29 } else { 0.16 }, 0.58),
            w(-0.13, if near { 1.05 } else { 0.92 }),
            tip,
        ];
        let trail = [w(-0.21, 0.01), w(-0.10, 0.41), w(-0.47, 0.90), tip];
        cut(b, lead, trail, [back, INK], depth);
        let vein = |a: f32, e: f32| {
            let at = |i: usize, f| lead[i].lerp(trail[i], f) - Z * 0.006;
            [at(0, 0.46), at(1, a), at(2, e), at(3, 0.)]
        };
        cut(
            b,
            vein(0.05, 0.06),
            vein(0.39, 0.15),
            if little {
                [CREAM, GOLD]
            } else {
                [0x319499, SEA]
            },
            0.,
        );
        if scale > 0.5 {
            cut(b, vein(0.55, 0.39), vein(0.71, 0.48), [0x365877, BLUE], 0.);
            cut(b, vein(0.84, 0.57), vein(0.96, 0.68), [BLUE, SEA], 0.);
        }
    }

    let f = |x, y| p(x, y) - Z * 0.019;
    let nose = f(0.475, 0.006);
    let tail = f(-0.5, 0.);
    cut(
        b,
        [tail, f(-0.016, 0.23), f(0.466, 0.19), nose],
        [tail, f(-0.015, -0.17), f(0.34, -0.265), nose],
        [INK, back],
        depth,
    );
    let g = |x, y| f(x, y) - Z * 0.008;
    let chin = g(0.46, -0.017);
    let bib = g(0.10, -0.108);
    cut(
        b,
        [bib, g(0.24, -0.08), g(0.28, 0.016), chin],
        [bib, g(0.25, -0.179), g(0.39, -0.108), chin],
        [FOAM, CREAM],
        0.,
    );
    b.face(
        &[g(0.432, 0.035), g(0.57, -0.011), g(0.444, -0.019)],
        &[INK, COPPER, INK],
        -Z,
    );
    if scale > 0.35 {
        let eye = g(0.366, 0.045);
        b.oval(eye, v(0.035, 0.035, 0.014) * scale, GOLD, 8);
        b.oval(
            eye - Z * 0.011 * scale + u * 0.005 * scale,
            v(0.021, 0.021, 0.009) * scale,
            INK,
            7,
        );
    }
}

fn wind(b: &mut Paint, q: Vec3, u: Vec3) {
    // A broad curl below the sun lifts into a breaking crest on the bend
    // side. Let stone show between the shorter ribbons of spray.
    let p = |x: f32, y: f32| q + u * x + Y * y - Z * 0.099;
    let (a, d) = (p(-1.68, -0.47), p(2.60, -0.40));
    cut(
        b,
        [a, p(-0.07, -2.62), p(1.29, -0.52), d],
        [a, p(-0.64, -3.33), p(1.17, -0.84), d],
        [0x429b92, SEA],
        0.275,
    );
    let g = |x, y| p(x, y) - Z * 0.008;
    let (a, d) = (g(-1.46, -0.80), g(2.37, -0.46));
    cut(
        b,
        [a, g(-0.19, -2.48), g(1.22, -0.75), d],
        [a, g(-0.26, -2.72), g(1.11, -0.84), d],
        [FOAM, JADE],
        0.,
    );
    let r = |x, y| p(x, y) - Z * 0.019;
    let (a, d) = (r(-0.09, -1.83), r(2.10, -1.19));
    cut(
        b,
        [a, r(0.74, -1.75), r(1.99, -0.40), d],
        [a, r(0.94, -2.09), r(1.75, -0.96), d],
        [JADE, SEA],
        0.30,
    );
    let t = |x, y| r(x, y) - Z * 0.012;
    let (a, d) = (t(0.05, -1.83), t(2.04, -1.05));
    cut(
        b,
        [a, t(0.90, -1.77), t(1.79, -0.68), d],
        [a, t(1.05, -1.76), t(1.82, -0.84), d],
        [CREAM, GOLD],
        0.,
    );
    let (a, d) = (p(1.23, 0.11), p(2.73, 0.47));
    cut(
        b,
        [a, p(1.75, 0.63), p(2.44, 0.21), d],
        [a, p(1.73, 0.02), p(2.22, 0.02), d],
        [JADE, SEA],
        0.28,
    );
    let (a, d) = (g(1.32, 0.15), g(2.61, 0.40));
    cut(
        b,
        [a, g(1.76, 0.49), g(2.32, 0.21), d],
        [a, g(1.87, 0.24), g(2.33, 0.18), d],
        [CREAM, FOAM],
        0.,
    );
}

fn moss(b: &mut Paint, dice: &mut Dice, q: Vec3, u: Vec3) {
    // Soft, uneven cushions along the damp underside, with a few long
    // sporophytes leaning out into the air. Keep clear of the two bollards.
    for (angle, width, n) in [
        (-2.49, 0.17, 11),
        (-2.19, 0.13, 7),
        (-1.82, 0.21, 14),
        (-1.18, 0.12, 6),
        (-0.57, 0.15, 9),
    ] {
        for _ in 0..n {
            let t = dice.between(-1., 1.);
            let size = dice.between(0.049, 0.127) * (1. - 0.32 * t.abs());
            let (sin, cos) = (angle + t * width).sin_cos();
            let a = q + (u * cos + Y * sin) * dice.between(1.49, 1.62) - Z * (0.035 + 0.68 * size);
            let c = dice.pick(&[0x49633d, 0x778735, 0x869745, LEAF]);
            b.oval(a, v(1.28, 0.81, 1.27) * size, c, 6);
            for _ in 0..4 {
                let base = a - Z * size;
                let tip = base
                    + (u * dice.between(-0.75, 0.75) - Z * 0.43 + Y * dice.between(0.41, 1.27))
                        * size;
                b.face(
                    &[base - u * 0.016, base + u * 0.016, tip],
                    &[c, c, 0xbdc653],
                    Y - Z,
                );
            }
            if dice.r() < 0.23 {
                let tip = a + (Y * 1.33 - Z * 1.59 + u * dice.between(-0.6, 0.6)) * size;
                b.spar(a, tip, 0.006, 0.004, 0x96713e, 4);
                b.oval(tip, v(0.013, 0.023, 0.013), 0xce9044, 5);
            }
        }
    }
}
