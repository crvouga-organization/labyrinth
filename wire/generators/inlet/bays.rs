//! Offline terrain test shared by the inlet and the masonry workshops.
//! The result is indexed by valley::grid. It contains neither walls nor
//! a suggested route. Use the natural inlet, even after earthworks exist.
use wire::{P, harbor::SEA, inlet, p, valley::grid};

pub const REACH: f32 = 210.;
pub const MIN_BAYS: usize = 1200;
pub const FREEBOARD: f32 = 0.35;
pub const GRADE: f32 = 0.48;

/// Reachable ground after handing the fine yard to the waterworks.
/// Keep the full reservation for measuring space outside the walls.
pub fn intake(reserved: &[bool]) -> Vec<bool> {
    let start = grid::index(p(0., -42.)).unwrap();
    let mut seen = vec![false; grid::BAYS];
    if reserved[start] && !grid::inside_yard(grid::centre(start)) {
        let mut stack = vec![start];
        seen[start] = true;
        while let Some(i) = stack.pop() {
            for d in 0..grid::EDGES.len() {
                let Some(j) = grid::step(i, d) else {
                    continue;
                };
                if !seen[j] && reserved[j] && !grid::inside_yard(grid::centre(j)) {
                    seen[j] = true;
                    stack.push(j);
                }
            }
        }
    }
    seen
}

pub(crate) fn apron(connected: &[bool], gate: P) -> bool {
    [gate, gate + p(0., grid::SPAN)]
        .into_iter()
        .all(|q| grid::index(q).is_some_and(|i| connected[i]))
}

// Test all 25 vertices, including the common edge with a neighbour, and
// the 40 grades *inside* the closed 8 m square. A cliff just beyond its
// far edge must not remove another full bay of usable land.
pub(crate) fn supported(sample: impl Fn(isize, isize) -> (f32, bool)) -> bool {
    const R: isize = (grid::SPAN / (2. * inlet::STEP)) as isize;
    let mut previous = [0.; (2 * R + 1) as usize];
    for z in -R..=R {
        let mut west = 0.;
        for x in -R..=R {
            let (h, wet) = sample(x, z);
            let at = (x + R) as usize;
            if wet
                || h < SEA + FREEBOARD
                || (x > -R && (h - west).abs() > GRADE * inlet::STEP)
                || (z > -R && (h - previous[at]).abs() > GRADE * inlet::STEP)
            {
                return false;
            }
            west = h;
            previous[at] = h;
        }
    }
    true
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
// The search caches the same support on the original survey lattice.
// verify::certify compares it with a fresh read of the serialized page.
pub(crate) fn on_terrain(sample: impl Fn(P) -> (f32, bool)) -> Vec<bool> {
    let mut band = Band::new();
    let inside =
        band.component(|q| supported(|x, z| sample(q + p(x as f32, z as f32) * inlet::STEP)));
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
