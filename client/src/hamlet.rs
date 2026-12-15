//! From the high kitchen yards to the millrace. All contact points sample the
//! same surface as the walkers. Dimensions are in metres, +Z runs downstream.
mod kit;
mod terrain;

use super::paint::*;
use std::f32::consts::{PI, TAU};
use wire::terrain::{BANK, SOUTH, SPACING, town_height as ground};
use wire::{COUNTRY, Layout, P, lane, p, stream};

// Sculpt in town coordinates. Move the complete mesh once, with its collision site.
const WELL: P = p(wire::terrain::WELL.x, wire::terrain::WELL.z + COUNTRY);
const STALL: P = p(wire::terrain::MARKET.x, wire::terrain::MARKET.z + COUNTRY);
const MEADOW_EDGE: f32 = wire::region::MILL_END + COUNTRY;
const MASONRY: &[u32] = &[0x948678, 0x9d8f7a, 0xb09979, 0xc0ae91, 0x807a70];
const TIMBER: u32 = 0x673c2a;

pub(super) fn build(m: &Layout) -> Paint {
    let mut b = Paint::default();
    hillside(&mut b, m.seed);
    // Changing a bed should not reshuffle the paving or roof tiles.
    let dice = |tag| Dice(stream(m.seed, tag));
    cobbles(&mut b, &mut dice(412));
    well(&mut b, &mut dice(413));
    market(&mut b, &mut dice(414));
    crossing(&mut b, &mut dice(415));
    yards(&mut b, &mut dice(416), m);
    verge(&mut b, &mut dice(417), m);
    b.translate(-Z * COUNTRY);
    b
}

fn at(a: P) -> Vec3 {
    v(a.x, ground(a.x, a.z), a.z)
}

fn radial(a: f32) -> Vec3 {
    v(a.cos(), 0., a.sin())
}

fn mix(a: u32, b: u32, t: f32) -> u32 {
    let s = t.clamp(0., 1.);
    let blend = |i: u32| {
        let channel = |c: u32| ((c >> i) & 255u32) as f32;
        (channel(a) * (1. - s) + channel(b) * s) as u32
    };
    blend(16) << 16 | blend(8) << 8 | blend(0)
}

// The material owner supplies Paint::surface when these lanes are integrated.
fn surface(_b: &mut Paint, _id: u8) {}

fn paint_shell(b: &mut Paint, fit: &kit::Fit, faces: kit::Faces<'_>) {
    for face in faces.filter_map(|f| fit.place(f)) {
        let points = face.points.map(Vec3::from_array);
        let normal = (points[1] - points[0]).cross(points[2] - points[0]);
        surface(b, face.control & kit::MATERIAL);
        b.face(&points[..face.len()], &face.colors[..face.len()], normal);
    }
    surface(b, 0);
}

// Access points and Blocks are already in world metres. Never apply the
// town translation to either mesh. Both levels share a single survey.
fn each_house(
    seed: u64,
    body: &[u8],
    mut emit: impl FnMut(&kit::Fit, kit::Faces<'_>, kit::Faces<'_>),
) -> Result<(), &'static str> {
    let bank = kit::Kit::read(body)?;
    for (i, lot) in terrain::plots(seed).iter().enumerate() {
        let mut fit = kit::Fit::survey(lot, terrain::door(seed, i), |q| wire::ground(q.x, q.z));
        let site = match i {
            terrain::MILL => kit::Site::Mill,
            terrain::INN => kit::Site::Inn,
            _ => kit::Site::Ordinary,
        };
        // The mill's +X approach fixes its right return at the -Z wheel.
        if site == kit::Site::Mill {
            fit.hand = 1.;
        }
        let (trade, style) = kit::select(&fit, site, seed, wire::harbor::SEA, |q| {
            terrain::wear(seed, q)
        });
        emit(&fit, bank.faces(trade, style), bank.distant(trade, style));
    }
    Ok(())
}

/// One near and one compact distant mesh per independent culling bound.
pub(super) fn house_batches(
    seed: u64,
    body: &[u8],
    mut emit: impl FnMut(P, Paint, Paint),
) -> Result<(), &'static str> {
    each_house(seed, body, |fit, near, far| {
        let mut street = Paint::default();
        let mut distant = Paint::default();
        paint_shell(&mut street, fit, near);
        paint_shell(&mut distant, fit, far);
        emit(fit.center, street, distant);
    })
}

/// Single-draw callers can keep the existing static architecture batch.
pub(super) fn houses(b: &mut Paint, seed: u64, body: &[u8]) -> Result<(), &'static str> {
    each_house(seed, body, |fit, near, _| paint_shell(b, fit, near))
}

fn world(a: P) -> P {
    p(a.x, a.z - COUNTRY)
}

fn doorstep_gap(seed: u64, q: P) -> f32 {
    let mut gap = f32::INFINITY;
    for (i, home) in terrain::plots(seed).iter().enumerate() {
        let offset = q - home.center;
        let wall = (offset.x.abs() - home.half.x).max(offset.z.abs() - home.half.z);
        let approach = terrain::door(seed, i);
        let end = approach - home.center;
        let t = (offset.dot(end) / end.dot(end).max(0.01)).clamp(0., 1.);
        let access = q.dist(home.center + end * t) - 0.83;
        gap = gap.min(wall).min(access);
    }
    gap
}

// Follow the bend out of town. At the join the coarse meadow vertices
// dictate both the diagonal's height and the colour along its edge.
fn field_weight(z: f32) -> f32 {
    let t = (1. - (MEADOW_EDGE - z) / 5.).clamp(0., 1.);
    t * t * (3. - 2. * t)
}

fn hillside(b: &mut Paint, seed: u64) {
    // Evaluate pigment once per shared vertex. Keep the walkable diagonal.
    let rows = ((MEADOW_EDGE - SOUTH) / SPACING) as usize;
    let columns = (2. * BANK / SPACING) as usize;
    let stride = columns + 1;
    let mut vertices = Vec::with_capacity(stride * (rows + 1));
    let homes = terrain::plots(seed);
    let step = wire::region::STEP;
    let edge: Vec<_> = (0..=(2. * BANK / step) as usize)
        .map(|i| {
            let x = i as f32 * step - BANK;
            super::wild::pigment(seed, x, wire::region::MILL_END, ground(x, MEADOW_EDGE))
        })
        .collect();
    for j in 0..=rows {
        let z = SOUTH + j as f32 * SPACING;
        for i in 0..=columns {
            let x = -BANK + i as f32 * SPACING;
            let a = p(x, z);
            let large = (0.64 * x + (z * 0.67).cos()).sin() * (z * 0.71 - x * 0.28).cos();
            let fine = (x * 2.93 + z * 1.76).sin() * (z * 4.35 - x * 1.03).cos();
            let fleck = (z * 29.31 + x * 19.72).sin() * (x * 5.7 - z * 22.05).cos();
            let grass = mix(0x526333, 0x99a944, 0.52 + large * 0.47 + fine * 0.23);
            let ruts = ((x - lane(z)).abs() - 0.77 + fine * 0.11).abs();
            let dirt = mix(
                0x9e714b,
                0xd9ae77,
                0.36 + ruts * 0.64 + large * 0.26 + fine * 0.14,
            );
            let court = p((x + 0.5) * 0.83, z + 54.).len();
            let road = mix(dirt, 0x88684f, 4.25 - court);
            let pigment = mix(
                road,
                grass,
                1. - terrain::wear(seed, world(a)) + large * 0.18 + fine * 0.16,
            );
            let q = at(a);
            let shore = (wire::harbor::SEA + 0.62 - q.y) * 2.25;
            let stream = (1. - (z + 40.).abs() * 0.52) * (0.22 - q.y).clamp(0., 1.);
            let wet = shore.max(stream).clamp(0., 1.);
            let mut gap =
                (a.dist(WELL) - 0.88).min((a.x - STALL.x).abs().max((a.z - STALL.z).abs()) - 1.1);
            for home in homes {
                let relative = world(a) - home.center;
                gap = gap.min((relative.x.abs() - home.half.x).max(relative.z.abs() - home.half.z));
            }
            let shade = 0.63 + gap.clamp(0., 1.) * 0.37;
            let c = tint(mix(pigment, 0x484f43, wet), shade + fleck * 0.057);
            let outside = (BANK - x.abs()).min(z - SOUTH);
            let c = if outside < 4. {
                mix(c, super::meadow::surface(x, z), 1. - outside * 0.25)
            } else {
                c
            };
            let c = if z > MEADOW_EDGE - 5. {
                let u = (x + BANK) / step;
                let k = (u as usize).min(edge.len() - 2);
                mix(c, mix(edge[k], edge[k + 1], u - k as f32), field_weight(z))
            } else {
                c
            };
            let c = super::shore::colour(x, z - COUNTRY, q.y).unwrap_or(c);
            vertices.push((q, c));
        }
    }
    for j in 0..rows {
        for i in 0..columns {
            let k = j * stride + i;
            let [(a, ca), (r, cr), (u, cu), (l, cl)] =
                [k, k + 1, k + stride + 1, k + stride].map(|n| vertices[n]);
            b.face(&[a, r, u], &[ca, cr, cu], Y);
            b.face(&[a, u, l], &[ca, cu, cl], Y);
        }
    }
}

// A fan of water-worn pavers. The outer courses have been robbed for yards.
fn cobbles(b: &mut Paint, d: &mut Dice) {
    for row in 0..12 {
        let r = 1.01 + row as f32 * 0.31;
        let n = (TAU * r / 0.52) as i32;
        let phase = d.r();
        for i in 0..n {
            let angle = (i as f32 + phase) * TAU / n as f32;
            let half = PI / n as f32;
            let mid = WELL + p(angle.cos(), angle.sin()) * r;
            if mid.x > 4.2 + d.r() * 0.83
                || (mid.z + 54.).abs() > 3.28 + d.r() * 0.56
                || (mid.x < -1.5 && d.r() < 0.62)
                || d.r() < row as f32 * 0.018
            {
                continue;
            }
            let c = d.pick(&[0xc2a17d, 0xae8868, 0xb39170, 0xc9aa86, 0xa88c73]);
            let corner = |dr: f32, da: f32| {
                let a = angle + half * da;
                at(WELL + p(a.cos(), a.sin()) * (r + dr)) + Y * 0.016
            };
            let w = d.between(0.132, 0.151);
            let points = [
                corner(-w, -0.74),
                corner(-w, 0.93),
                corner(w * 0.72, 0.94),
                corner(w, 0.77),
                corner(w, -0.94),
                corner(-w * 0.65, -0.93),
            ];
            // Wet fan where the pail comes to rest, ringing out into warm dry stone.
            let wet = (1. - (r - 0.98) * 1.32 + 0.16 * (angle * 5.).sin()).clamp(0., 1.);
            let c = mix(c, 0x665447, wet * 0.76);
            let shade = tint(c, 0.76);
            b.face(&points, &[shade, c, c, c, tint(c, 1.04), c], Y);
            if row < 7 {
                let (a, w) = (points[0], points[1]);
                b.face(
                    &[a, w, w - Y * 0.02, a - Y * 0.02],
                    &[shade],
                    -radial(angle),
                );
            }
        }
    }
}

fn well(b: &mut Paint, d: &mut Dice) {
    let q = at(WELL);
    for tier in 0..4 {
        let y = q + Y * (tier as f32 * 0.22 - 0.06);
        let (r, s, c) = match tier {
            3 => (0.97, 0.59, 0xdbbe8e),
            0 => (0.94, 0.63, 0x887360),
            _ => (0.89, 0.65, d.pick(MASONRY)),
        };
        for j in 0..14 {
            let a = (j as f32 + 0.5 * (tier % 2) as f32) * TAU / 14.;
            let (u, w) = (radial(a + 0.007), radial(a + TAU / 14. - 0.007));
            let h = Y * d.between(0.208, 0.219);
            let c = tint(c, d.between(0.89, 1.05));
            b.face(
                &[y + u * r, y + w * r, y + w * r + h, y + u * r + h],
                &[tint(c, 0.84), tint(c, 0.84), c, c],
                u,
            );
            b.face(
                &[y + u * s, y + w * s, y + w * s + h, y + u * s + h],
                &[tint(c, 0.6)],
                -u,
            );
            b.face(
                &[y + u * s + h, y + w * s + h, y + w * r + h, y + u * r + h],
                &[tint(c, 1.08)],
                Y,
            );
            for t in [u, w] {
                b.face(
                    &[y + t * s, y + t * r, y + t * r + h, y + t * s + h],
                    &[tint(c, 0.6)],
                    t - (u + w) * 0.5,
                );
            }
        }
    }
    b.spar(q + Y * 0.15, q + Y * 0.34, 0.69, 0.69, 0x234446, 16);
    let axle = q + Y * 1.53;
    for side in [-1., 1.] {
        let post = q + X * side * 0.78;
        b.block(post + Y * 1.63, v(0.17, 1.68, 0.19), TIMBER);
        for y in [0.89, 1.47, 2.15] {
            b.block(post + Y * y, v(0.19, 0.074, 0.21), COPPER);
        }
        for dir in [-1., 1.] {
            b.beam(
                post + Y * 1.84,
                post + Y * 2.33 + Z * dir * 0.48,
                0.096,
                WOOD,
            );
        }
    }
    b.spar(axle - X, axle + X, 0.084, 0.084, WOOD, 10);
    b.beam(axle - X, axle - X + Y * 0.26, 0.065, TIMBER);
    b.beam(axle - X + Y * 0.26, axle - X * 1.18 + Y * 0.26, 0.055, WOOD);
    for i in -5..=5 {
        let a = axle + X * (i as f32 * 0.028);
        b.spar(a, a + X * 0.026, 0.114, 0.111, 0xce9855, 8);
    }
    let pail = q + X * 0.138 - Z * 0.11;
    b.beam(pail + Y * 1.53, pail + Y * 0.93, 0.026, 0xd1a163);
    b.profile(
        pail,
        &[
            (0.48, 0.14, WOOD),
            (0.53, 0.15, BLUE),
            (0.56, 0.155, WOOD),
            (0.74, 0.19, BLUE),
            (0.78, 0.19, 0x271a1a),
            (0.785, 0.162, 0),
        ],
        12,
    );
    for side in [-1., 1.] {
        b.beam(
            pail + Y * 0.76 + X * side * 0.17,
            pail + Y * 0.96,
            0.018,
            BLUE,
        );
    }
    // Glazed fish-scale canopy with a copper hip on each fold.
    b.block(q + Y * 2.32, v(2.21, 0.15, 0.23), TIMBER);
    b.spar(q + Y * 2.27, q + Y * 2.36, 1.35, 1.38, TIMBER, 8);
    for side in 0..8 {
        let a = radial(PI / 8. + side as f32 * PI / 4.);
        let w = radial(PI / 8. + (side + 1) as f32 * PI / 4.);
        let roof = |t: f32, u: f32| {
            q + a.lerp(w, u) * (1.44 - t * 1.38) + Y * (2.35 + t * 0.47 + t * t * 0.6)
        };
        b.beam(roof(0., 0.), roof(0., 1.), 0.074, GOLD);
        for row in 0..6 {
            let t = row as f32 / 6.;
            let n = 7 - row;
            for tile in 0..n {
                let u = tile as f32 / n as f32;
                let j = (tile + 1) as f32 / n as f32;
                let c = d.pick(&[0x317174, 0x39837c, 0x27626a, 0x448982]);
                let lo = roof(t, u) + Y * 0.039;
                let hi = roof(t, j) + Y * 0.039;
                b.face(
                    &[lo, hi, roof(t + 1. / 6., j), roof(t + 1. / 6., u)],
                    &[c, c, tint(c, 0.67), tint(c, 0.67)],
                    Y,
                );
                b.face(&[lo, hi, hi - Y * 0.045, lo - Y * 0.045], &[BLUE], a + w);
            }
            b.beam(
                roof(t, 0.) + Y * 0.048,
                roof(t + 1. / 6., 0.) + Y * 0.048,
                0.057,
                COPPER,
            );
        }
    }
    b.profile(
        q,
        &[
            (3.32, 0.17, COPPER),
            (3.48, 0.1, GOLD),
            (3.59, 0.15, COPPER),
            (3.84, 0.012, 0),
        ],
        8,
    );
}

fn market(b: &mut Paint, d: &mut Dice) {
    let q = at(STALL);
    // Rolled and pieced saffron sail. The cloth sags between the poles,
    // then drops over the counter in alternating embroidered scallops.
    let cloth = |t: f32, u: f32| {
        let billow = (t * PI).sin() * 0.21 + (u * PI).sin() * 0.094;
        q + v(
            -1.34 + 2.75 * t,
            2.89 - 0.63 * t - billow - (u * 18. * PI).sin() * 0.018,
            u * 3.36 - 1.68,
        )
    };
    for i in 0..9 {
        let col = if i % 2 == 0 { 0xb93428 } else { 0xffd584 };
        for j in 0..6 {
            let u = (i * 6 + j) as f32 / 54.;
            let w = u + 1. / 54.;
            for k in 0..6 {
                let t = k as f32 / 6.;
                let h = t + 1. / 6.;
                let corners = [cloth(t, u), cloth(h, u), cloth(h, w), cloth(t, w)];
                b.face(&corners, &[col], Y);
                b.face(&corners, &[tint(col, 0.87)], -Y);
            }
            let hem = |u: f32| cloth(1., u) - Y * (0.13 + 0.117 * (u * 9. * PI).sin().abs());
            let (a, c) = (hem(u), hem(w));
            for dir in [X, -X] {
                b.face(&[cloth(1., u), cloth(1., w), c, a], &[col], dir);
                b.face(&[a, c, c - Y * 0.038, a - Y * 0.038], &[GOLD], dir);
            }
        }
    }
    for side in [-1., 1.] {
        let u = 0.5 + side * 0.42;
        for t in [0.115, 0.885] {
            let top = cloth(t, u);
            let foot = at(p(top.x, top.z));
            b.beam(foot - Y * 0.17, top, 0.084, TIMBER);
            b.beam(
                top - Y * 0.46,
                top - Z * side * 0.41 - Y * 0.13,
                0.061,
                WOOD,
            );
            b.block(top - Y * 0.18, v(0.1, 0.078, 0.1), GOLD);
        }
        let edge = 0.5 + side * 0.5;
        for i in 0..6 {
            let a = cloth(i as f32 / 6., edge);
            let c = cloth((i + 1) as f32 / 6., edge);
            b.beam(a, c, 0.045, GOLD);
        }
    }
    for t in [0., 1.] {
        b.beam(
            cloth(t, 0.) - Y * 0.068,
            cloth(t, 1.) - Y * 0.068,
            0.071,
            TIMBER,
        );
    }
    let counter = q + X * 0.64;
    b.block(counter + Y * 0.43, v(0.81, 0.78, 2.65), TIMBER);
    for i in 0..14 {
        let slat = counter + X * 0.417 + Z * (i as f32 - 6.5) * 0.186;
        b.block(
            slat + Y * 0.44,
            v(0.053, 0.77, 0.18),
            tint(WOOD, d.between(0.82, 1.19)),
        );
    }
    for h in [0.13, 0.69] {
        b.block(counter + Y * h + X * 0.44, v(0.071, 0.101, 2.65), TIMBER);
    }
    b.block(counter + Y * 0.83, v(0.98, 0.075, 2.78), 0xc57e45);
    for (i, c) in [0xf1b233, 0xaac747, 0xd1301d].into_iter().enumerate() {
        let tray = counter + Y * 0.91 + Z * ((i as f32 - 1.) * 0.86);
        for side in [-1., 1.] {
            b.block(tray + Z * side * 0.394, v(0.82, 0.133, 0.04), WOOD);
            b.block(tray + X * side * 0.4, v(0.036, 0.133, 0.773), 0xb37546);
        }
        for row in 0..4 {
            for col in 0..4 {
                let a = tray
                    + v(
                        (row as f32 - 1.5) * 0.18,
                        d.between(0.03, 0.058),
                        (col as f32 - 1.5) * 0.18,
                    );
                let r = d.between(0.08, 0.1);
                b.oval(a, v(r, r * 1.05, r), tint(c, d.between(0.84, 1.12)), 6);
                if d.r() < 0.47 {
                    b.face(
                        &[
                            a + Y * r,
                            a + Y * r + Z * 0.049 + X * 0.08,
                            a + Y * (r + 0.03) + X * 0.124,
                        ],
                        &[0x48682e, LEAF, 0xa7bb55],
                        Y,
                    );
                }
            }
        }
    }
    // Shop baskets.
    for i in -1..=1 {
        let a = q - X * 0.59 + Z * i as f32 * 0.69;
        b.profile(
            a,
            &[
                (0., 0.21, WOOD),
                (0.32, 0.31, 0xd09a51),
                (0.37, 0.32, 0x5b3734),
                (0.38, 0.28, 0),
            ],
            10,
        );
        b.oval(
            a + Y * 0.36,
            v(0.26, 0.12, 0.26),
            [0xc28a46, 0xccaf75, 0x824739][(i + 1) as usize],
            8,
        );
    }
}

// A copper-lined scupper through the southeast wall of the mill basin.
// The free jet falls to brook level just beyond the cut in the bank.
fn outlet(b: &mut Paint, d: &mut Dice) {
    let start = v(-4.28, 0.263, -38.13);
    let along = v(0.64, 0., -0.77).normalize();
    let across = along.cross(Y);
    let lip = start + along * 0.72;
    let center = (start + lip) * 0.5;
    b.slab(
        center - Y * 0.082,
        along * 0.73,
        Y * 0.084,
        across * 0.61,
        TIMBER,
    );
    b.slab(center, along * 0.72, Y * 0.08, across * 0.53, 0x2e8181);
    for side in [-1., 1.] {
        b.slab(
            center + across * side * 0.279,
            along * 0.75,
            Y * 0.238,
            across * 0.064,
            COPPER,
        );
        b.slab(
            center + across * side * 0.279 + Y * 0.115,
            along * 0.78,
            Y * 0.033,
            across * 0.072,
            GOLD,
        );
    }
    for i in 0..8 {
        let offset = (i as f32 - 3.5) * 0.063;
        let length = d.between(0.57, 0.73);
        let base = lip + across * offset;
        let jet = |t: f32| base + along * length * t + Y * (0.042 - 0.562 * t * t);
        let col = d.pick(&[0x267783, 0x419d9b, 0x81d4c7]);
        let w = across * 0.038;
        for j in 0..6 {
            let a = jet(j as f32 / 6.);
            let c = jet((j + 1) as f32 / 6.);
            b.face(
                &[a - w, a + w, c + w, c - w],
                &[
                    col,
                    col,
                    if j == 5 { 0xd1ebda } else { tint(col, 1.12) },
                    col,
                ],
                Y,
            );
            if (i + j) % 4 == 0 {
                let offset = (along + Y) * 0.009;
                b.face(
                    &[a + offset - w * 0.34, a + offset + w * 0.34, c + offset],
                    &[col, 0xe3f5dc, 0xa1e8df],
                    Y,
                );
            }
        }
        let spray = jet(0.966) + along * 0.127;
        b.face(
            &[
                spray - across * 0.086,
                spray + across * 0.076,
                spray + along * 0.191 + Y * 0.123,
            ],
            &[0x74c2b1, 0xc8f2df, 0xf1f5df],
            Y,
        );
        b.oval(
            jet(0.96),
            v(0.162, 0.061, 0.095),
            d.pick(&[0x94cabc, 0xbfe3d2, 0xd4ebe2]),
            6,
        );
    }
}

fn crossing(b: &mut Paint, d: &mut Dice) {
    outlet(b, d);
    // The water cuts into the bank and disappears below the timber walk.
    let bank = |t: f32, z: f32| v(t, -0.24, z);
    for i in 0..32 {
        let x = i as f32 - 3.8;
        let end = (x + 1.).min(28.);
        for j in 0..4 {
            let z = j as f32 * 0.9 - 41.6;
            let pal = [0x194849, 0x398480, 0x43968c, 0x2f7474, 0x173d44];
            let wave = |x: f32, c: u32| tint(c, 0.975 + 0.067 * (x * 2.64).sin());
            let (a, c) = (pal[j], pal[j + 1]);
            b.face(
                &[
                    bank(x, z),
                    bank(end, z),
                    bank(end, z + 0.9),
                    bank(x, z + 0.9),
                ],
                &[wave(x, a), wave(end, a), wave(end, c), wave(x, c)],
                Y,
            );
        }
        for _ in 0..13 {
            let p = bank(x + d.r(), d.between(-41.1, -38.32)) + Y * d.between(0.005, 0.012);
            let w = d.between(0.07, 0.61);
            let s = d.between(0.015, 0.057);
            b.face(
                &[p - X * w, p + Z * s, p + X * w * 0.62],
                &[0x367778, d.pick(&[0x72b4ac, 0xbdd5bb, 0x91c4b3]), 0x377c79],
                Y,
            );
        }
    }
    // Dropped rock at each bridge abutment. The outer banks are looser.
    for side in [-1., 1.] {
        for k in 0..14 {
            let z = -40.86 + k as f32 * 0.194;
            let x = side * d.between(1.51, 1.66);
            b.oval(v(x, -0.118, z), v(0.21, 0.213, 0.194), d.pick(MASONRY), 6);
        }
    }
    for k in 0..8 {
        let x = d.between(-3.84, -3.66);
        let z = -40.48 + k as f32 * 0.28;
        b.oval(v(x, -0.083, z), v(0.23, 0.219, 0.278), d.pick(MASONRY), 6);
    }
    for i in 0..98 {
        let x = if i < 50 {
            d.between(-3.69, 5.8)
        } else {
            d.between(5.8, 27.68)
        };
        if x.abs() < 1.69 {
            continue;
        }
        let z = if d.r() < 0.54 {
            d.between(-41.61, -41.04)
        } else {
            d.between(-38.27, -38.055)
        };
        let pos = at(p(x, z));
        let r = d.between(0.076, 0.28);
        b.oval(pos, v(r * 1.5, r, r), d.pick(MASONRY), 6);
        let foam = bank(x, z + if z < -40. { 0.165 } else { -0.215 }) + Y * 0.013;
        b.face(
            &[
                foam - X * r * 1.2,
                foam - Z * 0.048,
                foam + X * r * 1.92,
                foam + Z * 0.037,
            ],
            &[0x32837c, 0x8abfb0, 0x42877a, 0xbde2cb],
            Y,
        );
        let first = b.len();
        for _ in 0..8 {
            let q = pos + v(d.between(-0.22, 0.22), -0.04, d.between(-0.08, 0.08));
            let tip = q + v(
                d.between(-0.17, 0.12),
                d.between(0.24, 0.7),
                d.between(-0.1, 0.1),
            );
            b.face(
                &[q - X * 0.035, q + X * 0.035, tip],
                &[0x384f28, LEAF, 0xccbe54],
                Y - Z,
            );
        }
        b.wind_from_site(first, -COUNTRY);
    }
    for j in 0..15 {
        let z = -41. + j as f32 * 0.2;
        let start = at(p(0., z));
        let end = at(p(0., z + 0.2));
        let mid = (start + end) * 0.5;
        let col = d.pick(&[0x955e3d, 0xb77848, 0xbd8a5d, 0xb38459]);
        b.slab(
            mid - Y * 0.046,
            X * 2.56,
            (end - start) * 0.974,
            Y * 0.113,
            col,
        );
        for side in [-1., 1.] {
            b.block(
                mid + Y * 0.013 + X * side * 1.047,
                v(0.039, 0.007, 0.039),
                DARK,
            );
            let knot = mid + X * side * d.between(0.3, 0.96) + Y * 0.013;
            b.face(
                &[
                    knot - X * 0.27,
                    knot + Z * 0.027,
                    knot + X * 0.14,
                    knot - Z * 0.018,
                ],
                &[col, tint(col, 0.68), col, tint(col, 0.81)],
                Y,
            );
        }
    }
    for side in [-1., 1.] {
        let arch = |t: f32| v(side * 1.29, 0.78 + 0.21 * (PI * t).sin(), -40.92 + 2.78 * t);
        b.block(
            v(side * 1.345, 0.093, -39.55),
            v(0.245, 0.174, 2.85),
            TIMBER,
        );
        for j in 0..10 {
            let a = arch(j as f32 / 10.);
            let c = arch((j + 1) as f32 / 10.);
            for (drop, w, col) in [(0., 0.093, 0xab5031), (0.38, 0.064, WOOD)] {
                b.beam(a - Y * drop, c - Y * drop, w, col);
            }
            if j % 2 == 0 {
                b.beam(a - Y * 0.38, arch((j + 2) as f32 * 0.1), 0.044, WOOD);
            }
        }
        for j in 0..=5 {
            let a = arch(j as f32 * 0.2);
            let post = v(a.x, -0.21, a.z);
            b.beam(post, a + Y * 0.061, 0.126, TIMBER);
            b.block(a + Y * 0.051, v(0.16, 0.054, 0.16), COPPER);
            b.spar(a + Y * 0.08, a + Y * 0.172, 0.115, 0.019, GOLD, 4);
        }
    }
}

// Dry stone lips hold narrow kitchen beds at the downhill edge of each yard.
// Lay the courses along the hillside, leaving the lane and every sill free.
fn garden(b: &mut Paint, d: &mut Dice, center: P, herb: u32) {
    let pt = |x: f32, z: f32| at(center + p(x, z));
    for i in 0..8 {
        let x = i as f32 * 0.3 - 1.2;
        for j in 0..4 {
            let z = j as f32 * 0.29 - 0.58;
            let corners = [
                pt(x, z),
                pt(x + 0.3, z),
                pt(x + 0.3, z + 0.29),
                pt(x, z + 0.29),
            ];
            b.face(
                &corners.map(|p| p + Y * 0.04),
                &[0x6a412b, 0x835437, 0x583521],
                Y,
            );
        }
    }
    for course in 0..2 {
        let mut x = -1.28;
        while x < 1.22 {
            let end = (x + d.between(0.32, 0.65)).min(1.28);
            let (a, c) = (pt(x, 0.61), pt(end, 0.61));
            let mid = (a + c) * 0.5 + Y * (0.107 * course as f32);
            b.slab(
                mid,
                (c - a) * 0.989,
                Y * d.between(0.125, 0.157),
                Z * 0.26,
                d.pick(MASONRY),
            );
            x = end;
        }
    }
    for x in [-1.22, 1.22] {
        let a = pt(x, -0.62);
        let c = pt(x, 0.59);
        b.beam(a + Y * 0.024, c + Y * 0.042, 0.091, TIMBER);
    }
    for i in 0..7 {
        for j in 0..3 {
            let q = pt(
                (i as f32 - 3.) * 0.335 + d.between(-0.03, 0.03),
                (j as f32 - 1.) * 0.343,
            ) + Y * 0.038;
            let phase = d.r() * TAU;
            let size = d.between(0.75, 1.24);
            for k in 0..7 {
                let axis = radial(phase + k as f32 * 2.4);
                let spread = axis.cross(Y) * 0.066 * size;
                let leaf = q + (axis * 0.095 + Y * 0.144) * size;
                let tip = q + (axis * 0.19 + Y * d.between(0.11, 0.27)) * size;
                let col = tint(herb, d.between(0.81, 1.32));
                for side in [-1., 1.] {
                    b.face(
                        &[q, leaf + spread * side, leaf + Y * 0.024],
                        &[0x32492f, col, tint(col, 0.8)],
                        Y,
                    );
                    b.face(
                        &[leaf + Y * 0.024, leaf + spread * side, tip],
                        &[tint(col, 0.8), col, tint(col, 1.21)],
                        Y,
                    );
                }
            }
            if j == 0 && i % 2 == 0 {
                b.oval(
                    q + Y * 0.125,
                    v(0.097, 0.114, 0.097),
                    d.pick(&[0xe47928, 0xffb533, 0xd9451d]),
                    6,
                );
            }
        }
    }
}

// A narrow strip of saffron-coloured flowers in the shelter of the wall.
// Keep the flowers on the uphill side of the lip so the gardener can reach.
fn border(b: &mut Paint, d: &mut Dice, center: P, span: f32) {
    let at_bank = |t: f32| at(center + p(0.172 * (PI * t).sin(), span * (t - 0.5)));
    let blocks = (span / 0.41).ceil() as i32;
    for k in 0..blocks {
        let (a, c) = (
            at_bank(k as f32 / blocks as f32),
            at_bank((k + 1) as f32 / blocks as f32),
        );
        b.slab(
            (a + c) * 0.5 + Y * 0.027,
            (c - a) * 0.982,
            X * 0.19,
            Y * d.between(0.19, 0.29),
            d.pick(MASONRY),
        );
    }
    let first = b.len();
    for _ in 0..(span * 8.) as i32 {
        let edge = at_bank(d.r());
        let root = at(p(edge.x - d.between(0.12, 0.39), edge.z));
        let top = root
            + v(
                d.between(-0.13, 0.13),
                d.between(0.28, 0.63),
                d.between(-0.096, 0.096),
            );
        b.face(
            &[
                root - Z * 0.017,
                top - Z * 0.008,
                top + Z * 0.008,
                root + Z * 0.017,
            ],
            &[0x365334, LEAF, LEAF, 0x354725],
            X,
        );
        for i in 0..7 {
            let dir = radial(i as f32 * 2.4);
            let foot = root - Y * 0.024;
            let mid = foot + dir * 0.114 + Y * 0.213;
            let w = dir.cross(Y) * 0.064;
            b.face(
                &[
                    foot,
                    mid + w,
                    mid + Y * d.between(0.046, 0.17) + dir * 0.11,
                    mid - w,
                ],
                &[0x364523, 0x527545, 0xa1b344, 0x688038],
                Y,
            );
        }
        let col = d.pick(&[0xf58831, CREAM, GOLD, 0xffb33d, ROSE]);
        for i in 0..6 {
            let u = radial(i as f32 * PI / 3.);
            let w = u.cross(Y) * 0.029;
            let tip = top + u * 0.081 + Y * (0.024 + u.x * 0.044);
            b.face(
                &[top, tip - w, tip + u * 0.027, tip + w],
                &[0xb74423, col, tint(col, 1.19), col],
                Y,
            );
        }
    }
    b.wind_from_site(first, -COUNTRY);
}

fn yards(b: &mut Paint, d: &mut Dice, m: &Layout) {
    // Fit the bounded kitchen beds to free shelves beside real plots. Refuse
    // a footprint that would occupy a door, a well apron or a worn lane.
    let mut beds = Vec::<P>::new();
    let mut borders = 0;
    for (i, site) in terrain::plots(m.seed).iter().enumerate() {
        if beds.len() >= 9 {
            break;
        }
        let door = terrain::door(m.seed, i);
        let side = if door.x >= site.center.x { -1. } else { 1. };
        let flower = borders < 3 && i % 2 == 1;
        let offset = if flower { 0.88 } else { 1.69 };
        let q = site.center + p(side * (site.half.x + offset), 0.);
        let bed = p(q.x, q.z + COUNTRY);
        if q.x.abs() > BANK - 1.75
            || !(SOUTH + 2. ..MEADOW_EDGE - 2.).contains(&bed.z)
            || (bed.z + 40.).abs() < 3.
            || bed.dist(STALL) < 3.65
            || bed.dist(WELL) < 3.35
            || beds.iter().any(|&a| a.dist(q) < 3.12)
        {
            continue;
        }
        let extent = if flower { p(0.67, 1.18) } else { p(1.41, 0.83) };
        let clear = [-1., 0., 1.].into_iter().all(|u| {
            [-1., 0., 1.].into_iter().all(|v| {
                let a = q + p(u * extent.x, v * extent.z);
                doorstep_gap(m.seed, a) > 0.14
                    && terrain::wear(m.seed, a) < 0.24
                    && !m.blocks.iter().any(|block| block.contains(a, 0.14))
                    && (wire::ground(a.x, a.z) - wire::ground(q.x, q.z)).abs() < 0.43
            })
        });
        if !clear {
            continue;
        }
        if flower {
            border(b, d, bed, 1.72);
            borders += 1;
        } else if beds.len() - borders < 6 {
            let col = d.pick(&[0x788937, 0x5c893e, 0x739435, 0x537d3d, 0x708d44, 0x66843a]);
            garden(b, d, bed, col);
        } else {
            continue;
        }
        beds.push(q);
    }
    // Dapple the road edges with grouped tufts. Leave scuffs and broken
    // gravel in the wheel tracks where the grass has worn away.
    let first = b.len();
    for _ in 0..3100 {
        let z = d.between(-76., -41.72);
        let x = lane(z) + d.between(-10., 10.);
        let a = p(x, z);
        if doorstep_gap(m.seed, world(a)) < 0.25
            || m.blocks
                .iter()
                .any(|blk| blk.contains(p(a.x, a.z - COUNTRY), 0.08))
        {
            continue;
        }
        let pos = at(a);
        let edge = terrain::wear(m.seed, world(a));
        if edge > 0.46 {
            if (a.z + 54.).abs() < 3.6 || d.r() < 0.24 {
                continue;
            }
            let r = d.between(0.017, 0.113);
            let u = radial(d.r() * TAU) * r;
            let w = u.cross(Y) * d.between(0.41, 0.88);
            let stone = pos + Y * 0.009;
            let col = d.pick(&[0xb28354, 0xe6bd8b, 0x997250, 0xc19259]);
            b.face(
                &[stone + u, stone + w, stone - u, stone - w],
                &[col, tint(col, 0.85), col, tint(col, 1.05)],
                Y,
            );
        } else {
            let clump = d.between(0.057, 0.21) * (0.91 + (x * 1.47 + z * 1.38).sin() * 0.29);
            let col = d.pick(&[0xb7c75b, 0xb9bd3e, 0x9db746, 0x99b86b, 0xc3c655]);
            for _ in 0..6 {
                let q = at(a + p(d.between(-0.095, 0.095), d.between(-0.097, 0.097))) - Y * 0.015;
                let axis = radial(d.r() * TAU);
                let tip = q + (Y * d.between(0.59, 1.25) + axis * 0.65 - X * 0.28) * clump;
                let u = axis.cross(Y) * 0.026;
                b.face(&[q - u, q + u, tip], &[0x425327, 0x667235, col], Y);
            }
        }
    }
    b.wind_from_site(first, -COUNTRY);
}

// The last two kitchen yards open onto the field. Continue the meadow's
// gusts and growing conditions up to the foot traffic near the millrace.
fn verge(b: &mut Paint, d: &mut Dice, m: &Layout) {
    let trail = wire::country::trail(wire::region::MILL_END);
    for i in 0..1850 {
        let span = if i < 1480 { BANK } else { 8. };
        let a = p(d.between(-span, span), d.between(-37.95, MEADOW_EDGE));
        let world = p(a.x, a.z - COUNTRY);
        let gap = (a.z + 38.).min(doorstep_gap(m.seed, world));
        if gap < 0.24
            || wire::MILL_RACE.contains(world, 0.57)
            || m.blocks.iter().any(|blk| blk.contains(world, 0.22))
        {
            continue;
        }
        let P { x, z } = world;
        let wave =
            (0.61 * x + 0.94 * z + (x * 0.51).sin() * 2.4).sin() * (z * 0.33 - x * 0.17).cos();
        let t = field_weight(a.z);
        let edge = (1. - terrain::wear(m.seed, world)) * 2.36 * (1. - t)
            + (x - trail).abs() * t
            + wave * 0.23;
        if edge < d.between(0.72, 1.59) {
            if d.r() < 0.37 {
                let q = at(a) + Y * 0.008;
                let r = radial(d.r() * TAU) * d.between(0.019, 0.089);
                let w = r.cross(Y) * 0.73;
                b.face(
                    &[q - r, q + w, q + r, q - w],
                    &[0x946949, 0xc4a579, 0xd9b482, 0x996848],
                    Y,
                );
            }
            continue;
        }
        let (wet, _) = super::wild::growth(m.seed, x, z);
        let growth = (0.3 + wet * 0.64 + wave * 0.37).clamp(0.08, 1.);
        let length = growth * d.between(0.23, 0.85) * (edge - 0.55).min(1.) * (0.54 + 0.46 * t);
        let length = length.min((gap - 0.155) * 0.81);
        let green = tint(mix(0xc3bf54, 0x50834a, wet), d.between(0.87, 1.15));
        let tip = mix(green, 0xffdf80, (wave - 0.28) * 1.26);
        for _ in 0..4 {
            let axis = radial(d.r() * TAU);
            let q = at(a + p(axis.x, axis.z) * d.between(0.015, 0.13)) - Y * 0.02;
            let width = axis.cross(Y) * d.between(0.018, 0.087);
            let top = q + (Y * d.between(0.75, 1.16) + X * 0.18 + axis * 0.58) * length;
            let first = b.len();
            b.face(
                &[q - width, q + width, top],
                &[tint(green, 0.49), tint(green, 0.7), tip],
                Y,
            );
            b.breeze_from(first + 2, length * 1.56);
        }
    }
}

#[test]
fn field_reaches_both_sides_of_the_exit_without_growing_through_the_steps() {
    let mut b = Paint::default();
    let m = Layout {
        seed: 7,
        ..Default::default()
    };
    verge(&mut b, &mut Dice(stream(m.seed, 417)), &m);
    let mut sides = [0; 2];
    for &[x, y, z] in &b.points {
        let q = p(x, -z - COUNTRY);
        if y <= wire::ground(x, q.z) + 0.055 {
            continue;
        }
        assert!(!wire::MILL_RACE.contains(q, 0.));
        assert!(doorstep_gap(m.seed, q) >= 0.);
        if x.abs() < 6. && -z > MEADOW_EDGE - 2. {
            sides[usize::from(x > 0.)] += 1;
        }
    }
    assert!(sides.iter().all(|n| *n > 30), "exit blades {sides:?}");
}

#[test]
fn slope_follows_authoritative_triangles() {
    let mut b = Paint::default();
    hillside(&mut b, 7);
    let positions = &b.points;
    let cells = 2. * BANK * (MEADOW_EDGE - SOUTH) / SPACING.powi(2);
    assert_eq!(positions.len(), cells as usize * 6);
    for face in positions.chunks_exact(3) {
        let center = face.iter().map(|v| Vec3::from_array(*v)).sum::<Vec3>() / 3.;
        let error = (center.y - ground(center.x, -center.z)).abs();
        assert!(
            error < 0.0001,
            "village surface at {center:?} misses ground by {error} m"
        );
    }
}

#[test]
fn settlement_triangle_budget() {
    for seed in [7, 42, 93] {
        let mesh = build(&Layout {
            seed,
            blocks: terrain::plots(seed).to_vec(),
            ..Default::default()
        });
        let count = mesh.indices.len() / 3;
        assert!(
            count <= 65_000,
            "village mesh has {count} triangles for seed {seed}"
        );
    }
}
