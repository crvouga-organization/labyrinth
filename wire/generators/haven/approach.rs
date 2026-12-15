//! Actual public ways through the fine survey, including dry connections
//! to the other bank. A town protects a parcel, not the whole floodplain.
use super::survey::{BLOCKED, index};
use std::{cmp::Reverse, collections::BinaryHeap};
use wire::{
    Block, P, harbor, inlet, p, port, region,
    terrain::{
        SPACING,
        format::{LIGHT_HALF, MARKET_HALF, WELL_HALF},
        town,
    },
};

const W: usize = (inlet::HALF.x * 2. / SPACING) as usize + 1;
const H: usize = (inlet::HALF.z * 2. / SPACING) as usize + 1;
const STRIDE: usize = (region::STEP / SPACING) as usize;

pub fn crossings(seed: u64) -> Vec<(usize, u32)> {
    let home = inlet::site(seed);
    let origin = home.origin - inlet::HALF;
    let point = |i: usize| origin + p((i % W) as f32, (i / W) as f32) * SPACING;
    let node = |q: P| {
        let d = q - origin;
        ((d.z / SPACING).round() as usize) * W + (d.x / SPACING).round() as usize
    };
    let start = node(home.exit);
    let deck = town::bridge(seed);
    let mut plots = town::plots(seed).to_vec();
    plots.extend(town::rails(seed));
    plots.extend([port::shaft(seed), port::wheel(seed)]);
    plots.extend(
        [
            (home.beacon, LIGHT_HALF),
            (home.well, WELL_HALF),
            (home.market, MARKET_HALF),
        ]
        .map(|(center, half)| Block {
            center,
            half,
            top: 0.,
        }),
    );
    let mut floor = vec![f32::INFINITY; W * H];
    for (i, value) in floor.iter_mut().enumerate() {
        let q = point(i);
        let bridge = deck.contains(q, 0.);
        if plots.iter().any(|b| b.contains(q, 0.65)) || !bridge && inlet::water(seed, q).is_some() {
            continue;
        }
        let h = town::height(seed, q);
        let y = if bridge { h.max(deck.top) } else { h };
        if y > harbor::SEA + 0.35 {
            *value = y;
        }
    }
    assert!(
        floor[start].is_finite(),
        "island {seed} departure covered at {:?}",
        home.exit
    );
    let mut cost = vec![BLOCKED; W * H];
    let mut ways = Vec::new();
    let mut queue = BinaryHeap::from([Reverse((0, start))]);
    cost[start] = 0;
    while let Some(Reverse((d, i))) = queue.pop() {
        if d != cost[i] {
            continue;
        }
        let x = i % W;
        let z = i / W;
        if (x == 0 || x + 1 == W || z == 0 || z + 1 == H) && x % STRIDE == 0 && z % STRIDE == 0 {
            ways.push((index(point(i)).unwrap(), d));
        }
        for (open, step) in [
            (x != 0, -1),
            (x + 1 < W, 1),
            (z != 0, -(W as isize)),
            (z + 1 < H, W as isize),
        ] {
            if !open {
                continue;
            }
            let j = i.wrapping_add_signed(step);
            let rise = (floor[i] - floor[j]).abs();
            if rise > 0.5 * SPACING {
                continue;
            }
            let effort = SPACING + rise * rise * 3.8 / SPACING + 0.64 * rise;
            let next = d + (effort * 1000.).round() as u32;
            if next < cost[j] {
                cost[j] = next;
                queue.push(Reverse((next, j)));
            }
        }
    }
    assert!(
        !ways.is_empty(),
        "island {seed} has no passable town boundary"
    );
    ways
}
