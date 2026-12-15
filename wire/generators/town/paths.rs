//! Weighted round trips over the measured floor. A path costs less once
//! broken in, but sustained cross-traffic also makes a frontage more valuable.
use super::*;
use std::{cmp::Reverse, collections::BinaryHeap};

pub(super) struct Streets {
    open: Vec<bool>,
    loaded: Vec<bool>,
    traffic: Vec<u16>,
    links: Vec<u8>,
    reserve: Vec<f32>,
    pub frontage: Vec<f32>,
    pub crossings: u32,
}

fn lower_bound(i: usize, j: usize) -> u32 {
    let x = (i % WIDTH).abs_diff(j % WIDTH) as u32;
    let z = (i / WIDTH).abs_diff(j / WIDTH) as u32;
    100 * x.max(z) + 41 * x.min(z)
}

impl Streets {
    // A disused lane grows over. The last trace remains a right of way to a
    // standing door. New frontage prices follow today's trade very quickly.
    pub fn age(&mut self) {
        for t in &mut self.traffic {
            *t = (*t / 3).max(u16::from(*t > 0));
        }
        self.frontage.iter_mut().for_each(|price| *price *= 0.35);
    }

    pub fn new(land: &Land) -> Self {
        let obstacles = civic(land.site, land.deck);
        let loaded = (0..CELLS)
            .map(|i| {
                if !land.open[i] || land.grade[i] > ROAD_GRADE {
                    return false;
                }
                let q = land.point(i);
                land.margin(q) >= CARRY
                    && !obstacles.iter().any(|b| b.contains(q, CARRY))
                    && land::neighbors(i).all(|(j, _)| land.open[j])
            })
            .collect();
        let mut streets = Self {
            open: land.open.clone(),
            loaded,
            traffic: vec![0; CELLS],
            links: vec![0; CELLS],
            reserve: vec![0.; CELLS],
            frontage: vec![0.; CELLS],
            crossings: 0,
        };
        streets.occupy(land, mill(land.site).block);
        streets
    }

    pub fn clear(&self, land: &Land, b: Block) -> bool {
        land.patch(b.center, b.half + square(1.80))
            .all(|i| self.reserve[i] == 0. || !b.contains(land.point(i), self.reserve[i]))
    }

    pub fn occupy(&mut self, land: &Land, b: Block) {
        assert!(self.clear(land, b), "new claim across a lane");
        for i in land.patch(b.center, b.half + square(CARRY)) {
            if b.contains(land.point(i), PAD) {
                self.open[i] = false;
            }
            self.loaded[i] = false;
        }
    }

    // With a goal, A* gives an actual walk. Without one this is the entire
    // travel-price field from a workplace, including the price of a river detour.
    fn search(
        &self,
        land: &Land,
        start: usize,
        goal: Option<usize>,
        proposal: Option<Block>,
        loaded: bool,
    ) -> (Vec<u32>, Vec<usize>) {
        let mask = if loaded { &self.loaded } else { &self.open };
        let clear = |i: usize| mask[i] && !proposal.is_some_and(|r| r.contains(land.point(i), PAD));
        let mut cost = vec![u32::MAX; CELLS];
        let mut from = vec![start; CELLS];
        if !clear(start) || goal.is_some_and(|i| !clear(i)) {
            return (cost, from);
        }
        let mut queue = BinaryHeap::new();
        cost[start] = 0;
        queue.push(Reverse((0, 0, start)));
        while let Some(Reverse((_, g, i))) = queue.pop() {
            if goal == Some(i) {
                break;
            }
            if g > cost[i] {
                continue;
            }
            for (j, diag) in land::neighbors(i) {
                if !clear(j)
                    || diag
                        && (!clear(i / WIDTH * WIDTH + j % WIDTH)
                            || !clear(j / WIDTH * WIDTH + i % WIDTH))
                {
                    continue;
                }
                let distance = if diag { 141 } else { 100 };
                let grade = (land.floor[i] - land.floor[j]) / SPACING;
                let incline = grade * grade * if diag { 0.5 } else { 1. };
                let soil = &land.soil[j];
                let rough = (0.68 + 0.29 * soil.cover + 0.34 * soil.flood + 0.21 * land.runoff[j])
                    / (1. + self.traffic[j] as f32 * 0.14);
                let effort = 1. + rough + (if loaded { 12. } else { 6. }) * incline;
                let next = g + (distance as f32 * effort).round() as u32;
                if next < cost[j] {
                    cost[j] = next;
                    from[j] = i;
                    let h = goal.map_or(0, |end| lower_bound(j, end));
                    queue.push(Reverse((next + h, next, j)));
                }
            }
        }
        (cost, from)
    }

    pub fn prices(&self, land: &Land, at: P) -> Vec<u32> {
        self.search(land, land.node(at), None, None, false).0
    }

    pub fn walk(
        &self,
        land: &Land,
        a: P,
        b: P,
        proposal: Option<Block>,
        loaded: bool,
    ) -> Option<Vec<usize>> {
        let start = land.node(a);
        let goal = land.node(b);
        let (cost, from) = self.search(land, start, Some(goal), proposal, loaded);
        if cost[goal] == u32::MAX {
            return None;
        }
        let mut path = vec![goal];
        let mut back = goal;
        while back != start {
            back = from[back];
            path.push(back);
        }
        path.reverse();
        Some(path)
    }

    pub fn use_path(&mut self, land: &Land, path: &[usize], trips: u16, freight: bool) {
        if trips == 0 {
            return;
        }
        let mut banks = [false; 2];
        let span = land.deck.half.x.max(land.deck.half.z);
        for edge in path.windows(2) {
            for (i, j) in [(edge[0], edge[1]), (edge[1], edge[0])] {
                let delta = j as isize - i as isize;
                let bit = match delta.unsigned_abs() {
                    1 => 0,
                    WIDTH => 2,
                    d if d == WIDTH - 1 => 4,
                    _ => 6,
                };
                self.links[i] |= 1 << (bit + (delta < 0) as usize);
            }
        }
        for &i in path {
            assert!(self.open[i]);
            let q = land.point(i);
            if land.deck.contains(q, 0.01) {
                let d = (q - land.deck.center).dot(land.site.across);
                if d.abs() >= span - SPACING {
                    banks[(d > 0.) as usize] = true;
                }
            }
            self.traffic[i] = self.traffic[i]
                .checked_add(trips)
                .expect("lane traffic overflow");
            let junction = self.links[i].count_ones() >= 3;
            let load = self.traffic[i] as f32 / (self.traffic[i] as f32 + 11.);
            let commerce = load * if junction { 1.40 } else { 1. };
            self.reserve[i] = self.reserve[i].max(if freight { 1.80 } else { 1.12 + 0.38 * load });
            for j in land.patch(q, square(4.)) {
                let proximity = 1. - land.point(j).dist(q) / 4.;
                self.frontage[j] = self.frontage[j].max(commerce * proximity);
            }
        }
        if banks == [true, true] {
            self.crossings += trips as u32;
        }
    }

    pub fn connect(&mut self, land: &Land, a: P, b: P, trips: u16) {
        let path = self
            .walk(land, a, b, None, false)
            .unwrap_or_else(|| panic!("unreachable {a:?} to {b:?}"));
        self.use_path(land, &path, trips, false);
    }

    /// A load going inland can follow earlier fish and flour traffic, or
    /// leave it. No lane, bridge waypoint or privileged bend is prescribed.
    pub fn freight(&mut self, land: &Land, trips: u16) -> Vec<P> {
        let site = land.site;
        let path = self
            .walk(land, site.landing, site.exit, None, true)
            .expect("no loaded walk between landing and inland track");
        self.use_path(land, &path, trips, true);
        // Remove half-metre stair steps only if the segment stays in the
        // certified loaded corridor, within a footprint of the original path.
        let mut route = vec![site.landing];
        let mut start = 0;
        while start + 1 < path.len() {
            let a = *route.last().unwrap();
            let mut end = (start + 5).min(path.len() - 1);
            while end > start + 1 {
                let b = land.point(path[end]);
                let equal = |k: usize| a + (b - a) * (k as f32 / (end - start) as f32);
                if (1..end - start).all(|k| equal(k).dist(land.point(path[start + k])) <= 0.30)
                    && (1..12).all(|k| self.loaded[land.node(a + (b - a) * (k as f32 / 12.))])
                {
                    break;
                }
                end -= 1;
            }
            route.push(land.point(path[end]));
            start = end;
        }
        *route.last_mut().unwrap() = site.exit;
        route
    }

    pub fn wear(&self, land: &Land) -> Vec<u8> {
        let mut wear = vec![0; CELLS];
        for (i, &trips) in self.traffic.iter().enumerate() {
            if trips == 0 {
                continue;
            }
            let q = land.point(i);
            let load = trips as f32 / (trips as f32 + 10.);
            let crossing = if self.links[i].count_ones() >= 3 {
                0.29
            } else {
                0.
            };
            let width = 0.82 + 1.19 * load + 0.15 * land.runoff[i] + crossing;
            for j in land.patch(q, square(width)) {
                if !self.open[j] {
                    continue;
                }
                let d = (land.point(j).dist(q) / width).min(1.);
                let falloff = 1. - d * d * (3. - 2. * d);
                let used = ((0.26 + 0.91 * load).min(1.) * falloff * 255.).round() as u8;
                wear[j] = wear[j].max(used);
            }
        }
        wear
    }
}
