//! Reverse Dijkstra over foot clearances. The bay and shared yards set
//! demands on the ground. No tour, player input or cached solution exists
//! here. Routes only influence the pedestrians choosing to use them.
//! https://www.redblobgames.com/pathfinding/tower-defense/
use std::{
    cmp::Reverse,
    collections::{BTreeMap, BinaryHeap},
};
use wire::{
    P, harbor, inlet,
    lanes::*,
    p, port, stream,
    terrain::{self, town},
    valley,
};
#[path = "cartway.rs"]
mod cartway;
#[path = "households.rs"]
mod households;

#[derive(Clone, Copy)]
struct Floor {
    h: f32,
    walk: bool,
    wear: f32,
    deck: bool,
    tree: bool,
}

fn bounds(seed: u64) -> Grid {
    let site = inlet::site(seed);
    let mut lo = site.market;
    let mut hi = site.market;
    for q in town::route(seed)
        .iter()
        .copied()
        .chain((0..town::plots(seed).len()).map(|i| town::door(seed, i)))
        .chain([
            town::stall(seed) - p(14., 14.),
            town::stall(seed) + p(14., 14.),
            site.well,
            site.beacon,
            site.bridge,
            harbor::pier(seed).center,
        ])
    {
        lo = p(lo.x.min(q.x), lo.z.min(q.z));
        hi = p(hi.x.max(q.x), hi.z.max(q.z));
    }
    // Allow space for the headland's foundations and a passing pair.
    let margin = port::LIGHT_HALF + 3.;
    let west = ((lo.x - margin) / STEP).floor() as i16;
    let north = ((hi.z + margin) / STEP).ceil() as i16;
    Grid {
        west,
        north,
        width: (((hi.x + margin) / STEP).ceil() - f32::from(west)) as usize + 1,
        depth: (f32::from(north) - ((lo.z - margin) / STEP).floor()) as usize + 1,
    }
}

fn obstacles(seed: u64, a: P, b: P, margin: f32) -> Vec<wire::Block> {
    // A settlement can be on any shore. Exclude distant masonry once,
    // before rasterising the local foot clearances.
    let mid = (a + b) * 0.5;
    let half = (b - a) * 0.5;
    port::buildings(seed)
        .iter()
        .chain(valley::walls(seed))
        .filter(|wall| {
            let delta = wall.center - mid;
            delta.x.abs() <= wall.half.x + half.x.abs() + margin
                && delta.z.abs() <= wall.half.z + half.z.abs() + margin
        })
        .copied()
        .collect()
}

fn survey(seed: u64, grid: Grid) -> Vec<Floor> {
    let solids = obstacles(
        seed,
        grid.position(0),
        grid.position(grid.cells() - 1),
        0.51,
    );
    let slabs = [harbor::pier(seed), town::bridge(seed)];
    // Rasterize each trunk once. Its occupied ground can cross a tile seam.
    let mut trees = vec![false; grid.cells()];
    let (x0, z1) = wire::region::key(grid.position(0));
    let (x1, z0) = wire::region::key(grid.position(grid.cells() - 1));
    for x in x0 - 1..=x1 + 1 {
        for z in z0 - 1..=z1 + 1 {
            for t in wire::grove::trees(seed, (x, z)) {
                let pad = t.radius() + 0.55;
                let q = (t.pos - grid.position(0)) * (1. / STEP);
                let r = pad / STEP;
                for row in
                    (-q.z - r).ceil() as usize..=((-q.z + r).floor() as usize).min(grid.depth - 1)
                {
                    for col in
                        (q.x - r).ceil() as usize..=((q.x + r).floor() as usize).min(grid.width - 1)
                    {
                        let i = row * grid.width + col;
                        trees[i] |= t.pos.dist(grid.position(i)) < pad;
                    }
                }
            }
        }
    }
    (0..grid.cells())
        .map(|i| {
            let q = grid.position(i);
            let h = port::floor(seed, q);
            let deck = slabs.iter().any(|b| b.contains(q, 0.) && h == b.top);
            let dry = h > harbor::SEA + 0.23 && (deck || inlet::water(seed, q).is_none());
            let clear = dry
                && !trees[i]
                && !valley::works(seed, q)
                && !solids.iter().any(|b| b.contains(q, 0.51));
            let walk = clear
                && DIRECTIONS[..4].iter().all(|&(dx, dz)| {
                    let sample = q + p(dx as f32, -dz as f32) * 0.24;
                    (port::floor(seed, sample) - h).abs() < 0.28
                });
            Floor {
                h,
                walk,
                deck,
                tree: trees[i],
                wear: terrain::wear(seed, q)
                    .max(wire::tracks::wear(seed, q))
                    .clamp(0., 1.),
            }
        })
        .collect()
}

fn nearest(grid: Grid, at: P, open: impl Fn(usize) -> bool) -> usize {
    (0..grid.cells())
        .filter(|&i| open(i))
        .min_by(|&i, &j| {
            grid.position(i)
                .dist(at)
                .total_cmp(&grid.position(j).dist(at))
        })
        .expect("no connected dry land for the port")
}

fn field(area: Grid, grid: &[Floor], dest: usize) -> Vec<u8> {
    assert!(grid[dest].walk);
    let mut ways = vec![BLOCKED; grid.len()];
    let mut cost = vec![u32::MAX; grid.len()];
    let mut pending = BinaryHeap::new();
    pending.push(Reverse((0, dest)));
    ways[dest] = STOP;
    cost[dest] = 0;
    while let Some(Reverse((now, i))) = pending.pop() {
        if now > cost[i] {
            continue;
        }
        let dst = grid[i];
        for (turn, &(dx, dz)) in DIRECTIONS.iter().enumerate() {
            let Some(j) = area.neighbour(i, (-dx, -dz)) else {
                continue;
            };
            let src = grid[j];
            if !src.walk {
                continue;
            }
            let dist = if turn < 4 { 100 } else { 141 };
            if turn >= 4
                && [(-dx, 0), (0, -dz)]
                    .iter()
                    .any(|&d| !area.neighbour(i, d).is_some_and(|k| grid[k].walk))
            {
                continue;
            }
            let rise = dst.h - src.h;
            if src.deck != dst.deck && rise.abs() > 0.28 {
                continue;
            }
            let grade = rise.abs() / (STEP * dist as f32 * 0.01);
            if grade > 0.71 {
                continue;
            }
            let wear = (dst.wear + src.wear) * 0.5;
            // A climb costs more than descending the same ramp. Old paths
            // are compacted underfoot, so nearby errands share a street.
            let penalty = 1. + 1.75 * grade * grade + 0.9 * rise.max(0.) + 0.55 * (1. - wear);
            let price = now + (dist as f32 * penalty).round() as u32;
            if price < cost[j] {
                cost[j] = price;
                ways[j] = turn as u8;
                pending.push(Reverse((price, j)));
            }
        }
    }
    ways
}

struct Settlement {
    area: Grid,
    grid: Vec<Floor>,
    destinations: [usize; GOALS],
    addresses: Option<[u8; HOUSEHOLDS]>,
}

fn settlement(seed: u64) -> Settlement {
    let site = inlet::site(seed);
    let area = bounds(seed);
    let position = |i| area.position(i);
    let grid = survey(seed, area);
    let center = nearest(area, town::stall(seed), |i| grid[i].walk);
    assert!(
        position(center).dist(town::stall(seed)) < 0.45,
        "page {seed} market"
    );
    let reachable = field(area, &grid, center);
    let clear = |i: usize| reachable[i] != BLOCKED;
    let near = |at: P, radius: f32| {
        let i = nearest(area, at, clear);
        let d = position(i).dist(at);
        assert!(
            d <= radius,
            "page {seed}: no foot access to {at:?}, nearest {d:.2}m"
        );
        i
    };
    let homes = terrain::plots(seed);
    let mut doors: Vec<_> = (0..homes.len())
        .map(|i| {
            let q = terrain::door(seed, i);
            (i, near(q, 1.5))
        })
        .collect();
    let mut destinations = [center; GOALS];
    let pier = harbor::pier(seed);
    destinations[WELL] = near(town::well_side(seed), 0.6);
    destinations[MILL] = doors[terrain::MILL].1;
    destinations[INN] = doors[terrain::INN].1;
    destinations[QUAY] = near(pier.center, 1.);
    destinations[SILL] = near(site.exit, 0.6);
    destinations[LIGHT] = near(site.beacon, 4.7);
    // A sheltered stand at the edge of the shallows. Prefer a firm
    // foreshore to a sheer but closer drop off the shelf.
    let shore = (0..grid.len())
        .filter(|&i| clear(i) && !pier.contains(position(i), 1.) && !grid[i].deck)
        .min_by_key(|&i| {
            let q = position(i);
            ((grid[i].h - harbor::SEA - 0.46).abs() * 1024. + q.dist(pier.center) * 26.) as i32
        })
        .unwrap();
    destinations[SHORE] = shore;
    // Find a sunny, accessible garden edge clear of all door thresholds.
    let mut garden = (f32::NEG_INFINITY, center);
    for i in (0..grid.len()).filter(|&i| clear(i) && !grid[i].deck) {
        let q = position(i);
        let rise = grid[i].h - harbor::SEA;
        if rise < 1. || grid[i].wear > 0.34 || doors.iter().any(|&(_, j)| q.dist(position(j)) < 1.8)
        {
            continue;
        }
        let apron = (0..16)
            .filter(|n| {
                let a = *n as f32 * std::f32::consts::TAU / 16.;
                area.cell(q + p(a.cos(), a.sin()) * 1.65)
                    .is_some_and(|k| clear(k) && grid[k].wear < 0.35)
            })
            .count() as f32;
        let soil = inlet::soil(seed, q);
        let fitness = apron + (1.5 - grid[i].wear) - q.dist(site.well) * 0.26
            + 4. * (soil.fertility + soil.moisture - soil.flood);
        if fitness > garden.0 {
            garden = (fitness, i);
        }
    }
    assert!(garden.0 > -3., "page {seed}: no garden frontage");
    destinations[GARDEN] = garden.1;

    if let Some(homes) = wire::lanes::households(seed) {
        assert_eq!(homes.len(), doors.len());
        let addresses = households::allocate(seed, area, &doors, homes, &mut destinations, clear);
        return Settlement {
            area,
            grid,
            destinations,
            addresses: Some(addresses),
        };
    }
    // Earlier towns have no ledger. Preserve their assignment and their
    // direction bytes exactly, including their existing tie breaks.
    let trades = [
        GARDEN, MARKET, WELL, MILL, SHORE, SILL, LIGHT, INN, MARKET, QUAY, QUAY, INN,
    ];
    assert_eq!(HOUSEHOLDS, trades.len());
    let mut available = doors.clone();
    for (i, &business) in trades.iter().enumerate() {
        if available.is_empty() {
            available = std::mem::take(&mut doors);
        }
        let &(plot, at) = available
            .iter()
            .min_by_key(|&&(k, j)| {
                let distance = position(destinations[business]).dist(position(j));
                (distance * 100.) as u64 + stream(seed ^ i as u64, k as u64) % 330
            })
            .unwrap();
        destinations[HOMES + i] = at;
        available.retain(|&(k, _)| k != plot);
    }
    Settlement {
        area,
        grid,
        destinations,
        addresses: None,
    }
}

fn generate(seed: u64) -> Vec<u8> {
    let Settlement {
        area,
        grid,
        destinations,
        addresses,
    } = settlement(seed);
    let position = |i| area.position(i);
    let mut out = Vec::new();
    out.extend(area.west.to_le_bytes());
    out.extend(area.north.to_le_bytes());
    out.extend((area.width as u16).to_le_bytes());
    out.extend((area.depth as u16).to_le_bytes());
    cartway::append(seed, position(destinations[SILL]), &mut out);
    for dest in destinations {
        out.extend((dest as u32).to_le_bytes());
    }
    let yard = position(destinations[MARKET]);
    let mut perches = Vec::new();
    for k in 0..wire::BIRDS {
        let preferred = yard + wire::forward(k as f32 * 2.4) * (0.37 + k as f32 * 0.128);
        let at = nearest(area, preferred, |i| {
            grid[i].walk && !perches.contains(&i) && position(i).dist(yard) < 2.
        });
        perches.push(at);
        out.extend((at as u32).to_le_bytes());
    }
    for group in grid.chunks(8) {
        out.push(
            group
                .iter()
                .enumerate()
                .fold(0u8, |bits, (i, f)| bits | (u8::from(f.tree) << i)),
        );
    }
    // Most spans across open hillsides share the same few headings. Store
    // a run once even when several destinations use that same approach.
    let mut runs = Vec::new();
    let mut offsets = BTreeMap::new();
    for (goal, &dest) in destinations.iter().enumerate() {
        let ways = field(area, &grid, dest);
        assert!(
            destinations.iter().all(|&i| ways[i] != BLOCKED),
            "page {seed} disconnected {goal}"
        );
        for span in ways.chunks(SPAN) {
            let mut packed = Vec::new();
            for run in span.chunk_by(|a, b| a == b) {
                for part in run.chunks(16) {
                    packed.push(((part.len() as u8 - 1) << 4) | part[0]);
                }
            }
            let address = *offsets.entry(packed).or_insert_with_key(|bytes| {
                let start = runs.len() as u32;
                runs.extend_from_slice(bytes);
                start
            });
            out.extend(address.to_le_bytes());
        }
    }
    out.extend(runs);
    if let Some(ids) = addresses {
        // A second standing place at a busy frontage cannot serve as a
        // second private dwelling. Require a distinct occupied plot per key.
        for (i, &plot) in ids.iter().enumerate() {
            assert!(
                !ids[..i].contains(&plot),
                "island {seed} has two residents assigned to plot {plot}"
            );
        }
        out.extend(ids);
        out.extend(ROSTER);
    }
    validate(seed, &out);
    out
}

fn validate(seed: u64, data: &[u8]) {
    let bank = Streets::read(seed, data);
    assert!(bank.trail(0).dist(bank.destination(SILL)) < 0.01);
    assert!(
        bank.trail(bank.trail_len() - 1)
            .dist(wire::haven::site(seed).farm)
            < 0.08
    );
    for from in 0..GOALS {
        for to in 0..GOALS {
            let i = bank.grid.cell(bank.destination(from)).unwrap();
            let end = bank.next(i, to, bank.grid.cells());
            assert_eq!(
                bank.grid.position(end),
                bank.destination(to),
                "page {seed} {from} cannot reach {to}"
            );
        }
    }
}

pub fn bake() -> Vec<u8> {
    let mut data = MAGIC.to_vec();
    for &seed in wire::worlds::installed() {
        let page = generate(seed);
        data.extend((page.len() as u32).to_le_bytes());
        data.extend(page);
    }
    data.extend(blake3::hash(&data).as_bytes());
    data
}

pub fn build() {
    std::fs::write(std::env::args().nth(1).unwrap(), bake()).unwrap();
}

#[test]
fn every_home_has_a_dry_route_to_the_market() {
    for &seed in wire::worlds::installed() {
        let Settlement {
            area,
            grid,
            destinations: goals,
            ..
        } = settlement(seed);
        let home = goals[HOMES..]
            .iter()
            .map(|&i| area.position(i))
            .collect::<Vec<_>>();
        for (i, q) in home.iter().enumerate() {
            assert!(
                home[..i].iter().all(|&r| q.dist(r) > 0.59),
                "duplicate front yards on {seed}"
            );
        }
        assert!(goals.iter().all(|&i| grid[i].walk));
    }
}

#[test]
fn independent_street_readers_agree_on_every_route() {
    let ids = wire::worlds::installed();
    for seed in [ids[0], ids[ids.len() - 1]] {
        assert_eq!(generate(seed), generate(seed));
    }
}
