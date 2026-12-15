//! Public works follow the same resolved footprints as the authority.
use lab_paint::*;
use std::f32::consts::{PI, TAU};
use wire::{
    P, inlet, p, stream,
    terrain::{format::DECK_HALF, town},
};

const MASONRY: &[u32] = &[0x948678, 0x9d8f7a, 0xb09979, 0xc0ae91, 0x807a70];
const TIMBER: u32 = 0x673c2a;

pub(super) fn build(seed: u64) -> Paint {
    let mut b = Paint::default();
    cobbles(seed, &mut b, &mut Dice(stream(seed, 0x70617665)));
    well(seed, &mut b, &mut Dice(stream(seed, 0x77656c6c)));
    let first = b.len();
    market(seed, &mut b, &mut Dice(stream(seed, 0x7374616c6c)));
    // Keep the sales counter facing the public unloading point.
    let stand = inlet::site(seed).market;
    if town::stall(seed).x < stand.x {
        for (q, n) in b.points[first..].iter_mut().zip(&mut b.normals[first..]) {
            q[0] = 2. * stand.x - q[0];
            q[2] = -2. * stand.z - q[2];
            n[0] = -n[0];
            n[2] = -n[2];
        }
    }
    bridge(seed, &mut b, &mut Dice(stream(seed, 0x7370616e)));
    if let Some(history) = town::history(seed) {
        for &parcel in &history.holdings {
            cultivate(seed, &mut b, history, parcel);
        }
    }
    b
}

/// Stakes survive the lease. The gate and the measured depth of the parcel
/// determine the direction of the rows and leave a clear carrying lane.
/// Last season's sacks per square metre stand in for current plant vigour.
fn cultivate(seed: u64, b: &mut Paint, history: &town::History, field: town::Holding) {
    let household = history.households[field.tenant];
    let working = field.tended(&history.households);
    let years =
        (history.generations.len() as u16 - u16::from(household.founded)) * town::COHORT_YEARS;
    let age = (f32::from(years) / 80.).min(1.);
    let neglect = if working {
        0.
    } else {
        (0.5 + 0.16 * f32::from(household.vacant_for)).min(1.)
    };
    let row = (field.center - field.gate).unit();
    let side = p(-row.z, row.x);
    let half = field.half.dot(row).abs();
    let span = field.half.dot(side).abs();
    let key = stream(
        seed,
        (u64::from(field.center.x.to_bits()) << 32) | u64::from(field.center.z.to_bits()),
    );
    let yield_m2 = (f32::from(field.harvest) / (4. * span * half)).min(1.);
    let soil = inlet::soil(seed, field.center);
    let timber = mix(0xa27146, 0x786d5f, age * 0.64 + neglect);
    b.surface(4);
    b.exposure(0.43, soil.moisture, age);
    for sign in [-1., 1.] {
        let start = at(
            seed,
            field.center - row * (half - 0.16) + side * (0.68 * sign),
        );
        let lean = v(side.x, 0., side.z) * (sign * (0.028 + neglect * 0.21));
        b.spar(
            start - Y * 0.06,
            start + lean + Y * (0.43 - 0.25 * neglect),
            0.041,
            0.027,
            timber,
            4,
        );
    }
    if !working {
        return;
    }
    b.surface(0);
    let loam = mix(0x926438, 0x563e30, soil.moisture);
    let per_side = if span > 2.21 { 2 } else { 1 };
    let spacing = (span - 0.59) / per_side as f32;
    let extent = half - 0.25;
    let count = (2. * extent / 0.54).round() as usize;
    let step = 2. * extent / count as f32;
    for i in 0..2 * per_side {
        let outward = if i % 2 == 0 { side } else { side * -1. };
        let origin = field.center + outward * (0.53 + (0.5 + (i / 2) as f32) * spacing);
        let width = (spacing * 0.43).min(0.36);
        let bank = |station: usize| {
            let q = origin + row * (step * station as f32 - extent);
            let lip = if station == 0 || station == count {
                -0.012
            } else {
                0.069
            };
            [
                at(seed, q - side * width) - Y * 0.014,
                at(seed, q) + Y * lip,
                at(seed, q + side * width) - Y * 0.014,
            ]
        };
        let row_key = stream(key, i as u64);
        let mut prev = bank(0);
        for j in 0..count {
            let next = bank(j + 1);
            let mut d = Dice(stream(row_key, j as u64));
            let top = tint(loam, d.between(0.94, 1.08));
            let dark = tint(loam, 0.63);
            for k in [0, 2] {
                b.face(
                    &[prev[k], prev[1], next[1], next[k]],
                    &[dark, top, top, dark],
                    Y,
                );
            }
            prev = next;
            let q = origin
                + row * (step * (j as f32 + d.between(0.4, 0.6)) - extent)
                + side * d.between(-0.06, 0.06);
            let wet = inlet::soil(seed, q).moisture;
            let size = (0.63 + 0.41 * yield_m2) * d.between(0.83, 1.05);
            greens(b, at(seed, q), wet, size, &mut d);
        }
    }
}

// Broad low rosettes in the wetter ground, upright narrow leaves on the
// drier rows. Only the blades bend. Their cut ends stay in the earth.
fn greens(b: &mut Paint, root: Vec3, wet: f32, size: f32, d: &mut Dice) {
    let hue = mix(0x9ca54f, 0x548561, wet);
    let stem = mix(0x795135, 0xb96544, d.r());
    let phase = TAU * d.r();
    for k in 0..4 {
        let axis = radial(phase + 2.4 * k as f32);
        let half = axis.cross(Y) * ((0.041 + 0.069 * wet) * size);
        let reach = (0.115 + 0.123 * wet) * size;
        let up = (0.39 - 0.14 * wet) * size * d.between(0.86, 1.18);
        let mid = root + axis * (reach * 0.52) + Y * (up * 0.71);
        let tip = root + axis * reach + Y * up;
        let first = b.len();
        b.face(
            &[root, mid - half, tip, mid + half],
            &[stem, tint(hue, 0.71), tint(hue, 1.31), hue],
            Y,
        );
        b.breeze_from(first + 1, 0.12 * size);
    }
}

#[test]
fn the_lease_controls_growth_and_the_gate_stays_open() {
    let mut checked = 0;
    for &seed in wire::worlds::installed() {
        let Some(ledger) = town::history(seed) else {
            continue;
        };
        for &field in &ledger.holdings {
            let garden = |ledger: &town::History| {
                let mut b = Paint::default();
                cultivate(seed, &mut b, ledger, field);
                b
            };
            let b = garden(ledger);
            let working = field.tended(&ledger.households);
            assert_eq!(b.colors.iter().any(|vertex| vertex[3] < 1.), working);
            let row = (field.center - field.gate).unit();
            let side = p(-row.z, row.x);
            for &[x, y, z] in &b.points {
                let q = p(x, -z);
                let a = q - field.center;
                assert!(
                    a.x.abs() < field.half.x && a.z.abs() < field.half.z && y.is_finite(),
                    "plant outside lease on {seed} at {q:?}"
                );
                assert!(
                    a.dot(side).abs() > 0.50,
                    "blocked garden path on {seed} at {q:?}"
                );
            }
            if working {
                // Hold harvest and soil constant. Losing the gardener alone
                // removes the live rows but leaves a trace at the entrance.
                let mut vacant = ledger.clone();
                vacant.households[field.tenant].residents = 0;
                let abandoned = garden(&vacant);
                assert!(abandoned.len() > 0 && abandoned.len() < b.len());
                assert!(abandoned.colors.iter().all(|c| c[3] == 1.));
                checked += 1;
            }
        }
    }
    assert!(checked > 0, "no tended parcel across the town bank");
}

fn mix(a: u32, b: u32, t: f32) -> u32 {
    let s = t.clamp(0., 1.);
    let blend = |i: u32| {
        let channel = |c: u32| ((c >> i) & 255u32) as f32;
        (channel(a) * (1. - s) + channel(b) * s) as u32
    };
    blend(16) << 16 | blend(8) << 8 | blend(0)
}

fn at(seed: u64, a: P) -> Vec3 {
    v(a.x, town::height(seed, a), a.z)
}

fn radial(a: f32) -> Vec3 {
    v(a.cos(), 0., a.sin())
}

/// Long beams carry the boards between two stone abutments, with a
/// knee brace at each bank. There are no false piles in the current.
fn bridge(seed: u64, b: &mut Paint, d: &mut Dice) {
    let s = inlet::site(seed);
    let deck = town::bridge(seed);
    let run = v(s.across.x, 0., s.across.z);
    let across = run.cross(Y);
    let half = deck.half.x.max(deck.half.z);
    let origin = v(s.bridge.x, deck.top, s.bridge.z);
    let boards = (half * 2. / 0.254).round() as usize;
    let step = half * 2. / boards as f32;
    b.surface(4);
    b.exposure(0.08, 0.21, 0.6);
    for i in 0..boards {
        let center = origin + run * ((i as f32 + 0.5) * step - half);
        b.slab(
            center - Y * 0.0625,
            run * (step - 0.004),
            across * (2. * DECK_HALF),
            Y * 0.125,
            tint(0x9a6845, d.between(0.82, 1.13)),
        );
        for sign in [-1., 1.] {
            let q = center + across * (sign * 1.30);
            b.face(
                &[
                    q + Y * 0.002 - run * 0.021 - across * 0.022,
                    q + Y * 0.002 + run * 0.021 - across * 0.022,
                    q + Y * 0.002 + run * 0.021 + across * 0.022,
                    q + Y * 0.002 - run * 0.021 + across * 0.022,
                ],
                &[0x493930],
                Y,
            );
        }
    }
    b.exposure(0.4, 0.42, 0.);
    for off in [-1.3, 0., 1.3] {
        b.slab(
            origin + across * off - Y * 0.28,
            run * (half * 2.),
            across * 0.19,
            Y * 0.31,
            TIMBER,
        );
    }
    for sign in [-1., 1.] {
        let end = origin + run * (sign * (half - 0.24));
        let mut bed = deck.top - 0.77;
        for side in [-1., 0., 1.] {
            let a = end + across * (side * 1.59) - run * (sign * 0.21);
            bed = bed.min(town::height(seed, p(a.x, a.z)) - 0.14);
        }
        b.surface(3);
        let courses = ((deck.top - 0.13 - bed) / 0.31).ceil() as usize;
        for tier in 0..courses {
            let height = deck.top - 0.13 - (tier as f32 + 0.5) * 0.31;
            let count = 4 + tier % 2;
            let w = 3.26 / count as f32;
            for k in 0..count {
                let a = end + Y * (height - end.y) + across * ((k as f32 + 0.5) * w - 1.63);
                b.slab(
                    a,
                    across * (w - 0.009),
                    run * 0.48,
                    Y * 0.308,
                    d.pick(MASONRY),
                );
            }
        }
        b.surface(4);
        for side in [-1., 1.] {
            let a = end + across * (side * 1.3);
            b.beam(
                a - Y * 0.77,
                a - run * (sign * 0.96) - Y * 0.39,
                0.18,
                TIMBER,
            );
        }
    }
    let bays = (half / 0.94).ceil() as usize;
    for rail in town::rails(seed) {
        let top = v(rail.center.x, rail.top, rail.center.z);
        b.exposure(0.13, 0.19, 0.5);
        b.surface(4);
        b.slab(
            top - Y * 0.054,
            run * (half * 2.),
            across * 0.16,
            Y * 0.108,
            0x965636,
        );
        b.slab(
            top - Y * 0.595,
            run * (half * 2.),
            across * 0.092,
            Y * 0.11,
            TIMBER,
        );
        b.surface(8);
        for j in 0..=bays {
            let a = top + run * ((2. * j as f32 / bays as f32 - 1.) * (half - 0.082));
            b.slab(
                a - Y * 0.56,
                run * 0.15,
                across * 0.14,
                Y * 1.12,
                tint(TIMBER, d.between(0.96, 1.16)),
            );
            b.surface(0);
            b.slab(
                a - Y * 0.208,
                run * 0.154,
                across * 0.157,
                Y * 0.067,
                0x51615b,
            );
            b.surface(8);
        }
    }
}

fn cobbles(seed: u64, b: &mut Paint, d: &mut Dice) {
    b.surface(11);
    let well = inlet::site(seed).well;
    for row in 0..12 {
        let r = 1.01 + row as f32 * 0.31;
        let n = (TAU * r / 0.52) as i32;
        let phase = d.r();
        for i in 0..n {
            let angle = (i as f32 + phase) * TAU / n as f32;
            let half = PI / n as f32;
            let mid = well + p(angle.cos(), angle.sin()) * r;
            let traffic = town::wear(seed, mid);
            if !town::inside(seed, mid)
                || inlet::water(seed, mid).is_some()
                || town::bridge(seed).contains(mid, 0.32)
                || town::plots(seed).iter().any(|lot| lot.contains(mid, 0.28))
                || town::history(seed).is_some_and(|h| {
                    h.holdings.iter().any(|parcel| {
                        let delta = mid - parcel.center;
                        delta.x.abs() < parcel.half.x + 0.36 && delta.z.abs() < parcel.half.z + 0.36
                    })
                })
                || row > 1 && d.r() > (1. - row as f32 * 0.105 + traffic * 0.6).clamp(0., 1.)
            {
                continue;
            }
            let c = d.pick(&[0xc2a17d, 0xae8868, 0xb39170, 0xc9aa86, 0xa88c73]);
            let corner = |dr: f32, da: f32| {
                let a = angle + half * da;
                at(seed, well + p(a.cos(), a.sin()) * (r + dr)) + Y * 0.016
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
            b.exposure(
                0.09,
                wet.max(inlet::soil(seed, mid).moisture * 0.48),
                traffic,
            );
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

fn well(seed: u64, b: &mut Paint, d: &mut Dice) {
    b.surface(3);
    let q = at(seed, inlet::site(seed).well);
    b.exposure(0.21, 0.35, 0.3);
    b.spar(q - Y * 0.72, q - Y * 0.018, 0.915, 0.923, 0x645645, 14);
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
    b.surface(8);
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
    b.surface(0);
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

fn market(seed: u64, b: &mut Paint, d: &mut Dice) {
    let q = at(seed, inlet::site(seed).market);
    b.surface(7);
    b.exposure(0., 0.02, 0.04);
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
    b.surface(8);
    for side in [-1., 1.] {
        let u = 0.5 + side * 0.42;
        for t in [0.115, 0.885] {
            let top = cloth(t, u);
            let foot = at(seed, p(top.x, top.z));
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
    b.surface(4);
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
    b.surface(0);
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
