//! Measure room for exploration on the natural surface. Distances and
//! witnesses live only in the compiler. No player route is prescribed.
use super::*;
use std::cmp::Reverse;
use std::collections::{BinaryHeap, VecDeque};

pub(super) fn adjacent(i: usize) -> impl Iterator<Item = usize> {
    (0..4).filter_map(move |d| step(i, d))
}

pub(super) fn wave(start: usize, allowed: impl Fn(usize) -> bool) -> Vec<usize> {
    let mut q = VecDeque::new();
    let mut d = vec![usize::MAX; BAYS];
    if allowed(start) {
        d[start] = 0;
        q.push_back(start);
    }
    while let Some(i) = q.pop_front() {
        for j in adjacent(i) {
            if d[j] == usize::MAX && allowed(j) {
                d[j] = d[i] + 1;
                q.push_back(j);
            }
        }
    }
    d
}

/// Number of intact surrounding rows in every direction. A diagonal
/// obstacle cuts the width of a turn, even without blocking its centre.
pub(super) fn margins(mask: &[bool]) -> Vec<usize> {
    let mut m = vec![0; BAYS];
    let mut band = mask.to_vec();
    loop {
        let mut inner = vec![false; BAYS];
        let mut more = false;
        for i in 0..BAYS {
            if !band[i] {
                continue;
            }
            m[i] += 1;
            if i % WIDTH == 0 || i % WIDTH + 1 == WIDTH || i < WIDTH || i + WIDTH >= BAYS {
                continue;
            }
            if [i - WIDTH, i, i + WIDTH]
                .into_iter()
                .all(|j| band[j - 1] && band[j] && band[j + 1])
            {
                inner[i] = true;
                more = true;
            }
        }
        if !more {
            return m;
        }
        band = inner;
    }
}

/// Diameter of the widest continuous envelope, allowing a wall footing
/// along each side. Repeated erosion is exact on this square bay grid.
pub(super) fn width(m: &[usize], a: usize, b: usize) -> f32 {
    for k in (1..=m[a].min(m[b])).rev() {
        if wave(a, |i| m[i] >= k)[b] != usize::MAX {
            return (2 * k - 1) as f32 * SPAN - 1.6;
        }
    }
    0.
}

/// The five reserves follow walking effort, including the climb out
/// with cargo. Equal raw radii make very different demands on steep land.
fn effort(mask: &[bool], y: &[f32]) -> Vec<u32> {
    let mut d = vec![u32::MAX; BAYS];
    let home = index(p(0., 0.)).unwrap();
    let mut queue = BinaryHeap::from([Reverse((0_u32, home))]);
    d[home] = 0;
    while let Some(Reverse((cost, i))) = queue.pop() {
        if cost != d[i] {
            continue;
        }
        for j in adjacent(i).filter(|&j| mask[j]) {
            let height = y[j] - y[i];
            // Metres of travel, with a larger cost for gaining height
            // while loaded. Round the edge, never the endpoint order.
            let next = cost + (100. * (SPAN + height.abs() + height.max(0.) * 2.)).round() as u32;
            if next < d[j] {
                d[j] = next;
                queue.push(Reverse((next, j)));
            }
        }
    }
    d
}

#[derive(Debug, Clone, Copy)]
pub(super) struct Capacity {
    pub total: usize,
    pub core: usize,
    pub depth: usize,
    pub courts: usize,
    pub branches: usize,
    pub relief: f32,
    pub second: f32,
}

impl Capacity {
    fn viable(self) -> bool {
        self.core >= 48
            && self.depth >= 9
            && self.courts >= 2
            && self.branches >= 16
            && self.relief >= 1.
    }
}

struct District {
    area: Vec<bool>,
    metrics: Capacity,
}

/// Measure each contiguous district independently. The largest part of
/// an outer slope can be a spur connected by one narrow saddle. It must
/// never lend its room count to another valley's entrances.
fn districts(mut open: Vec<bool>, y: &[f32]) -> Vec<District> {
    let total = open.iter().filter(|&&v| v).count();
    let mut result = Vec::new();
    for start in 0..BAYS {
        if !open[start] {
            continue;
        }
        let mut core = vec![start];
        open[start] = false;
        let mut front = 0;
        while front < core.len() {
            for j in adjacent(core[front]) {
                if std::mem::take(&mut open[j]) {
                    core.push(j);
                }
            }
            front += 1;
        }
        if core.len() < 48 {
            continue;
        }
        let mut area = vec![false; BAYS];
        for &i in &core {
            area[i] = true;
        }
        let inside = margins(&area);
        let mut candidates: Vec<_> = core.iter().copied().filter(|&i| inside[i] >= 2).collect();
        candidates.sort_by_key(|&i| (Reverse(inside[i]), i));
        let mut courts = vec![];
        for i in candidates {
            let a = centre(i);
            // A pan, ramp and turning room occupy a 24 x 24 m square.
            if courts
                .iter()
                .all(|b: &P| (b.x - a.x).abs().max((b.z - a.z).abs()) >= 3. * SPAN)
            {
                courts.push(a);
            }
        }
        let mut tip = start;
        let mut depth = 0;
        for _ in 0..2 {
            let dist = wave(tip, |i| area[i]);
            tip = *core.iter().max_by_key(|&&j| dist[j]).unwrap();
            depth = dist[tip];
        }
        let branches = core
            .iter()
            .filter(|&&i| adjacent(i).filter(|&j| area[j]).count() >= 3)
            .count();
        let (mut lo, mut hi) = (f32::INFINITY, f32::NEG_INFINITY);
        for &i in &core {
            lo = lo.min(y[i]);
            hi = hi.max(y[i]);
        }
        let metrics = Capacity {
            total,
            core: core.len(),
            depth,
            courts: courts.len(),
            branches,
            relief: hi - lo,
            second: 0.,
        };
        if metrics.viable() {
            result.push(District { area, metrics });
        }
    }
    result
}

/// Both crossings must connect these *same two* districts, not two
/// unconnected fragments with the same colour on a planning map.
fn separation(a: &[bool], b: &[bool]) -> f32 {
    let mut furthest = 0_f32;
    let mut contacts = Vec::new();
    for i in 0..BAYS {
        if !a[i] {
            continue;
        }
        for j in adjacent(i).filter(|&j| b[j]) {
            let q = (centre(i) + centre(j)) * 0.5;
            for &p in &contacts {
                furthest = furthest.max(q.dist(p));
            }
            contacts.push(q);
        }
    }
    furthest
}

struct Plan {
    // Frontier is the last connected district, starting at the heart.
    frontier: Vec<bool>,
    records: Vec<Capacity>,
    cuts: Vec<usize>,
    cost: i64,
}

/// Dynamic programming over four effort contours. Move a boundary by
/// at most eight percentiles. This leaves the landscape intact and lets
/// a pair of openings move off a narrow neck onto a broad saddle. Once
/// two plans end in the same district either can support the same next
/// move, so only the better one survives.
pub(super) fn bands(mask: &[bool], y: &[f32]) -> Result<(Vec<u8>, Vec<Capacity>), String> {
    let d = effort(mask, y);
    let count = d.iter().filter(|&&v| v != u32::MAX).count();
    let mut order: Vec<_> = (0..BAYS).filter(|&i| d[i] != u32::MAX).collect();
    order.sort_by_key(|&i| d[i]);
    let mut previous = vec![Plan {
        frontier: Vec::new(),
        records: Vec::new(),
        cuts: vec![0],
        cost: 0,
    }];
    for k in 1usize..=5 {
        let end = k * 20;
        let mut plans = Vec::new();
        let ends = if k == 5 { 100..=100 } else { end - 8..=end + 8 };
        let mut widest = 0_f32;
        let mut viable = 0;
        for high in ends.step_by(2) {
            for low in (high.saturating_sub(28_usize)..=high - 12).step_by(2) {
                let choices: Vec<_> = previous
                    .iter()
                    .filter(|s| s.cuts.last() == Some(&low))
                    .collect();
                if choices.is_empty() {
                    continue;
                }
                let mut slice = vec![false; BAYS];
                for &i in &order[count * low / 100..count * high / 100] {
                    slice[i] = true;
                }
                for District { area, metrics } in districts(slice, y) {
                    if k == 1 && !area[index(p(0., 0.)).unwrap()] {
                        continue;
                    }
                    viable += 1;
                    let mut best = None;
                    for prev in &choices {
                        let mut current = metrics;
                        if k > 1 {
                            current.second = separation(&area, &prev.frontier);
                            widest = widest.max(current.second);
                            if current.second < 3. * SPAN {
                                continue;
                            }
                        }
                        // Penalise isolated land and unbalanced allocations,
                        // with a small preference for widely spaced crossings.
                        let delta = high as i64 - low as i64 - 20;
                        let cost =
                            prev.cost + (current.total - current.core) as i64 + 2 * delta * delta
                                - (current.second.min(120.) / SPAN) as i64;
                        if best.is_none_or(|(score, _, _)| cost < score) {
                            best = Some((cost, *prev, current));
                        }
                    }
                    if let Some((cost, prev, current)) = best {
                        let mut records = prev.records.clone();
                        if k == 2 {
                            records[0].second = current.second;
                        }
                        records.push(current);
                        let mut cuts = prev.cuts.clone();
                        cuts.push(high);
                        plans.push(Plan {
                            frontier: area,
                            records,
                            cuts,
                            cost,
                        });
                    }
                }
            }
        }
        if plans.is_empty() {
            return Err(format!(
                "ring {} has no chain of districts with two courts and separate crossings ({viable} viable districts, widest pair {widest:.1} m)",
                6 - k
            ));
        }
        previous = plans;
    }
    let mut plan = previous.into_iter().min_by_key(|s| s.cost).unwrap();
    let mut zones = vec![0; BAYS];
    for (k, cut) in plan.cuts.windows(2).enumerate() {
        for &i in &order[count * cut[0] / 100..count * cut[1] / 100] {
            zones[i] = 5 - k as u8;
        }
    }
    plan.records.reverse();
    Ok((zones, plan.records))
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn spare_islets_and_a_winding_single_file_corridor_cannot_pay_for_rooms() {
        let mut z = vec![0; BAYS];
        let a = 3 * WIDTH + 4;
        let b = a + 28;
        z[a..=b].fill(1);
        for i in (9..ROWS - 3).step_by(2) {
            for j in (2..WIDTH - 2).step_by(2) {
                z[i * WIDTH + j] = 1;
            }
        }
        assert!(districts(z.iter().map(|&v| v == 1).collect(), &vec![2.; BAYS]).is_empty());
        let m = margins(&z.iter().map(|&v| v > 0).collect::<Vec<_>>());
        assert_eq!(width(&m, a, b), 6.4);
        assert_eq!(width(&m, a, 9 * WIDTH + 2), 0.);
    }
    #[test]
    fn adjacent_cuts_have_to_reach_the_same_district() {
        let a = (0..BAYS).map(|i| i / WIDTH == 7).collect::<Vec<_>>();
        let mut b = vec![false; BAYS];
        for i in [2, 24] {
            b[8 * WIDTH + i] = true;
            assert_eq!(separation(&a, &b), if i == 2 { 0. } else { 22. * SPAN });
        }
        let y = (0..BAYS)
            .map(|i| (i / WIDTH) as f32 * 0.6)
            .collect::<Vec<_>>();
        let (zones, records) = bands(&vec![true; BAYS], &y).unwrap();
        assert_eq!(zones[index(p(0., 0.)).unwrap()], 5);
        assert!(records.len() == 5 && records.iter().all(|r| r.viable() && r.second >= 24.));
    }
    #[test]
    fn an_obstruction_changes_the_width_of_the_best_return() {
        let square = vec![true; BAYS];
        let a = width(&margins(&square), 10 * WIDTH + 11, 10 * WIDTH + 39);
        let mut choke = square;
        for j in 0..ROWS {
            choke[j * WIDTH + 25] = j == 10;
        }
        let b = width(&margins(&choke), 10 * WIDTH + 11, 10 * WIDTH + 39);
        assert!(a > 48. && b == 6.4);
    }
}
