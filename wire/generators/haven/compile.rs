//! Rank connected land units by water, relief and access. Only the finished
//! two-metre bed and the two ecological masks are needed in play.
use std::{cmp::Reverse, collections::BinaryHeap};
use wire::{
    P, country,
    haven::{BANK_SIDE, MASK_SIDE},
    p, region,
    valley::PAGES,
};

#[path = "../basin/flow.rs"]
mod flow;

#[derive(Clone, Copy)]
struct Sample {
    h: f32,
    climate: f32,
}

fn elevation(seed: u64, q: P) -> f32 {
    region::source_sample(seed, q.x, q.z)
}

fn water(seed: u64, q: P) -> f32 {
    country::moisture(seed, q.x, q.z)
}

fn ease(t: f32) -> f32 {
    let t = t.clamp(0., 1.);
    t * t * (3. - 2. * t)
}

fn offset(i: usize, side: usize, step: f32) -> P {
    let c = (side / 2) as f32;
    p(i.rem_euclid(side) as f32 - c, (i / side) as f32 - c) * step
}

// At a hollow, prefer a low centre surrounded by a high continuous rim.
// A low outlet matters more than one tall bluff. Rank the whole apron so
// the bank meets the original terrain without a cliff on its far side.
fn catchment(seed: u64) -> (P, f32, f32) {
    let mut best = f32::NEG_INFINITY;
    let mut result = None;
    for side in [-1., 1.] {
        for x in (244..=292).step_by(4) {
            for z in (-108..=-76).step_by(4) {
                let q = p(side * x as f32, z as f32);
                let base = elevation(seed, q);
                let mut low = f32::INFINITY;
                let mut high = f32::NEG_INFINITY;
                let mut sum = 0.;
                for (dx, dz) in [(1., 0.), (0.92, 0.38), (0.71, 0.71), (0.38, 0.92)] {
                    for dir in [p(dx, dz), p(dz, -dx), p(-dx, -dz), p(-dz, dx)] {
                        let h = elevation(seed, q + dir * 36.);
                        low = low.min(h);
                        high = high.max(h);
                        sum += h;
                    }
                }
                let moisture = water(seed, q);
                let score =
                    low - base + 0.32 * (sum / 16. - base) - 0.39 * (high - low) + 1.6 * moisture;
                if score > best {
                    best = score;
                    let level = (base + 0.45).min(low - 0.19);
                    let radius = 22. + (2.5 * moisture + (low - base).clamp(0., 1.)).min(3.);
                    result = Some((q, level, radius));
                }
            }
        }
    }
    result.unwrap()
}

fn bank(seed: u64, pond: P, level: f32, radius: f32, out: &mut Vec<u8>) {
    for i in 0..BANK_SIDE * BANK_SIDE {
        let d = offset(i, BANK_SIDE, 2.);
        let q = pond + d;
        let h = elevation(seed, q);
        let distance = d.len();
        // Higher ground intrudes as headlands. Lower, wetter ground floods.
        let inlet = ((level - h) * 1.45 + 6.5 * (water(seed, q) - 0.45)).clamp(-3.25, 3.25);
        let shore = distance - radius - inlet;
        let bed = level + (shore * 0.116).clamp(-0.79, 0.87);
        let outer = radius * 1.30 + 1.7;
        let blend = ease((distance - outer) / (44. - outer));
        let delta = ((bed - h) * (1. - blend) * 1000.).round();
        assert!(delta.abs() < 32767.);
        out.extend((delta as i16).to_le_bytes());
        out.push((ease(1. - shore / 11.) * 255.).round() as u8);
    }
}

// The north headland of a crop plot must meet the existing cartway.
// Favour low grades and soil that retains water without becoming boggy.
fn farm(seed: u64) -> P {
    let mut plots = Vec::new();
    const W: usize = 77;
    for side in [-1., 1.] {
        // Run the basin compiler's three storms on each shoulder, with
        // a 16 m halo. Inputs come from land, never a previous release.
        let grid: Vec<_> = (0..W * 37)
            .map(|i| {
                let q = p(
                    side * (20. + (i % W) as f32 * 2.),
                    -360. + (i / W) as f32 * 2.,
                );
                Sample {
                    h: elevation(seed, q),
                    climate: water(seed, q),
                }
            })
            .collect();
        let soil = flow::history(&grid, W, seed);
        for x in (128usize..=136).step_by(8) {
            let center = p(side * x as f32, -324.);
            let mut cost = x as f32 * 0.045;
            for col in ((x - 52) / 2..=(x + 12) / 2).step_by(4) {
                for row in (8..=28).step_by(5) {
                    let i = row * W + col;
                    let h = grid[i].h;
                    let grade = (grid[i + 1].h - h).hypot(grid[i + W].h - h) * 0.5;
                    let damp = grid[i].climate + soil[i].change();
                    cost += grade * grade * 10. + (damp - 0.58).abs();
                }
            }
            plots.push((cost, center));
        }
    }
    plots
        .into_iter()
        .min_by(|a, b| a.0.total_cmp(&b.0))
        .unwrap()
        .1
}

// Allocate the two shoulders together so a lush, gently sloping plot
// cannot be awarded twice. Score whole stands, not single wet pixels.
fn shoulders(seed: u64) -> (P, P) {
    let mut best = f32::NEG_INFINITY;
    let mut pair = (P::default(), P::default());
    for side in [-1., 1.] {
        let mut sites = [(f32::NEG_INFINITY, P::default()); 2];
        for (i, (score, center)) in sites.iter_mut().enumerate() {
            for x in [188., 208., 228.] {
                for z in [-192., -206., -218.] {
                    let q = p(if i == 0 { side * x } else { -side * x }, z);
                    let mut value = 0.;
                    for k in 0..49 {
                        let a = q + offset(k, 7, 28.);
                        let h = elevation(seed, a);
                        let slope = (h - elevation(seed, a + p(8., 0.)))
                            .hypot(h - elevation(seed, a + p(0., 8.)))
                            / 8.;
                        let wet = water(seed, a);
                        value += if i == 0 {
                            wet - 0.016 * h
                        } else {
                            1. - wet - 3.2 * slope
                        };
                    }
                    if value > *score {
                        *score = value;
                        *center = q;
                    }
                }
            }
        }
        let score = sites[0].0 + sites[1].0;
        if score > best {
            best = score;
            pair = (sites[0].1, sites[1].1);
        }
    }
    pair
}

// Least-cost distance across an eight-neighbour grid. Wet gullies let
// woodland spread. Slopes and saturation interrupt dry pasture.
fn habitat(seed: u64, centre: P, forest: bool, out: &mut Vec<u8>) {
    const N: usize = MASK_SIDE * MASK_SIDE;
    let cells: [(f32, f32); N] = std::array::from_fn(|i| {
        let q = centre + offset(i, MASK_SIDE, 8.);
        (elevation(seed, q), water(seed, q))
    });
    let mut distance = [u32::MAX; N];
    distance[N / 2] = 0;
    let mut queue = BinaryHeap::from([Reverse((0u32, N / 2))]);
    while let Some(Reverse((cost, i))) = queue.pop() {
        if cost > distance[i] {
            continue;
        }
        let (x, z) = (i % MASK_SIDE, i / MASK_SIDE);
        for row in z.saturating_sub(1)..=(z + 1).min(MASK_SIDE - 1) {
            for col in x.saturating_sub(1)..=(x + 1).min(MASK_SIDE - 1) {
                let next = row * MASK_SIDE + col;
                if next == i {
                    continue;
                }
                let step = if row == z || col == x {
                    8.
                } else {
                    8. * std::f32::consts::SQRT_2
                };
                let rise = (cells[i].0 - cells[next].0).abs();
                let wet = (cells[i].1 + cells[next].1) * 0.5;
                let travel = if forest {
                    step * (1.31 - 0.73 * wet) + rise * 0.38
                } else {
                    step * (0.67 + 0.56 * wet) + rise * 1.35
                };
                let arrival = cost + (travel * 100.).round() as u32;
                if arrival < distance[next] {
                    distance[next] = arrival;
                    queue.push(Reverse((arrival, next)));
                }
            }
        }
    }
    for (i, cost) in distance.into_iter().enumerate() {
        let d = offset(i, MASK_SIDE, 8.);
        let q = centre + d;
        let border = ease((144. - d.x.abs().max(d.z.abs())) / 22.)
            * ease((q.z + 298.) / 18.)
            * ease((-119. - q.z) / 24.);
        let reach = if forest { 158. } else { 149. };
        out.push((255. * ease((reach - cost as f32 * 0.01) / 55.) * border).round() as u8);
    }
}

pub fn page(seed: u64, out: &mut Vec<u8>) {
    let (pond, y, r) = catchment(seed);
    let plot = farm(seed);
    let (forest, plain) = shoulders(seed);
    for value in [
        pond.x, pond.z, y, r, forest.x, forest.z, plain.x, plain.z, plot.x, plot.z,
    ] {
        assert!(value.is_finite());
        out.extend(value.to_le_bytes());
    }
    habitat(seed, forest, true, out);
    habitat(seed, plain, false, out);
    bank(seed, pond, y, r, out);
}

pub fn build() {
    let mut bytes = b"MILLn001".to_vec();
    for seed in 0..PAGES {
        page(seed as u64, &mut bytes);
    }
    bytes.extend(blake3::hash(&bytes).as_bytes());
    assert_eq!(bytes.len(), 283336);
    std::fs::write(std::env::args().nth(1).unwrap(), bytes).unwrap();
}

#[test]
fn every_valley_page_separates_habitats_and_keeps_the_pond_inside_its_banks() {
    for seed in 0..PAGES as u64 {
        let site = wire::haven::site(seed);
        assert!(site.pond.x.abs() >= 244. && site.pond.x.abs() <= 292.);
        assert!(site.field(site.farm));
        assert!(!site.field(p(site.farm.x, -300.)));
        assert_eq!(site.forest(site.forest), 1.);
        assert_eq!(site.plain(site.plain), 1.);
        assert!(site.forest.dist(site.plain) > 288.);
        for q in [site.farm, wire::START, site.pond, p(0., -300.)] {
            assert_eq!(site.forest(q) + site.plain(q), 0.);
        }
        for i in 0..BANK_SIDE * BANK_SIDE {
            let delta = offset(i, BANK_SIDE, 2.);
            let q = site.pond + delta;
            let h = elevation(seed, q);
            let floor = site.ground(q, h);
            let depth = site.water_y - floor;
            if delta.len() < site.radius - 4. {
                assert!((0.0..0.8).contains(&depth));
                assert_eq!(site.wet(q), 1.);
            } else if (site.radius + 4. ..=site.radius * 1.3).contains(&delta.len()) {
                assert!(depth < 0.);
            } else if delta.len() >= 44. {
                assert_eq!(floor, h);
                assert_eq!(site.wet(q), 0.);
            }
        }
    }
}
