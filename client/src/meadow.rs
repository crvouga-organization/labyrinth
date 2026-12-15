//! The long breath between the mill and the roots. Every root sits on the shared triangle surface.
//! Grass bends toward the east, with longer pale sheaves on the crests of gusts.
use super::paint::*;
use bevy::prelude::Vec3;
use std::f32::consts::TAU;
use wire::terrain::{BANK, NORTH, SOUTH as VILLAGE_BACK, SPACING};
use wire::{Layout, MILL_RACE, meadow_height, p, path_x, stream};

const SOUTH: f32 = wire::VILLAGE_Z + 8.;

pub(super) fn build(m: &Layout) -> Paint {
    let mut b = Paint::default();
    chalk_downs(&mut b);
    turf(&mut b);
    scuffs(&mut b, m.seed);
    scree(&mut b, m.seed);
    let index = b.len();
    let mut d = Dice(stream(m.seed, 1231));
    for i in 0..7340 {
        // Use the same field at every distance. More fine strokes beside the trail.
        let span = if i < 3900 { 6.4 } else { BANK };
        let x = d.between(-span, span);
        let z = d.between(SOUTH, NORTH);
        let q = ground(v(x, 0., z));
        let edge = worn(x, z);
        if !open(m, q) || edge < d.between(0.84, 1.47) || x.abs() < 0.37 {
            continue;
        }
        let crest = comb(x, z);
        let h = (0.16 + 0.42 * crest)
            * (1. - 0.44 * ((z + 1.) * 0.12).clamp(0., 1.))
            * (edge - 0.65).clamp(0.13, 1.2)
            * x.abs().clamp(0.55, 1.)
            * d.between(0.76, 1.18);
        let width = if x.abs() < 6.4 { 0.23 } else { 0.54 };
        sheaf(&mut b, &mut d, q, h, width, crest);
    }
    plantain(&mut b, m);
    oat_grass(&mut b, m);
    flowers(&mut b, m);
    b.wind_from(index);
    b
}

fn open(m: &Layout, q: Vec3) -> bool {
    let point = p(q.x, q.z);
    !MILL_RACE.contains(point, 0.45) && !m.blocks.iter().any(|a| a.contains(point, 0.24))
}

fn ground(q: Vec3) -> Vec3 {
    v(q.x, meadow_height(q.x, q.z), q.z)
}

// Two worn tracks part around small outcrops. The clear centre fits a walker.
fn worn(x: f32, z: f32) -> f32 {
    let turn = x - path_x(z);
    let rut = 0.11 * (z * 0.71 + turn).cos() + 0.075 * (z * 2.11 + turn * 0.65).sin();
    turn.abs() * (0.89 + rut)
}
fn comb(x: f32, z: f32) -> f32 {
    let a = 0.89 * z - 0.28 * x + (x * 0.43 + z * 0.31).sin() * 1.8;
    let b = 0.48 * z + x * 0.13 + 0.4 * (x * 0.75).cos();
    0.5 + 0.28 * a.sin() + 0.22 * b.sin()
}

fn dye(a: u32, b: u32, t: f32) -> u32 {
    let t = (t.clamp(0., 1.) * 256.) as u32;
    let mix = |i: u32| ((((a >> i) & 255) * (256 - t) + ((b >> i) & 255) * t) >> 8) << i;
    mix(16) | mix(8) | mix(0)
}

pub(super) fn surface(x: f32, z: f32) -> u32 {
    // The village builder also calls this at its outer edge.
    if z < SOUTH {
        return hillside_tint(x, z, wire::ground(x, z));
    }
    let edge = worn(x, z);
    let crest = comb(x, z);
    let end = ((z + 6.) * 0.083).clamp(0., 1.);
    // A patch of exposed ochre follows the worn cuts. The hollow keeps
    // cooler mud in the ruts, while the raised centre dries to pale clay.
    let grit = (4.13 * x + z * 8.39).sin() * (x * 13.4 - z * 1.21).cos();
    let cut = (1.8 * x + 0.53 * z).cos() * (z * 2.3 - x * 0.8).sin();
    let damp = ((-z - 18.) * 0.11).clamp(0., 1.) * (0.5 + cut * 0.32);
    let green = dye(
        dye(0x346238, 0x92a143, crest + 0.21 * cut),
        dye(0x324c40, 0x68744f, crest),
        end,
    );
    let clay = dye(0x996445, 0xa98659, 0.52 + 0.58 * cut);
    let sand = dye(dye(clay, 0x724f3b, damp), 0x675649, end);
    let rut = ((edge - 0.49 + cut * 0.12).abs() * 2.11 + grit * 0.26).clamp(0., 1.);
    let soil = tint(sand, 0.86 + 0.27 * rut + 0.095 * grit);
    let verge = dye(0x9c8d45, 0x646144, end);
    let edge = edge - 0.27 * cut + 0.14 * grit;
    let c = dye(soil, verge, (edge - 0.65) * 2.62);
    let turf = dye(c, green, (edge - 0.91 + 0.28 * (crest - 0.5)) * 1.76);
    if x.abs() > BANK - 4. {
        dye(
            turf,
            hillside_tint(x, z, meadow_height(x, z)),
            1. - (BANK - x.abs()) * 0.25,
        )
    } else {
        turf
    }
}
fn turf(b: &mut Paint) {
    // Use the same diagonal and half-metre samples as the Rapier surface.
    let half = (BANK / SPACING) as i32;
    let row = |j: i32| {
        let z = SOUTH + j as f32 * SPACING;
        (-half..=half)
            .map(|i| {
                let x = i as f32 * SPACING;
                (ground(v(x, 0., z)), surface(x, z))
            })
            .collect::<Vec<_>>()
    };
    let mut previous = row(0);
    for j in 1..=((NORTH - SOUTH) / SPACING) as i32 {
        let next = row(j);
        for (lower, upper) in previous.windows(2).zip(next.windows(2)) {
            let (q, a) = lower[0];
            let (r, c) = lower[1];
            let (s, d) = upper[1];
            let (t, e) = upper[0];
            b.face(&[q, r, s], &[a, c, d], Y);
            b.face(&[q, s, t], &[a, d, e], Y);
        }
        previous = next;
    }
}

// The crowns of the stalks all lean in one wind. Different heights catch
// different hues, giving a pale lip to the downwind edge of a swathe.
fn sheaf(b: &mut Paint, d: &mut Dice, q: Vec3, h: f32, w: f32, crest: f32) {
    let lean = X * (0.09 + 0.62 * crest) + Z * (0.18 * (q.z + q.x * 0.27).cos());
    let end = ((q.z + 5.) * 0.08).clamp(0., 1.);
    let root = dye(0x437039, 0x324d3a, end);
    let pale = dye(0xb4c950, 0x77986c, end);
    let tip = dye(0x669746, pale, crest + 0.22 * (q.x * 2.9 + q.z * 1.8).sin());
    let width = w.min(h * 1.75) * d.between(0.08, 0.16);
    for i in 0..6 {
        let skew = i as f32 * 0.4 - 1.;
        let u = v(skew, 0., (i as f32 * 2.43 + q.x + q.z).sin());
        let foot = q + w * u;
        if !(SOUTH..NORTH).contains(&foot.z) || foot.x.abs() > BANK {
            continue;
        }
        let start = ground(foot);
        let wind = lean + 0.54 * u;
        let length = h * d.between(0.61, 1.21);
        let across = (X + Z * u.z * 1.23) * width;
        let top = start + (Y + wind) * length;
        let left = ground(start - across) - Y * 0.006;
        let right = ground(start + across) - Y * 0.006;
        let color = tint(tip, d.between(0.86, 1.12));
        if i == 0 || (i == 4 && w < 0.5) {
            let knee = start + (Y * 0.66 + wind * 0.33) * length;
            b.face(
                &[left, right, knee + across * 0.58, knee - across * 0.58],
                &[root, root, tip, tip],
                Y,
            );
            b.face(
                &[knee - across * 0.58, knee + across * 0.58, top],
                &[tip, tip, tint(color, 1.10)],
                Y,
            );
        } else {
            b.face(&[left, right, top], &[root, tint(root, 1.24), color], Y);
        }
    }
}

// Small ribbed rosettes survive at the edge of the tread. Their leaves run
// close to the soil, breaking the gap between bare dirt and knee-high grass.
fn plantain(b: &mut Paint, m: &Layout) {
    let mut d = Dice(stream(m.seed, 1237));
    for i in 0..176 {
        let z = d.between(SOUTH + 0.3, NORTH - 0.3);
        let side = if i % 2 == 0 { 1. } else { -1. };
        let x = path_x(z) + side * d.between(0.92, 1.67);
        let foot = ground(v(x, 0., z));
        if worn(x, z) < 0.84 || !open(m, foot) {
            continue;
        }
        let size = d.between(0.065, 0.21);
        let color = d.pick(&[0x608531, 0x507736, 0x829438, 0x517e47]);
        for j in 0..6 {
            let a = z + j as f32 * 2.4;
            let reach = size * d.between(0.51, 1.22);
            let u = v(a.cos(), 0., a.sin()) * reach;
            let middle = ground(foot + u * 0.63) + Y * reach * 0.51;
            let w = u.cross(Y) * 0.24;
            let tip = ground(foot + u) + Y * reach * d.between(0.29, 0.8);
            b.face(
                &[foot - Y * 0.008, middle - w, tip, middle + w],
                &[0x374727, color, tint(color, 1.36), tint(color, 1.14)],
                Y,
            );
        }
    }
}

fn flowers(b: &mut Paint, m: &Layout) {
    // Planted in loose colonies rather than a single random mixture.
    let mut d = Dice(stream(m.seed, 1232));
    for (x, z, n, petal) in [
        (2.4, -36.2, 24, 0xe88032),
        (-1.9, -33.6, 26, 0x7965b9),
        (6.8, -29.7, 30, 0xffcc58),
        (2.45, -26.2, 32, 0x6e72c3),
        (-4.65, -24., 20, 0xfdf4cf),
        (-3.7, -19.6, 32, 0x8857a6),
        (1.92, -17., 21, 0xf5bd3d),
        (8.2, -13.7, 21, 0xeee8bd),
        (-2.6, -9.2, 22, 0xe78634),
        (3.7, -7.1, 22, 0x6764ba),
        (-6.1, -5., 17, 0x796eac),
        (1.8, -0.7, 16, 0xe1dcb1),
    ] {
        for _ in 0..n {
            let a = d.between(-1., 1.);
            let q = v(x + 1.7 * a, 0., z + d.between(-1.65, 1.65) + 0.76 * a);
            if !open(m, q) || worn(q.x, q.z) < 1.34 || q.z < SOUTH || q.x.abs() < 0.87 {
                continue;
            }
            let length = d.between(0.57, 0.97);
            let q = ground(q);
            let head = q + length * (Y + X * d.between(0.13, 0.46));
            let w = X * 0.012;
            let middle = q.lerp(head, 0.5) - w * 5.;
            b.face(&[q - w, q + w, middle + w, middle - w], &[0x497344], Y);
            b.face(
                &[middle - w, middle + w, head + w, head - w],
                &[0x72944b],
                Y,
            );
            for side in [-1., 1.] {
                let base = middle + Y * 0.06 * side;
                b.face(
                    &[
                        base,
                        base + X * 0.12 * side + Y * 0.075,
                        base + X * 0.21 * side + Y * 0.21,
                        base + X * 0.06 * side + Y * 0.16,
                    ],
                    &[0x43683c, 0x8ba844, 0xaac456, 0x659733],
                    -Z,
                );
            }
            let color = tint(petal, d.between(0.87, 1.11));
            let twist = d.r() * TAU;
            if petal & 255 > 0x90 && petal >> 16 < 0xa0 {
                for j in 0..12 {
                    let t = j as f32 / 12.;
                    let angle = twist + j as f32 * 2.4;
                    let u = v(angle.sin(), 0., angle.cos());
                    let w = u.cross(Y) * (0.05 - t * 0.028);
                    let bud = head.lerp(middle, t * 0.64);
                    let face = bud + u * (0.045 + t * 0.051);
                    let c = dye(0xffebce, color, t * 2.2 + 0.12);
                    b.face(
                        &[bud, face - w, face + Y * 0.051, face + w],
                        &[tint(c, 0.66), c, tint(c, 1.15), c],
                        Y,
                    );
                }
            } else {
                let up = (Y * 0.64 - Z * 0.71).normalize();
                for j in 0..5 {
                    let angle = twist + j as f32 * TAU / 5.;
                    let u = X * angle.cos() + up.cross(X) * angle.sin();
                    let tip = head + u * length * 0.12 + up * 0.035;
                    let w = u.cross(up) * length * 0.054;
                    b.face(
                        &[head, tip - w, tip + u * 0.025, tip + w],
                        &[0xd65c24, color, tint(color, 1.18), color],
                        up,
                    );
                }
                let c = head + up * 0.035;
                b.face(
                    &[c - X * 0.04, c + Y * 0.043, c + X * 0.04, c - Y * 0.03],
                    &[GOLD, COPPER, GOLD, COPPER],
                    -Z,
                );
            }
        }
    }
}

fn hill(x: f32, z: f32) -> f32 {
    // Carry the village slope out to the horizon. Its back and sides have
    // different elevations, including the stream cut under the bridge.
    let distance = (x.abs() - BANK).max(VILLAGE_BACK - z).max(0.);
    let edge = wire::ground(x.clamp(-BANK, BANK), z.clamp(VILLAGE_BACK, NORTH));
    let rise = 1. - (-0.048 * distance).exp();
    let wave = (x * 0.077 + z * 0.13).cos() * 3.1 + (z * 0.28 - x * 0.13).sin() * 1.42;
    edge * (1. - rise) + rise * (6.6 + wave) + 0.075 * distance
}

fn hillside_tint(x: f32, z: f32, y: f32) -> u32 {
    let c = dye(0x3d6842, 0x90a045, comb(x * 0.27, z * 0.17));
    dye(c, 0x587c7b, (y - 3.) * 0.10)
}

fn chalk_downs(b: &mut Paint) {
    let mut d = Dice(stream(48, 1233));
    let half = (BANK / SPACING) as i32;
    let mut xs: Vec<_> = (-half..=half).map(|i| i as f32 * SPACING).collect();
    for x in [
        30., 32., 34., 36., 39., 42., 46., 51., 57., 64., 72., 83., 96., 112.,
    ] {
        xs.push(x);
        xs.insert(0, -x);
    }
    let corner = |x: f32, z: f32| {
        let y = hill(x, z);
        (v(x, y, z), hillside_tint(x, z, y))
    };
    let mut zs = vec![-102.];
    while let Some(&z) = zs.last() {
        if z >= 24. {
            break;
        }
        let step = if (VILLAGE_BACK..SOUTH).contains(&z) {
            SPACING
        } else {
            2.
        };
        zs.push(z + step);
    }
    for pair in xs.windows(2) {
        let (left, right) = (pair[0], pair[1]);
        for span in zs.windows(2) {
            let (z, next) = (span[0], span[1]);
            if (VILLAGE_BACK..NORTH).contains(&z) && left >= -BANK && right <= BANK {
                continue;
            }
            if z >= NORTH && left >= -14. && right <= 14. {
                continue;
            }
            let (a, c) = corner(left, z);
            let (e, f) = corner(right, z);
            let (g, h) = corner(right, next);
            let (k, l) = corner(left, next);
            b.face(&[a, e, g, k], &[c, f, h, l], Y);
        }
    }
    for side in [-1., 1.] {
        for (x, z, count) in [
            (34., -8., 5),
            (39., -32., 9),
            (51., -50., 7),
            (54., 5., 7),
            (72., -21., 8),
            (38., -68., 6),
        ] {
            for _ in 0..count {
                let x = (x + d.between(-4., 6.)) * side;
                let z = z + d.between(-4., 4.) + side * 2.;
                let h = d.between(2.5, 7.7);
                pine(b, &mut d, v(x, hill(x, z), z), h);
            }
        }
    }
}

// Windswept stone pines. The windward branch is short, the sheltered
// branches reach out into broad, broken fans of needles.
fn pine(b: &mut Paint, d: &mut Dice, q: Vec3, h: f32) {
    let bark = 0x473934;
    let c = d.pick(&[0x315f4e, 0x3b6442, 0x507431, 0x466631]);
    let bend = q + h * v(d.between(0.05, 0.22), 0.58, d.between(-0.11, 0.11));
    b.spar(q - Y, bend, h * 0.042, h * 0.022, bark, 4);
    let twist = d.r() * TAU;
    for j in 0..3 {
        let angle = twist + j as f32 * TAU / 3.;
        let spread = v(angle.cos(), 0., angle.sin());
        let tip =
            bend + h * (X * 0.12 + spread * d.between(0.13, 0.23) + Y * (0.016 + j as f32 * 0.105));
        b.spar(
            q.lerp(bend, 0.69 + 0.15 * j as f32),
            tip,
            h * 0.022,
            h * 0.009,
            bark,
            3,
        );
        let size = h * d.between(0.18, 0.32);
        let high = tip + size * v(-0.14, d.between(0.48, 0.99), 0.);
        let low = tip - Y * size * 0.30;
        let tint_top = dye(c, 0xb1c751, d.between(0.24, 0.54));
        let rim: [Vec3; 9] = std::array::from_fn(|k| {
            let a = angle + k as f32 * TAU / 9.;
            let w = d.between(0.71, 1.2);
            tip + size * v(a.cos() * w * 1.16, d.between(-0.11, 0.28), a.sin() * w)
        });
        for k in 0..rim.len() {
            let a = rim[k];
            let e = rim[(k + 1) % rim.len()];
            b.face(&[a, e, high], &[c, c, tint_top], Y);
            b.face(&[a, e, low], &[c, c, tint(c, 0.51)], -Y);
        }
    }
}

// Fieldstone and scuffed dirt mark the hollow. Re-sample the footprint,
// including each shard of exposed rock, where it crosses a steep facet.
fn scuffs(b: &mut Paint, seed: u64) {
    let mut d = Dice(stream(seed, 1234));
    for _ in 0..1760 {
        let z = d.between(SOUTH + 0.20, NORTH - 0.20);
        let x = path_x(z) + d.between(-1.67, 1.67);
        let pt = v(x, 0., z);
        let col = surface(x, z);
        let c = tint(col, d.between(0.79, 1.13));
        let u = (Z + X * d.between(-0.72, 1.12)) * d.between(0.012, 0.093);
        let w = u.cross(Y) * d.between(0.06, 0.43);
        let offset = Y * d.between(0.002, 0.004);
        let chip =
            [pt - u, pt - w, pt + u * 0.69, pt + w * 0.42 - u * 0.46].map(|a| ground(a) + offset);
        b.face(&chip, &[col, c, col, tint(c, 0.91)], Y);
    }
}

// Match the colour interpolated across the actual turf triangle. Sampling
// surface() directly between grid points leaves hard halos at the verge.
fn pigment(q: Vec3) -> u32 {
    let x = (q.x / SPACING).floor() * SPACING;
    let z = (q.z / SPACING).floor() * SPACING;
    let u = (q.x - x) / SPACING;
    let v = (q.z - z) / SPACING;
    let t = u.max(v);
    if t == 0. {
        return surface(x, z);
    }
    let side = if u > v {
        surface(x + SPACING, z)
    } else {
        surface(x, z + SPACING)
    };
    let far = surface(x + SPACING, z + SPACING);
    dye(surface(x, z), dye(side, far, u.min(v) / t), t)
}

// Darken the narrow crease where soil meets a stone or exposed root.
fn crease(b: &mut Paint, inner: [Vec3; 2], outer: [Vec3; 2], lift: f32) {
    let patch = [inner[0], inner[1], outer[1], outer[0]].map(|q| ground(q) + Y * lift);
    let [a, e, f, g] = patch.map(pigment);
    b.face(&patch, &[tint(a, 0.54), tint(e, 0.54), f, g], Y);
}

fn scree(b: &mut Paint, seed: u64) {
    let mut d = Dice(stream(seed, 1236));
    // Pale broken chalk shows in eroded cuts. A few larger, lichen-stained
    // stones follow the roots down from the outermost pillars.
    for i in 0..114 {
        let z = d.between(SOUTH + 1., NORTH - 0.86);
        let side = if i % 2 == 0 { 1. } else { -1. };
        let x = path_x(z) + side * d.between(0.16, 1.84);
        let broad = worn(x, z) > 0.97;
        let end = ((z + 2.) * 0.10).clamp(0., 1.);
        let scale = if broad {
            d.between(0.113, 0.38)
        } else {
            d.between(0.036, 0.17)
        };
        for j in 0..4 {
            let size = scale * (1. - j as f32 * 0.18);
            let q = v(
                x + scale * d.between(-1.58, 1.58),
                0.,
                z + scale * d.between(-1.20, 1.6),
            );
            let rise = if broad { 0.31 } else { 0.16 };
            let stone = d.pick(&[0x967c66, 0xaf9f83, 0x7f6757, 0x967557]);
            let c = dye(stone, 0x686862, end);
            let moss = if broad && j == 0 {
                dye(c, 0x799339, 0.68)
            } else {
                c
            };
            let twist = d.r() * TAU;
            let rim: [Vec3; 6] = std::array::from_fn(|n| {
                let a = twist + n as f32 * TAU / 6.;
                v(a.sin(), 0., a.cos() * 0.65) * size * d.between(0.81, 1.14)
            });
            let crown = rim.map(|u| ground(q + u * 0.69) + Y * rise * (size + u.x * 0.39));
            for n in 0..6 {
                let k = (n + 1) % 6;
                if size > 0.086 && j < 2 {
                    let ring = |s| [n, k].map(|i| q + rim[i] * s);
                    crease(b, ring(0.85), ring(1.31), 0.0035 + size * 0.006);
                }
                let a = ground(q + rim[n]) - Y * 0.008;
                let e = ground(q + rim[k]) - Y * 0.008;
                let shade = tint(c, 0.38);
                b.face(&[a, e, crown[k], crown[n]], &[shade, shade, c, c], rim[n]);
            }
            b.face(&crown, &[moss, tint(moss, 1.08), moss, c, c, c], Y);
        }
    }
    for (z, side, reach) in [
        (-26.1, 1., 0.97),
        (-18., -1., 1.57),
        (-14., -1., 1.39),
        (-5.43, 1., 1.26),
        (2.5, 1., 1.56),
        (5.7, -1., 2.07),
        (7.35, 1., 1.98),
    ] {
        let start = v(path_x(z) + side * 2., 0., z);
        let direction = v(-side * reach, 0., -0.82);
        let fork = root(b, start, direction, 0.079);
        root(b, fork, direction * 0.46 + Z * 0.65, 0.044);
    }
}
fn root(b: &mut Paint, q: Vec3, direction: Vec3, r: f32) -> Vec3 {
    let path = |t: f32| {
        let wave = 0.12 * ((t * 7.8 + q.z).sin() - q.z.sin()) + 0.025 * (t * 18.).sin();
        q + direction * t + Z * wave
    };
    let count = if r > 0.05 { 21 } else { 12 };
    let section = |i: usize| {
        let t = i as f32 / count as f32;
        let pt = path(t);
        let radius = r * (1. - t * 0.94) * (1. + 0.18 * (t * 13. + q.z).cos());
        let side = Z * radius;
        [
            ground(pt - side) - Y * 0.008,
            ground(pt) + Y * radius,
            ground(pt + side) - Y * 0.008,
            pt - side * 2.05,
            pt + side * 2.05,
        ]
    };
    let mut prev = section(0);
    for i in 1..=count {
        let next = section(i);
        for n in 0..2 {
            let j = n * 2;
            let inner = [prev[j].lerp(prev[1], 0.45), next[j].lerp(next[1], 0.45)];
            crease(b, inner, [prev[n + 3], next[n + 3]], 0.003);
            let colors = [0x523d35, 0x927250, 0x463831];
            b.face(
                &[prev[n], prev[n + 1], next[n + 1], next[n]],
                &[colors[n], colors[n + 1], colors[n + 1], colors[n]],
                Y,
            );
        }
        prev = next;
    }
    path(1. / 3.)
}

// Leaning flower heads catch the sun above the darker sward.
fn oat_grass(b: &mut Paint, m: &Layout) {
    let mut d = Dice(stream(m.seed, 1235));
    for _ in 0..128 {
        let z = d.between(SOUTH + 0.3, NORTH - 2.);
        let x = d.between(-11.5, 11.5);
        for _ in 0..5 {
            let foot = v(x + d.between(-0.92, 0.92), 0., z + d.between(-0.45, 0.45));
            let edge = worn(foot.x, foot.z);
            if !open(m, foot) || edge < 1.12 || foot.z < SOUTH || foot.x.abs() < 0.6 {
                continue;
            }
            let foot = ground(foot);
            let height = d.between(0.50, 0.88) * (edge - 0.34).min(1.);
            let stem = foot + (Y + X * d.between(0.15, 0.47)) * height;
            let arc = stem + (Y * 0.14 + X * d.between(0.11, 0.22)) * height;
            let w = X * 0.009;
            let tip = arc.lerp(stem, 0.42);
            let brown = dye(0xa58b43, 0x728344, comb(foot.x, foot.z));
            let c = dye(0xfbe39b, 0xb9c76c, d.r());
            b.face(
                &[foot - w, foot + w, stem + w, stem - w],
                &[0x6a8738, 0x789148, brown, brown],
                -Z,
            );
            let w = (X - Y) * 0.024;
            b.face(
                &[stem, tip + w, arc, tip - w],
                &[brown, c, tint(c, 1.21), c],
                -Z,
            );
        }
    }
}

#[test]
fn turf_matches_the_collision_diagonal() {
    use bevy::prelude::Mesh;
    let mut b = Paint::default();
    turf(&mut b);
    let mesh = b.mesh();
    let vertices = mesh
        .attribute(Mesh::ATTRIBUTE_POSITION)
        .unwrap()
        .as_float3()
        .unwrap();
    assert_eq!(vertices.len(), 112 * 92 * 6);
    for triangle in vertices.as_chunks::<3>().0 {
        let center = triangle.iter().map(|p| Vec3::from_array(*p)).sum::<Vec3>() / 3.;
        let delta = meadow_height(center.x, -center.z) - center.y;
        assert!(delta.abs() < 1e-4, "turf offset {delta} at {center:?}");
    }
}

#[test]
fn meadow_stays_within_budget() {
    use bevy::prelude::Mesh;
    for seed in [7, 42, 93] {
        let mesh = build(&Layout {
            seed,
            ..Default::default()
        })
        .mesh();
        let count = mesh.indices().unwrap().len() / 3;
        assert!(
            count <= 125_000,
            "meadow has {count} triangles for seed {seed}"
        );
        let vertices = mesh
            .attribute(Mesh::ATTRIBUTE_POSITION)
            .unwrap()
            .as_float3()
            .unwrap();
        assert!(vertices.iter().flatten().all(|n| n.is_finite()));
    }
}
