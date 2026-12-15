//! Minimum-effort route for a hand cart between the pass and the fields.
//! No route to the treasure is computed here. The path follows the same
//! triangulation, tree radii and stone footprints as ordinary walking.
//! Method adapted from Galin et al., Procedural Generation of Roads in a
//! Virtual Environment (2010). See the settlement workshop references.
use super::*;
use wire::{basin, grove, haven, region};
const CLEARANCE: f32 = 0.85;

#[test]
fn all_fields_have_dry_working_space() {
    let mut issues = Vec::new();
    for &seed in wire::worlds::installed() {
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
        let solid = valley::works(seed, farm)
            || port::buildings(seed)
                .iter()
                .chain(valley::walls(seed))
                .any(|b| b.contains(farm, CLEARANCE));
        if y <= harbor::SEA + 0.35 || wet != 0. || river.is_some() || nearest < CLEARANCE || solid {
            issues.push((seed, farm, y, river, wet, nearest, solid));
        }
    }
    assert!(
        issues.is_empty(),
        "page, farm, level, river, pond, trunk clearance, building or works {issues:?}"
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

/// The greatest viable walk between the last yard and the field. A detour
/// through q is at least |start-q| + |q-end| metres even on flat ground.
const MAX_WALK: f32 = 440.;
const SAMPLE: f32 = region::STEP * 0.5;

fn bounds(start: P, end: P) -> (P, P) {
    // Axis extents of that ellipse, in survey metres. Clip to the installed
    // basin. No assumption about which side of the island faces the sea.
    let mid = (start + end) * 0.5;
    let d = end - start;
    let half = |across: f32| (MAX_WALK * MAX_WALK - across * across).max(0.).sqrt() * 0.5;
    let span = p(half(d.z), half(d.x));
    let min = mid - span;
    let max = mid + span;
    let low = |v: f32| (v / SAMPLE).floor() * SAMPLE;
    let high = |v: f32| (v / SAMPLE).ceil() * SAMPLE;
    (
        p(low(min.x).max(basin::WEST), low(min.z).max(basin::SOUTH)),
        p(high(max.x).min(basin::EAST), high(max.z).min(basin::NORTH)),
    )
}

#[test]
fn a_detour_can_use_either_bank_in_any_direction() {
    let center = p(
        (basin::WEST + basin::EAST) * 0.5,
        (basin::SOUTH + basin::NORTH) * 0.5,
    );
    for axis in [p(1., 0.), p(0., 1.), p(-1., 0.), p(0., -1.)] {
        let start = center - axis * 100.;
        let end = center + axis * 100.;
        let (lo, hi) = bounds(start, end);
        assert_eq!(bounds(end, start), (lo, hi));
        for side in [-1., 1.] {
            let q = center + p(-axis.z, axis.x) * (180. * side);
            assert!(q.dist(start) + q.dist(end) < MAX_WALK);
            assert!((lo.x..=hi.x).contains(&q.x) && (lo.z..=hi.z).contains(&q.z));
        }
    }
    let corner = p(basin::EAST, basin::NORTH);
    let (lo, hi) = bounds(corner - p(11., 12.), corner - p(40., 22.));
    assert_eq!(hi, corner);
    assert!(lo.x >= basin::WEST && lo.z >= basin::SOUTH);
}

pub(super) fn append(seed: u64, start: P, out: &mut Vec<u8>) {
    let end = haven::site(seed).farm;
    let within = |q: P| {
        (basin::WEST..=basin::EAST).contains(&q.x) && (basin::SOUTH..=basin::NORTH).contains(&q.z)
    };
    assert!(
        within(start) && within(end) && start.dist(end) <= MAX_WALK,
        "field trip outside the survey or daylight budget on {seed}: {start:?} to {end:?}"
    );
    let (lo, hi) = bounds(start, end);
    let w = ((hi.x - lo.x) / SAMPLE) as usize + 1;
    let h = ((hi.z - lo.z) / SAMPLE) as usize + 1;
    let index = |q: P| {
        let offset = (q - lo) * (1. / SAMPLE);
        offset.z.round() as usize * w + offset.x.round() as usize
    };
    let first = index(start);
    let last = index(end);
    assert_ne!(first, last, "town and farm coincide on {seed}");
    let pos = |k: usize| {
        if k == first {
            start
        } else if k == last {
            end
        } else {
            lo + p((k % w) as f32, (k / w) as f32) * SAMPLE
        }
    };
    // Survey only the cells reached by the search. Tree footprints can
    // already mark a cell as blocked before we sample its ground.
    let mut floor = vec![None; w * h];
    let (x0, z0) = region::key(lo);
    let (x1, z1) = region::key(hi);
    for x in x0 - 1..=x1 + 1 {
        for z in z0 - 1..=z1 + 1 {
            for t in grove::trees(seed, (x, z)) {
                let pad = CLEARANCE + t.radius();
                let q = (t.pos - lo) * (1. / SAMPLE);
                let range = |v: f32, n: usize| {
                    (v - pad / SAMPLE).floor() as usize
                        ..=(v + pad / SAMPLE).ceil().min(n as f32 - 1.) as usize
                };
                for l in range(q.z, h) {
                    for k in range(q.x, w) {
                        let j = l * w + k;
                        if t.pos.dist(pos(j)) < pad {
                            floor[j] = Some(None);
                        }
                    }
                }
            }
        }
    }
    let solids = obstacles(seed, lo, hi, CLEARANCE);
    let site = haven::site(seed);
    let mut sample = |k: usize| {
        *floor[k].get_or_insert_with(|| {
            let q = pos(k);
            if q.dist(start) + q.dist(end) > MAX_WALK + 0.001
                || valley::works(seed, q)
                || solids.iter().any(|b| b.contains(q, CLEARANCE))
                || site.wet(q) != 0.
                || (inlet::water(seed, q).is_some() && !town::bridge(seed).contains(q, 0.))
            {
                return None;
            }
            let y = port::floor(seed, q);
            (y > harbor::SEA + 0.35).then_some(y)
        })
    };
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
        let Some(a) = sample(i) else {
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
            let Some(b) = sample(j) else {
                continue;
            };
            if dx != 0
                && dz != 0
                && (sample(z * w + i % w).is_none() || sample(i / w * w + x).is_none())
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
                // Rounded millimetre costs can understate the last half-
                // metre by 0.5 mm. Keep the estimate a lower bound.
                queue.push(Reverse((
                    candidate + (pos(j).dist(end) * 999.) as u32,
                    candidate,
                    j,
                )));
            }
        }
    }
    if cost[last] == u32::MAX {
        eprintln!(
            "origin {:?} end {:?} explored {}",
            sample(first),
            sample(last),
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
        nodes.len() <= TRAIL_LIMIT && length <= MAX_WALK,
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
