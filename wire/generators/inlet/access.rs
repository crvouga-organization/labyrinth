//! Walking effort before streets, in equivalent level metres. A bridge is a
//! single extra connection between two measured banks. No grades are edited.
use super::*;
use std::{cmp::Reverse, collections::BinaryHeap};

pub(super) fn dry(land: &Land, q: P, freeboard: f32) -> bool {
    inside(q) && land.height(q) >= SEA + freeboard && land.water(q).is_none()
}

// Walk complete rows of the footprint, corners included. Adjacent samples
// are at most a metre apart. Return relief in metres and peak grade.
pub(super) fn patch(land: &Land, q: P, half: P, freeboard: f32) -> Option<(f32, f32)> {
    let n = (half.x * 2.).ceil() as i32;
    let m = (half.z * 2.).ceil() as i32;
    let step = p(half.x * 2. / n as f32, half.z * 2. / m as f32);
    let mut lo = f32::INFINITY;
    let mut hi = f32::NEG_INFINITY;
    let mut slope = 0f32;
    for j in 0..=m {
        for i in 0..=n {
            let at = q - half + p(step.x * i as f32, step.z * j as f32);
            if !dry(land, at, freeboard) {
                return None;
            }
            let h = land.height(at);
            lo = lo.min(h);
            hi = hi.max(h);
            if i > 0 {
                slope = slope.max((land.height(at - p(step.x, 0.)) - h).abs() / step.x);
            }
            if j > 0 {
                slope = slope.max((land.height(at - p(0., step.z)) - h).abs() / step.z);
            }
        }
    }
    Some((hi - lo, slope))
}

pub(super) fn contains(origin: P, q: P, margin: f32) -> bool {
    let a = q - origin;
    a.x.abs() <= HALF.x - margin && a.z.abs() <= HALF.z - margin
}

pub(super) struct Walk {
    edges: Vec<Vec<(usize, u32)>>,
    wide: Vec<bool>,
}

pub(super) struct Cost(Vec<u32>);
impl Cost {
    pub fn to(&self, q: P) -> f32 {
        let d = self.0[node(q)];
        if d == u32::MAX {
            f32::INFINITY
        } else {
            d as f32 * 0.01
        }
    }
}

impl Walk {
    pub fn survey(land: &Land) -> Self {
        let open: Vec<_> = (0..CELLS).map(|i| dry(land, point(i), 0.16)).collect();
        // A two-metre lattice point and its entire one-cell halo sit on
        // the same gentle dry ground. This conservative 4 m corridor
        // admits the downstream 2.68 m swept load with clearance to spare.
        let wide = (0..CELLS)
            .map(|i| open[i] && land.grade(i) <= 0.34 && neighbors(i).all(|j| open[j]))
            .collect();
        let mut edges = vec![Vec::new(); CELLS];
        for i in 0..CELLS {
            if !open[i] {
                continue;
            }
            for j in neighbors(i) {
                if j <= i || !open[j] {
                    continue;
                }
                if !open[i / WIDTH * WIDTH + j % WIDTH] || !open[j / WIDTH * WIDTH + i % WIDTH] {
                    continue;
                }
                let a = &land.cells[i];
                let b = &land.cells[j];
                let run = point(i).dist(point(j));
                let grade = (a.h - b.h).abs() / run;
                if grade > 0.40 || !dry(land, (point(i) + point(j)) * 0.5, 0.15) {
                    continue;
                }
                let effort = 1.
                    + grade * grade * 6.
                    + 0.14 * (a.soil.cover + b.soil.cover)
                    + 0.4 * (a.soil.flood + b.soil.flood);
                let cost = (run * effort * 100.).round() as u32;
                edges[i].push((j, cost));
                edges[j].push((i, cost));
            }
        }
        Self { edges, wide }
    }

    pub fn loaded(&self, q: P, origin: P) -> Vec<bool> {
        let mut seen = vec![false; CELLS];
        let mut pending = vec![node(q)];
        while let Some(i) = pending.pop() {
            if seen[i] || !self.wide[i] || !contains(origin, point(i), 2.) {
                continue;
            }
            seen[i] = true;
            for &(j, _) in &self.edges[i] {
                if i / WIDTH == j / WIDTH || i % WIDTH == j % WIDTH {
                    pending.push(j);
                }
            }
        }
        seen
    }

    pub fn cost(&self, from: P, bounds: Option<P>, bridge: Option<[P; 2]>) -> Cost {
        let mut cost = vec![u32::MAX; CELLS];
        let mut queue = BinaryHeap::new();
        let start = node(from);
        cost[start] = 0;
        queue.push(Reverse((0, start)));
        let span = bridge.map(|[a, b]| (node(a), node(b), (a.dist(b) * 100.) as u32));
        while let Some(Reverse((d, i))) = queue.pop() {
            if d != cost[i] {
                continue;
            }
            let mut visit = |j, weight| {
                if bounds.is_some_and(|o| !contains(o, point(j), 1.)) {
                    return;
                }
                let next = d + weight;
                if next < cost[j] {
                    cost[j] = next;
                    queue.push(Reverse((next, j)));
                }
            };
            for &(j, effort) in &self.edges[i] {
                visit(j, effort);
            }
            if let Some((a, b, effort)) = span {
                if i == a {
                    visit(b, effort);
                }
                if i == b {
                    visit(a, effort);
                }
            }
        }
        Cost(cost)
    }
}

// Count non-overlapping dry footprints with room around each. These are
// capacity witnesses only. The town owner remains free to choose its lots.
pub(super) fn capacity(land: &Land, s: Site, walk: &Cost) -> usize {
    let mut count = 0;
    for r in (-40..=40).step_by(8) {
        for c in (-48..=48).step_by(8) {
            let q = s.origin + p(c as f32, r as f32);
            if !walk.to(q).is_finite()
                || land.cells[node(q)].soil.flood > 0.25
                || [
                    s.landing,
                    s.wheel + MILL_OFFSET,
                    s.market,
                    s.well,
                    s.bridge,
                    s.beacon,
                    s.exit,
                ]
                .into_iter()
                .any(|a| q.dist(a) < 9.)
            {
                continue;
            }
            if patch(land, q, p(3., 3.), 0.8)
                .is_some_and(|(relief, grade)| relief <= 1.45 && grade <= 0.31)
            {
                count += 1;
            }
        }
    }
    count
}
