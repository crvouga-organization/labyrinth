//! Anisotropic A* on a coarse survey, followed by exact checks of the
//! proposed spans. An invalid chord removes an edge, never a whole seed.
use super::land::{CLEAR, GRADE, Journey, Land, span};
use std::{cmp::Reverse, collections::BinaryHeap};
use wire::{P, p, region};

const STEPS: [(isize, isize); 16] = [
    (1, 0),
    (2, 1),
    (1, 1),
    (1, 2),
    (0, 1),
    (-1, 2),
    (-1, 1),
    (-2, 1),
    (-1, 0),
    (-2, -1),
    (-1, -1),
    (-1, -2),
    (0, -1),
    (1, -2),
    (1, -1),
    (2, -1),
];

#[derive(Clone, Copy)]
pub(super) enum Traffic {
    Goods,
    Foot,
}

impl Traffic {
    fn price(self, trip: Journey) -> f32 {
        match self {
            Self::Goods => trip.effort,
            Self::Foot => trip.foot,
        }
    }

    // Carrying a load around a bend takes room and extra steps. Without
    // this term, alternating cheap diagonals can beat one steady traverse.
    fn turn(self, a: P, b: P) -> f32 {
        self.price(Journey::turn(a, b))
    }
}

struct Station {
    q: P,
    y: f32,
    drag: f32,
    slope: P,
    rejected: u16,
}

pub(super) struct Survey {
    rows: Vec<Station>,
    width: usize,
    first: usize,
    last: usize,
}

impl Survey {
    pub fn new(land: &impl Land, a: P, b: P, spacing: f32) -> Self {
        Self::with_margin(land, a, b, spacing, 0.)
    }

    pub fn with_margin(land: &impl Land, a: P, b: P, spacing: f32, extra: f32) -> Self {
        let room = (a.dist(b) * 0.5).max(36.) + extra;
        let lo = p(a.x.min(b.x) - room, a.z.min(b.z) - room);
        let size = p(a.x.max(b.x) + room, a.z.max(b.z) + room) - lo;
        let width = (size.x / spacing).ceil() as usize + 1;
        let height = (size.z / spacing).ceil() as usize + 1;
        let index = |q: P| {
            let u = (q - lo) * (1. / spacing);
            u.z.round() as usize * width + u.x.round() as usize
        };
        let (first, last) = (index(a), index(b));
        let mut rows: Vec<_> = (0..width * height)
            .map(|i| {
                let q = if i == first {
                    a
                } else if i == last {
                    b
                } else {
                    lo + p((i % width) as f32, (i / width) as f32) * spacing
                };
                let y = land.dry(q).unwrap_or(f32::INFINITY);
                let drag = if y.is_finite() { land.drag(q) } else { 0. };
                Station {
                    q,
                    y,
                    drag,
                    slope: P::default(),
                    rejected: 0,
                }
            })
            .collect();
        // Rasterize only the overlap of each expanded foundation and the
        // search area. Final segment tests still use the true rectangles.
        for wall in land.blocks() {
            let half = wall.half + p(CLEAR, CLEAR);
            let low = (wall.center - half - lo) * (1. / spacing);
            let high = (wall.center + half - lo) * (1. / spacing);
            for j in low.z as usize..(high.z.ceil() as usize + 1).min(height) {
                for i in low.x as usize..(high.x.ceil() as usize + 1).min(width) {
                    let site = &mut rows[j * width + i];
                    if wall.contains(site.q, CLEAR) {
                        site.y = f32::INFINITY;
                    }
                }
            }
        }
        for i in width..rows.len() - width {
            if i % width == 0 || i % width == width - 1 {
                continue;
            }
            let diff = |d: usize| {
                let rise = rows[i + d].y - rows[i - d].y;
                if rise.is_finite() {
                    rise / (2. * spacing)
                } else {
                    0.
                }
            };
            rows[i].slope = p(diff(1), diff(width));
        }
        Self {
            rows,
            width,
            first,
            last,
        }
    }

    fn search(
        &mut self,
        land: &impl Land,
        use_by: Traffic,
        check_frontier: bool,
    ) -> Option<Vec<(usize, usize)>> {
        let n = self.rows.len();
        let end = self.rows[self.last].q;
        // Heading is part of the state. Paying slightly more to reach a
        // station lined up for its next turn can be cheaper overall.
        let stride = STEPS.len();
        let start = self.first * stride;
        let mut costs = vec![u32::MAX; n * stride];
        let mut parent = vec![u32::MAX; n * stride];
        let mut open = BinaryHeap::new();
        costs[start] = 0;
        open.push(Reverse((0, 0, start)));
        while let Some(Reverse((_, known, state))) = open.pop() {
            if known != costs[state] {
                continue;
            }
            let i = state / stride;
            // Many candidate walks may cross the same bad ridge. After a
            // few lazy passes, check every newly reached chord once before
            // expanding it. Its arrival heading uniquely identifies it.
            if check_frontier && state != start {
                let prev = parent[state] as usize / stride;
                if span(land, self.rows[prev].q, self.rows[i].q).is_none() {
                    self.rows[i].rejected |= 1 << ((state % stride + 8) % stride);
                    continue;
                }
            }
            if i == self.last {
                let mut route = vec![(i, 0)];
                let mut k = state;
                while k != start {
                    let from = parent[k] as usize;
                    route.push((from / stride, k % stride));
                    k = from;
                }
                route.reverse();
                return Some(route);
            }
            let a = &self.rows[i];
            let arrival = (state != start).then(|| {
                let prev = parent[state] as usize / stride;
                (a.q - self.rows[prev].q).unit()
            });
            for (d, (dx, dz)) in STEPS.into_iter().enumerate() {
                if a.rejected & (1 << d) != 0 {
                    continue;
                }
                let x = (i % self.width).wrapping_add_signed(dx);
                let z = (i / self.width).wrapping_add_signed(dz);
                if x >= self.width || z >= n / self.width {
                    continue;
                }
                let j = z * self.width + x;
                let next = j * stride + d;
                if costs[next] <= known || j == self.first {
                    continue;
                }
                let b = &self.rows[j];
                let v = b.q - a.q;
                let run = v.len();
                let rise = b.y - a.y;
                if !rise.is_finite() || rise.abs() > GRADE * run {
                    continue;
                }
                let side = p(-v.z, v.x) * (1. / run);
                let mut trip = Journey::default();
                trip.step(
                    run,
                    rise,
                    (a.slope + b.slope).dot(side) * 0.5,
                    (a.drag + b.drag) * 0.5,
                );
                // Round edges up and the straight-line lower bound down
                // to thousandths of a metre. Tile order resolves exact ties.
                let turn = arrival.map_or(0., |dir| use_by.turn(dir, v * (1. / run)));
                let candidate = known + ((use_by.price(trip) + turn) * 1000.).ceil() as u32;
                if candidate < costs[next] {
                    costs[next] = candidate;
                    parent[next] = state as u32;
                    open.push(Reverse((
                        candidate + (b.q.dist(end) * 1000.) as u32,
                        candidate,
                        next,
                    )));
                }
            }
        }
        None
    }

    pub fn route(&mut self, land: &impl Land, traffic: Traffic) -> Option<Vec<P>> {
        let mut retries = 0;
        loop {
            let raw = self.search(land, traffic, retries >= 8)?;
            let mut path = Vec::with_capacity(raw.len());
            let mut prices = vec![0.];
            let mut valid = true;
            for pair in raw.windows(2) {
                let (i, d) = pair[0];
                let j = pair[1].0;
                let a = self.rows[i].q;
                let b = self.rows[j].q;
                path.push(a);
                if let Some(trip) = span(land, a, b) {
                    prices.push(prices.last().unwrap() + traffic.price(trip));
                } else {
                    self.rows[i].rejected |= 1 << d;
                    self.rows[j].rejected |= 1 << ((d + 8) % 16);
                    valid = false;
                }
            }
            if valid {
                path.push(self.rows[self.last].q);
                return Some(smooth(land, traffic, &path, &prices));
            }
            retries += 1;
        }
    }
}

// A walker looks ahead over several strides. Keep a longer sightline
// only if the actual ground still supports it at comparable effort.
fn smooth(land: &impl Land, traffic: Traffic, raw: &[P], price: &[f32]) -> Vec<P> {
    let mut path = vec![raw[0]];
    let mut i = 0;
    while i + 1 < raw.len() {
        let mut next = i + 1;
        for j in (i + 2..=(i + 8).min(raw.len() - 1)).rev() {
            if raw[i].dist(raw[j]) <= 4. * region::STEP
                && let Some(direct) = span(land, raw[i], raw[j])
                && traffic.price(direct) <= (price[j] - price[i]) * 1.012
            {
                next = j;
                break;
            }
        }
        path.push(raw[next]);
        i = next;
    }
    // Relax corners in alternating directions. Never slide a bend across
    // a wall or onto a wet bank, even when both original spans were dry.
    for k in 0..4 {
        for j in 1..path.len() - 1 {
            let i = if k % 2 == 0 { j } else { path.len() - 1 - j };
            let (a, b, c) = (path[i - 1], path[i], path[i + 1]);
            let price = |q: P| {
                Some(
                    traffic.price(span(land, a, q)?)
                        + traffic.price(span(land, q, c)?)
                        + traffic.turn((q - a).unit(), (c - q).unit()),
                )
            };
            let old = price(b).unwrap();
            for t in [0.5, 0.25, 0.125] {
                let q = b + ((a + c) * 0.5 - b) * t;
                if let Some(new) = price(q)
                    && new <= old * 1.003
                {
                    path[i] = q;
                    break;
                }
            }
        }
    }
    path
}
