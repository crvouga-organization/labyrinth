//! Minimum-effort route for a hand cart between the pass and the fields.
//! No route to the treasure is computed here. The path follows the same
//! triangulation, tree radii and stone footprints as ordinary walking.
//! Method adapted from Galin et al., Procedural Generation of Roads in a
//! Virtual Environment (2010). See the settlement workshop references.
use super::*;
use wire::{grove, haven, region};
const CLEARANCE: f32 = 0.85;

#[test]
fn all_fields_have_dry_working_space() {
    let mut issues = Vec::new();
    for seed in 0..valley::PAGES as u64 {
        let farm = haven::site(seed).farm;
        let y = port::floor(seed, farm);
        let river = inlet::water(seed, farm);
        let wet = haven::site(seed).wet(farm);
        let (x, z) = region::key(farm);
        let mut nearest = f32::INFINITY;
        for i in x - 1..=x + 1 {
            for j in z - 1..=z + 1 {
                for tree in grove::trees(seed, (i, j)) {
                    nearest = nearest.min(farm.dist(tree.pos) - tree.radius());
                }
            }
        }
        let solid = port::buildings(seed)
            .iter()
            .chain(valley::walls(seed))
            .any(|b| b.contains(farm, CLEARANCE));
        if y <= harbor::SEA + 0.35 || wet != 0. || river.is_some() || nearest < CLEARANCE || solid {
            issues.push((seed, farm, y, river, wet, nearest, solid));
        }
    }
    assert!(
        issues.is_empty(),
        "page, farm, level, river, pond, trunk clearance, wall {issues:?}"
    );
}

fn edge_cost(a: P, b: P, ha: f32, hb: f32) -> Option<u32> {
    let run = a.dist(b);
    let rise = (ha - hb).abs();
    if rise > run * 0.54 {
        return None;
    }
    // A route must serve both a laden downhill cart and the return climb.
    Some(((run + rise * rise * 3.8 / run + rise * 0.64) * 1000.).round() as u32)
}

pub(super) fn append(seed: u64, start: P, out: &mut Vec<u8>) {
    let end = haven::site(seed).farm;
    let lo = p(
        start.x.min(end.x).floor() - 34.,
        start.z.min(end.z).floor() - 42.,
    );
    let hi = p(
        start.x.max(end.x).ceil() + 34.,
        start.z.max(end.z).ceil() + 164.,
    );
    let w = (hi.x - lo.x) as usize;
    let h = (hi.z - lo.z) as usize;
    let pos = |k: usize| lo + p((k % w) as f32, (k / w) as f32);
    let index = |q: P| (q.z - lo.z).round() as usize * w + (q.x - lo.x).round() as usize;
    let mut floor = vec![None; w * h];
    let plots = port::buildings(seed);
    for (k, cell) in floor.iter_mut().enumerate() {
        let q = pos(k);
        if plots
            .iter()
            .chain(valley::walls(seed))
            .any(|b| b.contains(q, CLEARANCE))
        {
            continue;
        }
        let y = port::floor(seed, q);
        if y > harbor::SEA + 0.35
            && haven::site(seed).wet(q) == 0.
            && (inlet::water(seed, q).is_none() || town::bridge(seed).contains(q, 0.))
        {
            *cell = Some(y);
        }
    }
    let (x0, z0) = region::key(lo);
    let (x1, z1) = region::key(hi);
    for x in x0 - 1..=x1 + 1 {
        for z in z0 - 1..=z1 + 1 {
            for t in grove::trees(seed, (x, z)) {
                let pad = CLEARANCE + t.radius();
                let q = t.pos - lo;
                for l in
                    (q.z - pad).floor() as usize..=(q.z + pad).ceil().min(h as f32 - 1.) as usize
                {
                    for k in (q.x - pad).floor() as usize
                        ..=(q.x + pad).ceil().min(w as f32 - 1.) as usize
                    {
                        let j = l * w + k;
                        if t.pos.dist(pos(j)) < pad {
                            floor[j] = None;
                        }
                    }
                }
            }
        }
    }
    let first = index(start);
    let last = index(end);
    let mut cost = vec![u32::MAX; w * h];
    let mut predecessor = vec![usize::MAX; w * h];
    let mut queue = BinaryHeap::new();
    cost[first] = 0;
    queue.push(Reverse((0, 0, first)));
    while let Some(Reverse((_, known, i))) = queue.pop() {
        if i == last {
            break;
        }
        if known != cost[i] {
            continue;
        }
        let Some(a) = floor[i] else {
            continue;
        };
        for (dx, dz) in DIRECTIONS {
            let Some(x) = (i % w).checked_add_signed(dx as isize) else {
                continue;
            };
            let Some(z) = (i / w).checked_add_signed(dz as isize) else {
                continue;
            };
            if x >= w || z >= h {
                continue;
            }
            let j = z * w + x;
            let Some(b) = floor[j] else {
                continue;
            };
            if dx != 0
                && dz != 0
                && (floor[z * w + i % w].is_none() || floor[i / w * w + x].is_none())
            {
                continue;
            }
            let Some(price) = edge_cost(pos(i), pos(j), a, b) else {
                continue;
            };
            let candidate = known + price;
            if candidate < cost[j] {
                cost[j] = candidate;
                predecessor[j] = i;
                queue.push(Reverse((
                    candidate + (pos(j).dist(end) * 1000.) as u32,
                    candidate,
                    j,
                )));
            }
        }
    }
    if cost[last] == u32::MAX {
        eprintln!(
            "origin {:?} end {:?} explored {}",
            floor[first],
            floor[last],
            cost.iter().filter(|&&n| n < u32::MAX).count()
        );
    }
    assert_ne!(
        cost[last],
        u32::MAX,
        "no dry farm access on page {seed} from {start:?} to {end:?}"
    );
    let mut nodes = vec![end];
    let mut here = last;
    while here != first {
        here = predecessor[here];
        nodes.push(pos(here));
    }
    *nodes.last_mut().unwrap() = start;
    nodes.reverse();
    let length = nodes
        .windows(2)
        .map(|pair| pair[0].dist(pair[1]))
        .sum::<f32>();
    assert!(
        nodes.len() <= TRAIL_LIMIT && length <= 440.,
        "unworkable field trip {seed}: {length}m"
    );
    out.extend((nodes.len() as u16).to_le_bytes());
    out.extend(((length * 10.).ceil() as u16).to_le_bytes());
    for q in nodes {
        for v in [q.x, q.z] {
            out.extend(((v * 10.).round() as i16).to_le_bytes());
        }
    }
}
