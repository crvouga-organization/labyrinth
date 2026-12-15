//! Old trees, floodwater and stone walls are fixed. Younger shoots and
//! talus compete with the passage of animals between cover, pasture and
//! water. Prefer every existing opening to displacing even one proposal.
//! Only the accepted physical inventory is shipped.
use super::*;
use std::{cmp::Reverse, collections::BinaryHeap};
use wire::{inlet, port, terrain::town};

const W: usize = basin::WIDTH;
const N: usize = W * basin::ROWS;
const SW: P = p(basin::WEST, basin::SOUTH);
const STEP: f32 = region::STEP;

fn point(i: usize) -> P {
    SW + p((i % W) as f32, (i / W) as f32) * STEP
}

fn cell(q: P) -> usize {
    let c = (q - SW) * STEP.recip();
    c.z.round() as usize * W + c.x.round() as usize
}

// Cover the entire step between two elevations. A disk halfway along
// an edge is a full half-step farther from both of its endpoints.
fn footprint(q: P, radius: f32) -> impl Iterator<Item = usize> {
    let reach = (radius + 0.50).hypot(STEP * 0.5);
    let lo = (q - SW - p(reach, reach)) * STEP.recip();
    let hi = (q - SW + p(reach, reach)) * STEP.recip();
    (lo.z.ceil() as usize..=(hi.z as usize).min(basin::ROWS - 1))
        .flat_map(move |z| {
            (lo.x.ceil() as usize..=(hi.x as usize).min(W - 1)).map(move |x| z * W + x)
        })
        .filter(move |&i| point(i).dist(q) < reach)
}

fn terrain(seed: u64) -> Vec<f32> {
    let bridge = town::bridge(seed);
    let pier = harbor::pier(seed);
    let mut height = vec![f32::INFINITY; N];
    for z in 1..basin::ROWS - 1 {
        for x in 1..W - 1 {
            let i = z * W + x;
            let q = point(i);
            let h = port::floor(seed, q);
            if !valley::works(seed, q)
                && (bridge.contains(q, 0.)
                    || pier.contains(q, 0.)
                    || (h > harbor::SEA && inlet::water(seed, q).is_none()))
            {
                height[i] = h;
            }
        }
    }
    for b in port::buildings(seed).iter().chain(valley::walls(seed)) {
        let extent = b.half + p(0.6, 0.6);
        let lo = (b.center - extent - SW) * STEP.recip();
        let hi = (b.center + extent - SW) * STEP.recip();
        for z in lo.z.ceil() as usize..=(hi.z as usize).min(basin::ROWS - 1) {
            for x in lo.x.ceil() as usize..=(hi.x as usize).min(W - 1) {
                height[z * W + x] = f32::INFINITY;
            }
        }
    }
    for x in grove::X {
        for z in grove::Z {
            for tree in grove::trees(seed, (x, z)) {
                for i in footprint(tree.pos, tree.radius()) {
                    height[i] = f32::INFINITY;
                }
            }
        }
    }
    height
}

// A lexicographic cost keeps the conflict count separate from the walk.
// A long, clear detour always beats cutting a new line across a ridge.
fn paths(height: &[f32], claims: &[u16], start: usize, goals: &[P]) -> Vec<bool> {
    let mut cost = vec![(u32::MAX, u32::MAX); N];
    let mut via = vec![usize::MAX; N];
    let mut heap = BinaryHeap::new();
    assert!(height[start].is_finite(), "countryside entrance obstructed");
    cost[start] = (u32::from(claims[start]), 0);
    via[start] = start;
    heap.push(Reverse((cost[start], start)));
    while let Some(Reverse((at, i))) = heap.pop() {
        if cost[i] != at {
            continue;
        }
        for j in [i - W, i + W, i - 1, i + 1] {
            let rise = (height[i] - height[j]).abs();
            if rise > STEP * 0.5 {
                continue;
            }
            let next = (
                at.0 + u32::from(claims[j]),
                at.1 + 100 + (rise * 100.) as u32,
            );
            if next < cost[j] {
                via[j] = i;
                cost[j] = next;
                heap.push(Reverse((next, j)));
            }
        }
    }
    let mut trail = vec![false; N];
    for &goal in goals {
        let mut end = footprint(goal, 5.25)
            .filter(|&i| via[i] != usize::MAX)
            .min_by_key(|&i| cost[i])
            .unwrap_or_else(|| {
                panic!("no walkable approach to habitat {goal:?} before succession")
            });
        while !trail[end] {
            trail[end] = true;
            end = via[end];
        }
    }
    trail
}

pub(super) fn allocate(seed: u64, proposals: &mut Vec<Instance>, solids: &[f32; regrowth::FORMS]) {
    let ground = terrain(seed);
    let mut claims = vec![0; N];
    let radius = |root: &Instance| solids[root.model as usize] * root.scale;
    for root in proposals.iter().filter(|r| radius(r) > 0.) {
        for i in footprint(root.pos, radius(root)) {
            claims[i] += 1;
        }
    }
    let land = haven::site(seed);
    let exit = cell(inlet::site(seed).exit + p(0., 4.));
    let trail = paths(
        &ground,
        &claims,
        exit,
        &[land.forest, land.plain, land.farm, land.pond],
    );
    let total = proposals.len();
    proposals
        .retain(|root| radius(root) == 0. || !footprint(root.pos, radius(root)).any(|i| trail[i]));
    if total != proposals.len() {
        println!(
            "world {seed} habitat passage took priority over {} solid proposals",
            total - proposals.len()
        );
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn two_passes_remain_choices_until_both_are_claimed() {
        let mut ground = vec![f32::INFINITY; N];
        let mut claims = vec![0; N];
        let start = cell(p(-16., 0.));
        let goal = p(16., 0.);
        for i in start..=cell(goal) {
            ground[i] = 0.;
            ground[i + W] = 0.;
        }
        let saddle = cell(p(0., 0.));
        claims[saddle] = 1;
        let clear = paths(&ground, &claims, start, &[goal]);
        assert!(!clear[saddle] && clear[saddle + W]);
        claims[saddle + W] = 2;
        let contested = paths(&ground, &claims, start, &[goal]);
        assert!(contested[saddle] && !contested[saddle + W]);
        ground[saddle] = 1.25;
        let steep = paths(&ground, &claims, start, &[goal]);
        assert!(steep[saddle + W] && !steep[saddle]);
    }
}
