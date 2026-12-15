//! Routes grow with the village. Every new path must be kept open to the
//! next household. Only the final footprint and tread samples survive.
use super::*;
use std::{cmp::Reverse, collections::BinaryHeap};

pub(super) struct Streets {
    pub open: Vec<bool>,
    pub traffic: Vec<u16>,
    pub frontage: Vec<f32>,
}

fn lower_bound(i: usize, j: usize) -> u32 {
    let x = (i % WIDTH).abs_diff(j % WIDTH) as u32;
    let z = (i / WIDTH).abs_diff(j / WIDTH) as u32;
    10 * x.max(z) + 4 * x.min(z)
}

impl Streets {
    pub fn new(land: &Land) -> Self {
        Self {
            open: land.open.clone(),
            traffic: vec![0; CELLS],
            frontage: vec![8.; CELLS],
        }
    }

    pub fn occupy(&mut self, b: Block) {
        for i in patch(b.center, b.half + p(PAD, PAD)) {
            assert_eq!(self.traffic[i], 0, "new claim across a lane");
            self.open[i] = false;
        }
    }

    fn pass(&mut self, i: usize, trips: u16) {
        assert!(self.open[i], "blocked street at {:?}", point(i));
        if self.traffic[i] == 0 {
            let at = point(i);
            for j in patch(at, p(8., 8.)) {
                self.frontage[j] = self.frontage[j].min(point(j).dist(at));
            }
        }
        self.traffic[i] += trips;
    }

    // Price a whole neighbourhood on the same walking graph used for
    // its actual footpaths. Return equivalent metres of level packed lane.
    pub fn effort(&self, land: &Land, origin: P) -> Vec<f32> {
        self.search(land, node(origin), None, None)
            .0
            .into_iter()
            .map(|v| {
                if v == u32::MAX {
                    f32::INFINITY
                } else {
                    v as f32 * SPACING / 10.
                }
            })
            .collect()
    }

    pub fn walk(&self, land: &Land, a: P, b: P, proposal: Option<Block>) -> Option<Vec<usize>> {
        let start = node(a);
        let goal = node(b);
        let (cost, from) = self.search(land, start, Some(goal), proposal);
        if cost[goal] == u32::MAX {
            return None;
        }
        let mut path = vec![goal];
        let mut back = goal;
        while back != start {
            back = from[back];
            path.push(back);
        }
        Some(path)
    }

    // A* for an actual walk, Dijkstra for the survey. Charge for ascent,
    // descent, runoff and unbroken ground. No cutting diagonal corners.
    fn search(
        &self,
        land: &Land,
        start: usize,
        goal: Option<usize>,
        proposal: Option<Block>,
    ) -> (Vec<u32>, Vec<usize>) {
        let clear = |i: usize| self.open[i] && !proposal.is_some_and(|r| r.contains(point(i), PAD));
        let mut cost = vec![u32::MAX; CELLS];
        let mut from = vec![start; CELLS];
        if !clear(start) || goal.is_some_and(|end| !clear(end)) {
            return (cost, from);
        }
        let mut queue = BinaryHeap::new();
        cost[start] = 0;
        queue.push(Reverse((0, 0, start)));
        while let Some(Reverse((_, g, i))) = queue.pop() {
            if Some(i) == goal {
                break;
            }
            if g > cost[i] {
                continue;
            }
            for (j, diagonal) in land::neighbors(i) {
                if !clear(j)
                    || diagonal
                        && (!clear(i / WIDTH * WIDTH + j % WIDTH)
                            || !clear(j / WIDTH * WIDTH + i % WIDTH))
                {
                    continue;
                }
                let distance = if diagonal { 14 } else { 10 };
                let grade = (land.height[i] - land.height[j]) / SPACING;
                let incline = grade * grade * if diagonal { 0.5 } else { 1. };
                let rough = if self.traffic[j] == 0 { 0.7 } else { 0. };
                let effort = 1. + rough + 6. * incline + 0.36 * land.runoff[j];
                let next = g + (distance as f32 * effort).round() as u32;
                if next < cost[j] {
                    cost[j] = next;
                    from[j] = i;
                    queue.push(Reverse((
                        next + goal.map_or(0, |end| lower_bound(j, end)),
                        next,
                        j,
                    )));
                }
            }
        }
        (cost, from)
    }

    pub fn use_path(&mut self, path: &[usize], trips: u16) {
        for &i in path {
            self.pass(i, trips);
        }
    }

    pub fn connect(&mut self, land: &Land, a: P, b: P, trips: u16) {
        let path = self
            .walk(land, a, b, None)
            .unwrap_or_else(|| panic!("unreachable {a:?} to {b:?}"));
        self.use_path(&path, trips);
    }

    pub fn public(&mut self, land: &Land, mill: Lot, boats: u16, skiffs: u16) {
        self.occupy(mill.block);
        // Cartloads run from the pier mouth to the crossing, then on
        // towards the inland fields. A shoulder is kept open on each side.
        for j in node(LANDING) / WIDTH..ROWS {
            let z = point(j * WIDTH).z;
            let q = p(lane(z + COUNTRY), z);
            let loads = if z < START.z { boats - skiffs } else { boats };
            self.pass(node(q), 12 + 4 * loads);
        }
        for (a, b, n) in [
            (STALL, WELL_SIDE, 16),
            (LIGHT_DOOR, LANDING, 5),
            (land.beach, START, skiffs),
            (land.west, land.beach, 3),
            (mill.door, BRIDGE, 8),
            (INTAKE, mill.door, 11),
            (exit(), BRIDGE, 6),
        ] {
            self.connect(land, a, b, n);
        }
    }

    pub fn wear(&self, land: &Land, lots: &[Lot]) -> Vec<u8> {
        let mut wear = vec![0; CELLS];
        for (i, &trips) in self.traffic.iter().enumerate() {
            if trips == 0 {
                continue;
            }
            let at = point(i);
            // Shoulder-to-shoulder traffic broadens the tread. Boots also
            // spread out around wet patches at the foot of a slope.
            let load = trips as f32 / (trips as f32 + 9.);
            let width = 0.81 + 1.13 * load + 0.14 * land.runoff[i];
            for j in patch(at, p(width, width)) {
                let d = (point(j).dist(at) / width).min(1.);
                let falloff = 1. - d * d * (3. - 2. * d);
                let used = ((0.27 + 0.87 * load).min(1.) * falloff * 255.).round() as u8;
                wear[j] = wear[j].max(used);
            }
        }
        for (i, value) in wear.iter_mut().enumerate() {
            if *value > 0 && (!land.open[i] || lots.iter().any(|b| b.block.contains(point(i), 0.)))
            {
                *value = 0;
            }
        }
        wear
    }
}
