//! Offline terrain test shared by the inlet and the masonry workshops.
//! The result is indexed by valley::grid. It contains neither walls nor
//! a suggested route. Use the natural inlet, even after earthworks exist.
use wire::{P, harbor::SEA, inlet, p, valley::grid};

pub const REACH: f32 = 210.;
pub const MIN_BAYS: usize = 1200;
pub const FREEBOARD: f32 = 0.35;
pub const GRADE: f32 = 0.48;

// Every 2 m vertex of the closed bay, plus its four incident grades.
// This bounds a 6.4 m wide corridor and includes the common edge with
// its neighbour. Disconnected diagonal corners cannot serve as passages.
pub(crate) fn safe(h: f32, wet: bool, adjacent: impl FnOnce() -> [f32; 4]) -> bool {
    h >= SEA + FREEBOARD
        && !wet
        && adjacent()
            .into_iter()
            .all(|z| (z - h).abs() <= GRADE * inlet::STEP)
}

pub(crate) struct Band {
    neighbors: Vec<[usize; 4]>,
    seen: Vec<bool>,
    nodes: Vec<usize>,
}

impl Band {
    pub(crate) fn new() -> Self {
        let mut neighbors = vec![[grid::BAYS; 4]; grid::BAYS];
        for (i, edges) in neighbors.iter_mut().enumerate() {
            for (d, j) in edges.iter_mut().enumerate() {
                if let Some(k) = grid::step(i, d) {
                    let q = grid::centre(k);
                    if q.dot(q) <= REACH * REACH {
                        *j = k;
                    }
                }
            }
        }
        Self {
            neighbors,
            seen: vec![false; grid::BAYS + 1],
            nodes: Vec::with_capacity(grid::BAYS),
        }
    }
    pub(crate) fn component(&mut self, open: impl Fn(P) -> bool) -> &[usize] {
        self.nodes.clear();
        let start = grid::index(p(0., 0.)).unwrap();
        if !open(grid::centre(start)) {
            return &[];
        }
        self.seen.fill(false);
        self.seen[start] = true;
        self.seen[grid::BAYS] = true;
        self.nodes.push(start);
        let mut position = 0;
        while position < self.nodes.len() {
            let i = self.nodes[position];
            position += 1;
            for j in self.neighbors[i] {
                if self.seen[j] {
                    continue;
                }
                self.seen[j] = true;
                if open(grid::centre(j)) {
                    self.nodes.push(j);
                }
            }
        }
        &self.nodes
    }
}

// Recheck a single finished page without a dependency on a running game.
// For the whole-island search the inlet compiler caches these same tests
// in a summed-area table. verify::certify compares the recovered count.
pub(crate) fn on_terrain(sample: impl Fn(P) -> (f32, bool)) -> Vec<bool> {
    let mut band = Band::new();
    let r = (grid::SPAN / (2. * inlet::STEP)) as i32;
    let inside = band.component(|q| {
        for z in -r..=r {
            for x in -r..=r {
                let v = q + p(x as f32, z as f32) * inlet::STEP;
                let (h, wet) = sample(v);
                if !safe(h, wet, || {
                    [p(1., 0.), p(-1., 0.), p(0., 1.), p(0., -1.)]
                        .map(|d| sample(v + d * inlet::STEP).0)
                }) {
                    return false;
                }
            }
        }
        true
    });
    let mut mask = vec![false; grid::BAYS];
    for &i in inside {
        mask[i] = true;
    }
    mask
}

/// Reachable 8 m bays before town or maze work. Call once per offline
/// survey and keep the mask alongside the downstream capacity analysis.
#[allow(dead_code)]
pub fn connected(seed: u64) -> Vec<bool> {
    on_terrain(|q| {
        (
            inlet::height(seed, q).expect("bay outside island survey"),
            inlet::water(seed, q).is_some(),
        )
    })
}
