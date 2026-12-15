//! The same two-metre vertices feed the shed, the cart and the meadow.
//! No tracks, buildings, trees or generated wall runs enter this survey.
use std::{cmp::Reverse, collections::BinaryHeap};
use wire::{P, basin, harbor, inlet, p, region::STEP, valley::grid};

pub use basin::{ROWS as H, WIDTH as W};
pub const N: usize = W * H;
pub const BLOCKED: u32 = u32::MAX;

pub fn point(i: usize) -> P {
    p(
        basin::WEST + (i % W) as f32 * STEP,
        basin::SOUTH + (i / W) as f32 * STEP,
    )
}

pub fn index(q: P) -> Option<usize> {
    if !(basin::WEST..=basin::EAST).contains(&q.x) || !(basin::SOUTH..=basin::NORTH).contains(&q.z)
    {
        return None;
    }
    let x = ((q.x - basin::WEST) / STEP).round() as usize;
    let z = ((q.z - basin::SOUTH) / STEP).round() as usize;
    Some(z * W + x)
}

#[derive(Clone, Copy, Default)]
pub struct Cell {
    pub y: f32,
    pub grade: f32,
    pub moisture: f32,
    pub fertility: f32,
    pub flood: f32,
    pub cover: f32,
    pub runoff: f32,
    pub dry: bool,
    pub reserved: bool,
    pub ridge: bool,
}

pub struct Land {
    pub cells: Vec<Cell>,
    pub start: usize,
    pub seed: u64,
    pub ways: Vec<(usize, u32)>,
}

/// Prefer developing beyond the outer frame. In narrow catchments the
/// unoccupied lee flanks are still useful land, so the actual hard limit is
/// the surveyed works and their apron, not the bounding rectangle.
pub fn clearance(q: P) -> f32 {
    let x = (grid::WEST - q.x).max(q.x - grid::EAST).max(0.);
    let z = (grid::SOUTH - q.z).max(q.z - grid::NORTH).max(0.);
    x.hypot(z).min(q.len() - 200.)
}

/// Each occupied bay, including the yard, needs room for its abutments.
/// A full bay beyond the walls keeps roots, the shore and cart travel clear.
/// Offsetting the query (rather than clipping the bay index) includes the
/// apron beyond the grid edges as well.
pub fn protected(zones: &[u8], q: P) -> bool {
    if q.x < grid::WEST - grid::SPAN
        || q.x >= grid::EAST + grid::SPAN
        || q.z < grid::SOUTH - grid::SPAN
        || q.z >= grid::NORTH + grid::SPAN
    {
        return false;
    }
    let offsets = [-grid::SPAN, 0., grid::SPAN];
    offsets.into_iter().any(|z| {
        offsets.into_iter().any(|x| {
            let at = q + p(x, z);
            grid::inside_yard(at) || grid::index(at).is_some_and(|i| zones[i] != 0)
        })
    })
}

impl Land {
    pub fn survey(seed: u64) -> Self {
        let zones = wire::region::strata::Formation::for_page(seed).zones;
        let village = inlet::site(seed);
        let start = index(village.exit).expect("village exit outside watershed");
        let mut cells = Vec::with_capacity(N);
        for i in 0..N {
            let q = point(i);
            let y = basin::height(seed, q.x, q.z).expect("missing island vertex");
            let soil = basin::island_soil(seed, q.x, q.z).unwrap();
            let (moisture, fertility, flood, cover) = if inlet::inside(q) {
                let s = inlet::soil(seed, q);
                (s.moisture, s.fertility, s.flood, s.cover)
            } else {
                // Older watershed releases only surveyed part of the island.
                (
                    soil.damp,
                    1. - (soil.damp - 0.56).abs(),
                    soil.runoff,
                    soil.damp,
                )
            };
            let r = q - village.origin;
            let town = r.x.abs() <= inlet::HALF.x && r.z.abs() <= inlet::HALF.z;
            let apron = clearance(q);
            let reserve = protected(zones, q) || q.dist(village.beacon) < 5.;
            let dry = y > harbor::SEA + 0.35 && inlet::water(seed, q).is_none();
            cells.push(Cell {
                y,
                grade: 0.,
                moisture,
                fertility,
                flood,
                cover,
                runoff: soil.runoff,
                dry,
                reserved: reserve || town,
                ridge: apron < grid::SPAN * 2.,
            });
        }
        let ways = super::approach::crossings(seed);
        let mut result = Self {
            cells,
            start,
            seed,
            ways,
        };
        result.grades();
        result
    }

    pub fn grades(&mut self) {
        let cells = &mut self.cells;
        for i in W..N - W {
            if rim(i) {
                continue;
            }
            cells[i].grade = neighbors(i)
                .map(|j| (cells[j].y - cells[i].y).abs() / STEP)
                .into_iter()
                .fold(0., f32::max);
        }
    }

    /// Available run along one edge of the navigation grid. Diagonal steps
    /// also test the two side vertices and the normals of both real triangles.
    pub fn run(&self, i: usize, j: usize, clear: &impl Fn(usize) -> bool) -> Option<f32> {
        if !clear(j) {
            return None;
        }
        let rise = (self.cells[i].y - self.cells[j].y).abs();
        if matches!(i.abs_diff(j), 1 | W) {
            return (rise <= STEP * 0.48).then_some(STEP);
        }
        let x = i / W * W + j % W;
        let z = j / W * W + i % W;
        if !clear(x) || !clear(z) {
            return None;
        }
        let heights = [i, j, x, z].map(|v| self.cells[v].y);
        diagonal(heights, i.abs_diff(j) == W + 1, STEP * 0.48)
            .then_some(STEP * std::f32::consts::SQRT_2)
    }

    // Rise and haul effort use the cartway model with a small steering margin.
    pub fn access(&self, passable: impl Fn(usize) -> bool) -> Vec<u32> {
        let mut cost = vec![BLOCKED; N];
        let mut queue = BinaryHeap::new();
        for &(i, d) in &self.ways {
            if !self.cells[i].dry || !passable(i) {
                continue;
            }
            cost[i] = d;
            queue.push(Reverse((d, i)));
        }
        while let Some(Reverse((d, i))) = queue.pop() {
            if d != cost[i] || rim(i) {
                continue;
            }
            let clear = |k: usize| self.cells[k].dry && !self.cells[k].reserved && passable(k);
            for j in [
                i - 1,
                i + 1,
                i - W,
                i + W,
                i - W - 1,
                i - W + 1,
                i + W - 1,
                i + W + 1,
            ] {
                if cost[j] <= d {
                    continue;
                }
                let Some(run) = self.run(i, j, &clear) else {
                    continue;
                };
                let rise = (self.cells[j].y - self.cells[i].y).abs();
                let effort = run + rise * rise * 3.8 / run + 0.64 * rise;
                let next = d + (effort * 1000.).round() as u32;
                if next < cost[j] {
                    cost[j] = next;
                    queue.push(Reverse((next, j)));
                }
            }
        }
        cost
    }
}

/// Terrain splits every quad along SW–NE. Gradient components meet at
/// the vertex opposite that shared edge in each of the two triangles.
fn diagonal([a, b, x, z]: [f32; 4], along_edge: bool, limit: f32) -> bool {
    let (lo, hi, corners) = if along_edge {
        (a, b, [x, z])
    } else {
        (x, z, [a, b])
    };
    corners
        .into_iter()
        .all(|v| (v - lo).powi(2) + (v - hi).powi(2) <= limit * limit)
}

pub fn neighbors(i: usize) -> [usize; 4] {
    [i - 1, i + 1, i - W, i + W]
}

pub fn rim(i: usize) -> bool {
    i < W || i >= N - W || i % W == 0 || i % W == W - 1
}

#[cfg(test)]
#[test]
fn diagonal_obeys_both_half_slopes_and_the_ground_split() {
    assert!(diagonal([0., 1., 0.5, 0.5], true, 0.72));
    assert!(!diagonal([0., 1., 0.5, 0.], true, 0.72));
    assert!(!diagonal([0., 0., 0.8, 0.], true, 1.));
    assert!(diagonal([0., 0., 0.8, 0.], false, 1.));
}

#[cfg(test)]
#[test]
fn the_wall_apron_covers_edge_bays_and_leaves_unoccupied_flanks_clear() {
    let mut zones = [0; grid::BAYS];
    zones[0] = 1;
    let q = grid::centre(0);
    assert!(protected(&zones, q));
    assert!(protected(&zones, q - p(grid::SPAN, grid::SPAN)));
    assert!(protected(&zones, p(0., 0.)));
    assert!(!protected(&zones, q + p(2. * grid::SPAN, 0.)));
}

#[cfg(test)]
#[test]
fn cart_access_cannot_cut_a_diagonal_wet_corner() {
    let mut land = Land {
        cells: vec![Cell::default(); N],
        start: N / 2,
        seed: 0,
        ways: vec![(N / 2, 0)],
    };
    let i = land.start;
    let j = i + W + 1;
    land.cells[i].dry = true;
    land.cells[j].dry = true;
    assert_eq!(land.access(|_| true)[j], BLOCKED);
    land.cells[i + 1].dry = true;
    assert_ne!(land.access(|_| true)[j], BLOCKED);
    land.cells[i + 1].y = STEP * 0.49;
    assert_eq!(land.access(|_| true)[j], BLOCKED);
}

/// Summed areas count every possible alignment and every intervening sample.
pub struct Sum(Vec<i64>);
impl Sum {
    pub fn from(f: impl Fn(usize) -> i64) -> Self {
        let mut sums = vec![0; (W + 1) * (H + 1)];
        for z in 0..H {
            let mut line = 0;
            for x in 0..W {
                line += f(z * W + x);
                sums[(z + 1) * (W + 1) + x + 1] = sums[z * (W + 1) + x + 1] + line;
            }
        }
        Self(sums)
    }
    pub fn over(&self, i: usize, x: usize, z: usize) -> i64 {
        let a = (i / W - z) * (W + 1) + i % W;
        let b = (i / W + z + 1) * (W + 1) + i % W;
        self.0[b + x + 1] - self.0[b - x] - self.0[a + x + 1] + self.0[a - x]
    }
}
