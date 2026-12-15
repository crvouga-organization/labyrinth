//! The long breath between the mill and the roots. Every root sits on the shared triangle surface.
//! Grass bends toward the east, with longer pale sheaves on the crests of gusts.
use super::paint::*;
use super::wild;
use bevy::prelude::Vec3;
use std::f32::consts::TAU;
use wire::terrain::{BANK, NORTH, SPACING};
use wire::{Layout, meadow_height, p, path_x, stream};

const SOUTH: f32 = wire::region::WALL_START;
const COLUMNS: usize = (2. * BANK / SPACING) as usize;
const ROWS: usize = ((NORTH - SOUTH) / SPACING) as usize;

pub(super) fn build(m: &Layout) -> Paint {
    let mut b = Paint::default();
    let colors = turf(&mut b, m.seed);
    scuffs(&mut b, m.seed, &colors);
    scree(&mut b, m.seed, &colors);
    let index = b.len();
    let mut d = Dice(stream(m.seed, 1231));
    for i in 0..7340 {
        // Use the same field at every distance. More fine strokes beside the trail.
        let span = if i < 3900 { d.between(4.3, 9.) } else { BANK };
        let x = d.between(-span, span);
        let z = d.between(SOUTH, NORTH);
        let q = ground(m.seed, v(x, 0., z));
        let edge = worn(x, z);
        if !open(m, q) || edge < d.between(0.84, 1.47) || x.abs() < 0.37 {
            continue;
        }
        let crest = comb(x, z);
        let (wet, scour) = wild::growth(m.seed, x, z);
        // The extra clumps beside the trail grow in over several metres.
        // Match the ordinary country density at the edge of the finer grid.
        if (i < 3900 && d.r() > shelter(x, z) * (0.66 + wet * 0.53))
            || (scour > 0. && d.r() < scour * 0.78)
        {
            continue;
        }
        let h = (0.16 + 0.42 * crest)
            * (0.8 + wet * 0.51 - scour * 0.38)
            * (1. - 0.44 * ((z + 1.) * 0.12).clamp(0., 1.))
            * (edge - 0.65).clamp(0.13, 1.2)
            * x.abs().clamp(0.55, 1.)
            * d.between(0.76, 1.18);
        let width = 0.23 + 0.31 * ((x.abs() - 4.) / 5.).clamp(0., 1.);
        sheaf(m.seed, &mut b, &mut d, q, (h, width), crest, wet);
    }
    plantain(&mut b, m);
    oat_grass(&mut b, m);
    flowers(&mut b, m);
    b.wind_from(m.seed, index);
    b
}

fn open(m: &Layout, q: Vec3) -> bool {
    let point = p(q.x, q.z);
    !m.blocks.iter().any(|a| a.contains(point, 0.24))
}

fn ground(seed: u64, q: Vec3) -> Vec3 {
    v(q.x, meadow_height(seed, q.x, q.z), q.z)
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

// Exposure at the edge of the hollow varies with the existing comb of grass.
// Leave the passage into the dark wall alone at the northern end.
fn shelter(x: f32, z: f32) -> f32 {
    let north = (NORTH - z).max((14. - x.abs()) * 4.);
    let inset = (z - SOUTH).min(BANK - x.abs()).min(north);
    let reach = 7. + 9. * comb(x * 0.31, z * 0.24);
    let t = (inset / reach).clamp(0., 1.);
    t * t * (3. - 2. * t)
}

fn field(seed: u64, x: f32, z: f32) -> u32 {
    // Along the join, follow the colour ramp between the country's two-metre
    // samples. Independent half-metre samples would leave a dotted seam.
    let step = wire::region::STEP;
    let coarse = |x, z| wild::pigment(seed, x, z, wire::region::sample(seed, x, z));
    if z == SOUTH || (z == NORTH && x.abs() >= 14.) {
        let a = (x / step).floor() * step;
        return dye(coarse(a, z), coarse(a + step, z), (x - a) / step);
    }
    if x.abs() == BANK {
        let a = (z / step).floor() * step;
        return dye(coarse(x, a), coarse(x, a + step), (z - a) / step);
    }
    let edge = worn(x, z);
    let crest = comb(x, z);
    let (wet, scour) = wild::growth(seed, x, z);
    let end = ((z + 6.) * 0.083).clamp(0., 1.);
    // A patch of exposed ochre follows the worn cuts. The hollow keeps
    // cooler mud in the ruts, while the raised centre dries to pale clay.
    let grit = (4.13 * x + z * 8.39).sin() * (x * 13.4 - z * 1.21).cos();
    let cut = (1.8 * x + 0.53 * z).cos() * (z * 2.3 - x * 0.8).sin();
    let green = dye(
        dye(
            0x346238,
            0x92a143,
            crest * 0.62 + 0.21 * cut + (1. - wet) * 0.38,
        ),
        dye(0x324c40, 0x68744f, crest),
        end,
    );
    let green = dye(green, 0x574c3d, scour * 0.9);
    let clay = dye(0x996445, 0xa98659, 0.52 + 0.58 * cut);
    let sand = dye(
        dye(clay, 0x69493b, wet * 0.38 + scour * 0.67),
        0x675649,
        end,
    );
    let rut = ((edge - 0.49 + cut * 0.12).abs() * 2.11 + grit * 0.26).clamp(0., 1.);
    let soil = tint(sand, 0.86 + 0.27 * rut + 0.095 * grit);
    let verge = dye(0x9c8d45, 0x646144, end);
    let edge = edge - 0.27 * cut + 0.14 * grit;
    let c = dye(soil, verge, (edge - 0.65) * 2.62);
    let turf = dye(c, green, (edge - 0.91 + 0.28 * (crest - 0.5)) * 1.76);
    let amount = shelter(x, z);
    if amount < 1. {
        dye(
            wild::pigment(seed, x, z, meadow_height(seed, x, z)),
            turf,
            amount,
        )
    } else {
        turf
    }
}
fn turf(b: &mut Paint, seed: u64) -> Vec<u32> {
    // Use the same diagonal and half-metre samples as the Rapier surface.
    let mut colors = Vec::with_capacity((COLUMNS + 1) * (ROWS + 1));
    let mut row = |j: usize| {
        let z = SOUTH + j as f32 * SPACING;
        (0..=COLUMNS)
            .map(|i| {
                let x = i as f32 * SPACING - BANK;
                let color = field(seed, x, z);
                colors.push(color);
                (ground(seed, v(x, 0., z)), color)
            })
            .collect::<Vec<_>>()
    };
    let mut previous = row(0);
    for j in 1..=ROWS {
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
    colors
}

// The crowns of the stalks all lean in one wind. Different heights catch
// different hues, giving a pale lip to the downwind edge of a swathe.
fn sheaf(
    seed: u64,
    b: &mut Paint,
    d: &mut Dice,
    q: Vec3,
    (h, w): (f32, f32),
    crest: f32,
    wet: f32,
) {
    let lean = X * (0.09 + 0.62 * crest) + Z * (0.18 * (q.z + q.x * 0.27).cos());
    let end = ((q.z + 5.) * 0.08).clamp(0., 1.);
    let grass = wild::blade(wet);
    let root = dye(tint(grass, 0.66), 0x324d3a, end);
    let pale = dye(0xc1c755, 0x77986c, end);
    let tip = dye(
        grass,
        pale,
        0.55 * crest + 0.22 * (q.x * 2.9 + q.z * 1.8).sin(),
    );
    let width = w.min(h * 1.75) * d.between(0.08, 0.16);
    for i in 0..6 {
        let skew = i as f32 * 0.4 - 1.;
        let u = v(skew, 0., (i as f32 * 2.43 + q.x + q.z).sin());
        let foot = q + w * u;
        if !(SOUTH..NORTH).contains(&foot.z) || foot.x.abs() > BANK {
            continue;
        }
        let start = ground(seed, foot);
        let wind = lean + 0.54 * u;
        let length = h * d.between(0.61, 1.21);
        let across = (X + Z * u.z * 1.23) * width;
        let top = start + (Y + wind) * length;
        let left = ground(seed, start - across) - Y * 0.006;
        let right = ground(seed, start + across) - Y * 0.006;
        let color = tint(tip, d.between(0.86, 1.12));
        let first = b.len();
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
        b.normals_from(first, |_| Y + u * 0.38);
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
        let foot = ground(m.seed, v(x, 0., z));
        if worn(x, z) < 0.84 || !open(m, foot) {
            continue;
        }
        let size = d.between(0.065, 0.21);
        let color = d.pick(&[0x608531, 0x507736, 0x829438, 0x517e47]);
        for j in 0..6 {
            let a = z + j as f32 * 2.4;
            let reach = size * d.between(0.51, 1.22);
            let u = v(a.cos(), 0., a.sin()) * reach;
            let middle = ground(m.seed, foot + u * 0.63) + Y * reach * 0.51;
            let w = u.cross(Y) * 0.24;
            let tip = ground(m.seed, foot + u) + Y * reach * d.between(0.29, 0.8);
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
            let q = ground(m.seed, q);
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

// Fieldstone and scuffed dirt mark the hollow. Re-sample the footprint,
// including each shard of exposed rock, where it crosses a steep facet.
fn scuffs(b: &mut Paint, seed: u64, colors: &[u32]) {
    let mut d = Dice(stream(seed, 1234));
    for _ in 0..1760 {
        let z = d.between(SOUTH + 0.20, NORTH - 0.20);
        let x = path_x(z) + d.between(-1.67, 1.67);
        let pt = v(x, 0., z);
        let col = pigment(colors, pt);
        let c = tint(col, d.between(0.79, 1.13));
        let u = (Z + X * d.between(-0.72, 1.12)) * d.between(0.012, 0.093);
        let w = u.cross(Y) * d.between(0.06, 0.43);
        let offset = Y * d.between(0.002, 0.004);
        let chip = [pt - u, pt - w, pt + u * 0.69, pt + w * 0.42 - u * 0.46]
            .map(|a| ground(seed, a) + offset);
        b.face(&chip, &[col, c, col, tint(c, 0.91)], Y);
    }
}

// Reuse the ground's actual vertex colours for scuffs and contact shadows.
fn pigment(colors: &[u32], q: Vec3) -> u32 {
    let x = ((q.x + BANK) / SPACING).clamp(0., COLUMNS as f32);
    let z = ((q.z - SOUTH) / SPACING).clamp(0., ROWS as f32);
    let i = (x as usize).min(COLUMNS - 1);
    let j = (z as usize).min(ROWS - 1);
    let (u, v) = (x - i as f32, z - j as f32);
    let stride = COLUMNS + 1;
    let k = j * stride + i;
    let t = u.max(v);
    if t == 0. {
        return colors[k];
    }
    let side = colors[k + if u > v { 1 } else { stride }];
    dye(
        colors[k],
        dye(side, colors[k + stride + 1], u.min(v) / t),
        t,
    )
}

// Darken the narrow crease where soil meets a stone or exposed root.
fn crease(seed: u64, b: &mut Paint, colors: &[u32], inner: [Vec3; 2], outer: [Vec3; 2], lift: f32) {
    let patch = [inner[0], inner[1], outer[1], outer[0]].map(|q| ground(seed, q) + Y * lift);
    let [a, e, f, g] = patch.map(|q| pigment(colors, q));
    b.face(&patch, &[tint(a, 0.54), tint(e, 0.54), f, g], Y);
}

fn scree(b: &mut Paint, seed: u64, colors: &[u32]) {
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
            let crown = rim.map(|u| ground(seed, q + u * 0.69) + Y * rise * (size + u.x * 0.39));
            for n in 0..6 {
                let k = (n + 1) % 6;
                if size > 0.086 && j < 2 {
                    let ring = |s| [n, k].map(|i| q + rim[i] * s);
                    crease(
                        seed,
                        b,
                        colors,
                        ring(0.85),
                        ring(1.31),
                        0.0035 + size * 0.006,
                    );
                }
                let a = ground(seed, q + rim[n]) - Y * 0.008;
                let e = ground(seed, q + rim[k]) - Y * 0.008;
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
        let fork = root(seed, b, colors, start, direction, 0.079);
        root(seed, b, colors, fork, direction * 0.46 + Z * 0.65, 0.044);
    }
}
fn root(seed: u64, b: &mut Paint, colors: &[u32], q: Vec3, direction: Vec3, r: f32) -> Vec3 {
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
            ground(seed, pt - side) - Y * 0.008,
            ground(seed, pt) + Y * radius,
            ground(seed, pt + side) - Y * 0.008,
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
            crease(seed, b, colors, inner, [prev[n + 3], next[n + 3]], 0.003);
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
            let foot = ground(m.seed, foot);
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
fn fine_meadow_edge_follows_the_coarse_field_between_vertices() {
    let step = wire::region::STEP;
    for &seed in wire::worlds::installed().iter().step_by(9) {
        let sample = |x, z| wild::pigment(seed, x, z, wire::region::sample(seed, x, z));
        for i in 0..COLUMNS {
            let x = i as f32 * SPACING - BANK;
            let a = (x / step).floor() * step;
            assert_eq!(
                field(seed, x, SOUTH),
                dye(sample(a, SOUTH), sample(a + step, SOUTH), (x - a) / step)
            );
        }
        for x in [-BANK, BANK] {
            for j in 0..=ROWS {
                let z = j as f32 * SPACING + SOUTH;
                let a = (z / step).floor() * step;
                assert_eq!(
                    field(seed, x, z),
                    dye(sample(x, a), sample(x, a + step), (z - a) / step)
                );
            }
        }
    }
}

#[test]
fn turf_matches_the_collision_diagonal() {
    use bevy::prelude::Mesh;
    let mut b = Paint::default();
    let seed = wire::worlds::id(0);
    turf(&mut b, seed);
    let mesh = b.mesh();
    let vertices = mesh
        .attribute(Mesh::ATTRIBUTE_POSITION)
        .unwrap()
        .as_float3()
        .unwrap();
    assert_eq!(vertices.len(), 112 * 92 * 6);
    for triangle in vertices.as_chunks::<3>().0 {
        let center = triangle.iter().map(|p| Vec3::from_array(*p)).sum::<Vec3>() / 3.;
        let delta = meadow_height(seed, center.x, -center.z) - center.y;
        assert!(delta.abs() < 1e-4, "turf offset {delta} at {center:?}");
    }
}

#[test]
fn meadow_stays_within_budget() {
    use bevy::prelude::Mesh;
    for &seed in wire::worlds::installed().iter().step_by(9) {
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
