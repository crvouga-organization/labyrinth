//! Reverse Dijkstra over foot clearances. The bay and shared yards set
//! demands on the ground. No tour, player input or cached solution exists
//! here. Routes only influence the pedestrians choosing to use them.
//! https://www.redblobgames.com/pathfinding/tower-defense/
use std::{cmp::Reverse, collections::BinaryHeap};
use wire::{P, harbor, lanes::*, p, port, stream, terrain, valley};
#[path = "cartway.rs"]
mod cartway;

#[derive(Clone, Copy)]
struct Floor {
    h: f32,
    walk: bool,
    wear: f32,
}

fn survey(seed: u64) -> Vec<Floor> {
    let solids = port::buildings(seed);
    (0..CELLS)
        .map(|i| {
            let q = position(i);
            let h = port::floor(seed, q);
            let dry = h > harbor::SEA + 0.23;
            let clear = dry && !solids.iter().any(|b| b.contains(q, 0.51));
            let walk = clear
                && DIRECTIONS[..4].iter().all(|&(dx, dz)| {
                    let sample = q + p(dx as f32, -dz as f32) * 0.24;
                    (port::floor(seed, sample) - h).abs() < 0.28
                });
            Floor {
                h,
                walk,
                wear: terrain::wear(seed, q).clamp(0., 1.),
            }
        })
        .collect()
}

fn nearest(at: P, open: impl Fn(usize) -> bool) -> usize {
    (0..CELLS)
        .filter(|&i| open(i))
        .min_by(|&i, &j| position(i).dist(at).total_cmp(&position(j).dist(at)))
        .expect("no connected dry land for the port")
}

fn field(grid: &[Floor], dest: usize) -> Vec<u8> {
    assert!(grid[dest].walk);
    let mut ways = vec![BLOCKED; CELLS];
    let mut cost = vec![u32::MAX; CELLS];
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
            let Some(j) = neighbour(i, (-dx, -dz)) else {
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
                    .any(|&d| !neighbour(i, d).is_some_and(|k| grid[k].walk))
            {
                continue;
            }
            let rise = dst.h - src.h;
            if harbor::PIER.contains(position(j), 0.) != harbor::PIER.contains(position(i), 0.)
                && rise.abs() > 0.28
            {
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

fn generate(seed: u64) -> Vec<u8> {
    let grid = survey(seed);
    let center = nearest(terrain::MARKET, |i| grid[i].walk);
    let reachable = field(&grid, center);
    let clear = |i: usize| reachable[i] != BLOCKED;
    let near = |at: P, radius: f32| {
        let i = nearest(at, clear);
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
    let exit = p(
        wire::country::trail(wire::region::MILL_END),
        wire::region::MILL_END,
    );
    destinations[WELL] = near(terrain::WELL, 2.45);
    destinations[MILL] = doors[terrain::MILL].1;
    destinations[INN] = doors[terrain::INN].1;
    destinations[QUAY] = near(harbor::PIER.center, 1.);
    destinations[SILL] = near(exit - p(0., 2.), 4.);
    destinations[LIGHT] = near(harbor::BEACON, 4.7);
    // A sheltered stand at the edge of the shallows. Prefer a firm
    // foreshore to a sheer but closer drop off the shelf.
    let shore = (0..CELLS)
        .filter(|&i| clear(i) && !harbor::PIER.contains(position(i), 1.))
        .min_by_key(|&i| {
            let q = position(i);
            ((grid[i].h - harbor::SEA - 0.46).abs() * 1024. + q.dist(harbor::PIER.center) * 26.)
                as i32
        })
        .unwrap();
    destinations[SHORE] = shore;
    // Find a sunny, accessible garden edge clear of all door thresholds.
    let mut garden = (f32::NEG_INFINITY, center);
    for i in (0..CELLS).filter(|&i| clear(i)) {
        let q = position(i);
        let rise = grid[i].h - harbor::SEA;
        if rise < 1. || grid[i].wear > 0.34 || doors.iter().any(|&(_, j)| q.dist(position(j)) < 1.8)
        {
            continue;
        }
        let apron = (0..16)
            .filter(|n| {
                let a = *n as f32 * std::f32::consts::TAU / 16.;
                cell(q + p(a.cos(), a.sin()) * 1.65)
                    .is_some_and(|k| clear(k) && grid[k].wear < 0.35)
            })
            .count() as f32;
        let fitness = apron + (1.5 - grid[i].wear) - q.dist(terrain::WELL) * 0.26;
        if fitness > garden.0 {
            garden = (fitness, i);
        }
    }
    assert!(garden.0 > -3., "page {seed}: no garden frontage");
    destinations[GARDEN] = garden.1;

    // Allocate nearby homes to the people who work at each location.
    // Tie breaks belong to the same island as the household.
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
    let mut out = Vec::with_capacity(PAGE);
    for (goal, &dest) in destinations.iter().enumerate() {
        let ways = field(&grid, dest);
        out.extend((dest as u16).to_le_bytes());
        assert!(
            destinations.iter().all(|&i| ways[i] != BLOCKED),
            "page {seed} disconnected {goal}"
        );
        for slots in ways.chunks(2) {
            out.push(slots[0] | (slots.get(1).copied().unwrap_or(BLOCKED) << 4));
        }
    }
    cartway::append(seed, position(destinations[SILL]), &mut out);
    assert_eq!(out.len(), PAGE);
    validate(seed, &out);
    out
}

fn validate(seed: u64, data: &[u8]) {
    let bank = Streets(data);
    assert!(bank.trail(0).dist(bank.destination(SILL)) < 0.01);
    assert!(
        bank.trail(bank.trail_len() - 1)
            .dist(wire::haven::site(seed).farm)
            < 0.08
    );
    for from in 0..GOALS {
        for to in 0..GOALS {
            let i = cell(bank.destination(from)).unwrap();
            let end = bank.next(i, to, 512);
            assert_eq!(
                position(end),
                bank.destination(to),
                "page {seed} {from} cannot reach {to}"
            );
        }
    }
}

pub fn build() {
    let mut data = MAGIC.to_vec();
    for seed in 0..valley::PAGES {
        data.extend(generate(seed as u64));
    }
    data.extend(blake3::hash(&data).as_bytes());
    std::fs::write(std::env::args().nth(1).unwrap(), data).unwrap();
}

#[test]
fn independent_street_readers_agree_on_every_route() {
    for seed in [wire::stream(43, 17), wire::stream(43, 18)] {
        assert_eq!(generate(seed), generate(seed));
    }
}
