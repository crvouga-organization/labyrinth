//! Both stages of succession use the same walkable ground, swept disks
//! and conflict costs. During stand growth each trunk is a proposal.
//! During later succession those surviving trunks are fixed obstacles.
use std::{cmp::Reverse, collections::BinaryHeap};
use wire::{
    P, basin, harbor, haven, inlet, p, port, region,
    terrain::{SPACING, town},
    valley,
};

const STEP: f32 = region::STEP;
const W: usize = basin::WIDTH;
const N: usize = W * basin::ROWS;
const ISLAND: Grid = Grid {
    origin: p(basin::WEST, basin::SOUTH),
    step: STEP,
    width: W,
    rows: basin::ROWS,
};
type Disk = (P, f32);
type Cost = (u32, u32);
const UNREACHED: Cost = (u32::MAX, u32::MAX);

#[derive(Clone, Copy)]
struct Grid {
    origin: P,
    step: f32,
    width: usize,
    rows: usize,
}

impl Grid {
    fn port(seed: u64) -> Self {
        Self {
            origin: inlet::site(seed).origin - inlet::HALF,
            step: SPACING,
            width: (2. * inlet::HALF.x / SPACING) as usize + 1,
            rows: (2. * inlet::HALF.z / SPACING) as usize + 1,
        }
    }
    fn point(self, i: usize) -> P {
        self.origin + p((i % self.width) as f32, (i / self.width) as f32) * self.step
    }
    fn cell(self, q: P) -> usize {
        let c = (q - self.origin) * self.step.recip();
        c.z.round() as usize * self.width + c.x.round() as usize
    }
    fn edge(self, i: usize) -> bool {
        let w = self.width;
        i < w || i >= w * (self.rows - 1) || i % w == 0 || i % w + 1 == w
    }
    fn adjacent(self, i: usize) -> impl Iterator<Item = usize> {
        let w = self.width;
        [
            (i >= w).then_some(i.wrapping_sub(w)),
            (i + w < w * self.rows).then_some(i + w),
            (i % w > 0).then_some(i.wrapping_sub(1)),
            (i % w + 1 < w).then_some(i + 1),
        ]
        .into_iter()
        .flatten()
    }
    fn area(self, q: P, extent: P) -> impl Iterator<Item = usize> {
        let lo = (q - self.origin - extent) * self.step.recip();
        let hi = (q - self.origin + extent) * self.step.recip();
        (lo.z.ceil() as usize..=(hi.z as usize).min(self.rows - 1))
            .flat_map(move |z| {
                (lo.x.ceil() as usize..=(hi.x as usize).min(self.width - 1))
                    .map(move |x| z * self.width + x)
            })
            .filter(move |&i| {
                let d = self.point(i) - q;
                d.x.abs() <= extent.x && d.z.abs() <= extent.z
            })
    }
    // Sweep a half-metre body across every edge. A trunk midway along
    // an edge is half a step farther from both of its endpoints.
    fn footprint(self, (q, radius): Disk) -> impl Iterator<Item = usize> {
        let reach = (radius + 0.50).hypot(self.step * 0.5);
        self.area(q, p(reach, reach))
            .filter(move |&i| self.point(i).dist(q) < reach)
    }
}

struct Terrain {
    grid: Grid,
    height: Vec<f32>,
    claims: Vec<u16>,
}

impl Terrain {
    fn survey(grid: Grid, seed: u64, fixed: &[Disk], proposals: &[Disk]) -> Self {
        let bridge = town::bridge(seed);
        let pier = harbor::pier(seed);
        let land = haven::site(seed);
        let center = inlet::site(seed).origin;
        let mut height = vec![f32::INFINITY; grid.width * grid.rows];
        for (i, level) in height.iter_mut().enumerate() {
            let q = grid.point(i);
            let d = q - center;
            // Resolve the town once at its real half-metre spacing.
            // Only the border vertices belong to both ground meshes.
            if grid.step == STEP
                && (grid.edge(i) || d.x.abs() < inlet::HALF.x && d.z.abs() < inlet::HALF.z)
                || valley::works(seed, q)
            {
                continue;
            }
            let h = port::floor(seed, q);
            if bridge.contains(q, 0.)
                || pier.contains(q, 0.)
                || h > harbor::SEA + 0.35
                    && inlet::water(seed, q).is_none()
                    && land.pond_stage(q).is_none_or(|stage| h >= stage + 0.04)
            {
                *level = h;
            }
        }
        for b in port::buildings(seed).iter().chain(valley::walls(seed)) {
            for i in grid.area(b.center, b.half + p(0.65, 0.65)) {
                height[i] = f32::INFINITY;
            }
        }
        for &disk in fixed {
            for i in grid.footprint(disk) {
                height[i] = f32::INFINITY;
            }
        }
        let mut claims = vec![0; height.len()];
        for &disk in proposals {
            for i in grid.footprint(disk) {
                claims[i] += 1;
            }
        }
        Self {
            grid,
            height,
            claims,
        }
    }

    // Lexicographic cost. A long, clear detour always beats losing a
    // plant. Length and climb are in the same units on both grids.
    fn walk(&self, entries: impl IntoIterator<Item = (usize, Cost)>) -> Walk {
        let mut cost = vec![UNREACHED; self.height.len()];
        let mut via = vec![usize::MAX; self.height.len()];
        let mut heap = BinaryHeap::new();
        for (i, (hits, effort)) in entries {
            if !self.height[i].is_finite() {
                continue;
            }
            cost[i] = (hits + u32::from(self.claims[i]), effort);
            via[i] = i;
            heap.push(Reverse((cost[i], i)));
        }
        while let Some(Reverse((at, i))) = heap.pop() {
            if cost[i] != at {
                continue;
            }
            for j in self.grid.adjacent(i) {
                let rise = (self.height[i] - self.height[j]).abs();
                if rise > self.grid.step * 0.5 {
                    continue;
                }
                let next = (
                    at.0 + u32::from(self.claims[j]),
                    at.1 + (self.grid.step * 50.) as u32 + (rise * 100.) as u32,
                );
                if next < cost[j] {
                    via[j] = i;
                    cost[j] = next;
                    heap.push(Reverse((next, j)));
                }
            }
        }
        Walk { cost, via }
    }
}

struct Walk {
    cost: Vec<Cost>,
    via: Vec<usize>,
}
impl Walk {
    fn nearest(&self, grid: Grid, goal: P, usable: impl Fn(P) -> bool) -> Option<usize> {
        grid.footprint((goal, 5.25))
            .filter(|&i| self.cost[i] != UNREACHED && usable(grid.point(i)))
            .min_by_key(|&i| self.cost[i])
    }

    fn mark(&self, mut i: usize, trail: &mut [bool]) -> usize {
        loop {
            trail[i] = true;
            if i == self.via[i] {
                return i;
            }
            i = self.via[i];
        }
    }

    // A nucleus is a habitat growth origin. If its approach has been
    // cut off, find a true interior with at least one connected tile of
    // usable ground. Isolated mask pixels and thin fringes do not count.
    fn stand(&self, ground: &Terrain, center: P, cover: impl Fn(P) -> f32) -> Option<usize> {
        let core = self.nearest(ISLAND, center, |q| cover(q) > 0.8);
        if core.is_some_and(|i| self.cost[i].0 == 0) {
            return core;
        }
        let mut seen = vec![false; N];
        let mut choices = Vec::new();
        let inside = |i: usize| self.cost[i] != UNREACHED && cover(ISLAND.point(i)) > 0.8;
        for start in 0..N {
            if seen[start] || !inside(start) {
                continue;
            }
            let mut patch = vec![start];
            seen[start] = true;
            let mut k = 0;
            while k < patch.len() {
                let i = patch[k];
                for j in ISLAND.adjacent(i) {
                    if !seen[j]
                        && inside(j)
                        && (ground.height[i] - ground.height[j]).abs() <= STEP * 0.5
                    {
                        seen[j] = true;
                        patch.push(j);
                    }
                }
                k += 1;
            }
            if patch.len() >= region::CELLS.pow(2) {
                choices.extend(
                    patch
                        .into_iter()
                        .filter(|&i| ISLAND.adjacent(i).all(inside)),
                );
            }
        }
        choices.into_iter().chain(core).min_by_key(|&i| {
            (
                self.cost[i].0,
                (ISLAND.point(i).dist(center) * 100.) as u32,
                self.cost[i].1,
            )
        })
    }
}

pub(super) struct Trail {
    country: Vec<bool>,
    town: Vec<bool>,
    fine: Grid,
}

impl Trail {
    pub fn conflicts(&self, disk: Disk) -> bool {
        disk.1 > 0.
            && (ISLAND.footprint(disk).any(|i| self.country[i])
                || self.fine.footprint(disk).any(|i| self.town[i]))
    }
}

pub(super) fn plan(
    seed: u64,
    fixed: impl Iterator<Item = Disk>,
    proposals: impl Iterator<Item = Disk>,
) -> Trail {
    let fixed: Vec<_> = fixed.collect();
    let proposals: Vec<_> = proposals.filter(|&(_, r)| r > 0.).collect();
    let land = haven::site(seed);
    let fine = Grid::port(seed);
    let start = inlet::site(seed).exit;
    let town = Terrain::survey(fine, seed, &fixed, &proposals);
    let local = town.walk([(fine.cell(start), (0, 0))]);
    let mut entries = Vec::new();
    for (i, &cost) in local.cost.iter().enumerate() {
        if cost == UNREACHED || !fine.edge(i) {
            continue;
        }
        let q = fine.point(i);
        let j = ISLAND.cell(q);
        if j < N && ISLAND.point(j) == q {
            entries.push((j, cost));
        }
    }
    let country = Terrain::survey(ISLAND, seed, &fixed, &proposals);
    let walk = country.walk(entries.iter().copied());
    let mut trail = Trail {
        country: vec![false; N],
        town: vec![false; local.cost.len()],
        fine,
    };
    let bank = ISLAND
        .area(land.pond, p(land.radius, land.radius) * 1.4)
        .filter(|&i| {
            walk.cost[i] != UNREACHED
                && ISLAND.adjacent(i).any(|j| {
                    let q = ISLAND.point(j);
                    land.pond_stage(q)
                        .is_some_and(|stage| port::floor(seed, q) < stage)
                })
        })
        .min_by_key(|&i| walk.cost[i]);
    for (name, center, end) in [
        (
            "forest",
            land.forest,
            walk.stand(&country, land.forest, |q| land.forest(q)),
        ),
        (
            "pasture",
            land.plain,
            walk.stand(&country, land.plain, |q| land.plain(q)),
        ),
        (
            "field",
            land.farm,
            walk.nearest(ISLAND, land.farm, |q| land.field(q)),
        ),
        ("pond bank", land.pond, bank),
    ] {
        let end = end.unwrap_or_else(|| panic!(
            "island {seed} cannot reach {name} {center:?} from {start:?} through {} border vertices with {} fixed trunks",
            entries.len(), fixed.len()
        ));
        let border = walk.mark(end, &mut trail.country);
        local.mark(fine.cell(ISLAND.point(border)), &mut trail.town);
    }
    trail
}

#[cfg(test)]
mod tests {
    use super::*;

    fn ground() -> Terrain {
        Terrain {
            grid: ISLAND,
            height: vec![f32::INFINITY; N],
            claims: vec![0; N],
        }
    }

    fn route(ground: &Terrain, start: usize, goal: P) -> Option<Trail> {
        let walk = ground.walk([(start, (0, 0))]);
        let end = walk.nearest(ISLAND, goal, |_| true)?;
        let mut country = vec![false; N];
        walk.mark(end, &mut country);
        Some(Trail {
            country,
            town: vec![false; N],
            fine: ISLAND,
        })
    }

    #[test]
    fn a_midstep_stem_blocks_the_short_walk_but_not_the_detour() {
        let mut g = ground();
        let start = ISLAND.cell(p(-16., 0.));
        let goal = p(16., 0.);
        let trunk = (p(1., 0.6), 0.17);
        for i in ISLAND.footprint(trunk) {
            g.claims[i] += 1;
        }
        g.height[start..=ISLAND.cell(goal)].fill(0.);
        let direct = route(&g, start, goal).unwrap();
        assert!(direct.conflicts(trunk));
        assert!(!direct.conflicts((trunk.0, 0.)));
        g.height[start + W..=ISLAND.cell(goal) + W].fill(0.);
        let open = route(&g, start, goal).unwrap();
        assert!(!open.conflicts(trunk));
    }

    #[test]
    fn two_passes_remain_choices_until_both_are_claimed() {
        let mut g = ground();
        let start = ISLAND.cell(p(-16., 0.));
        let goal = p(16., 0.);
        for i in start..=ISLAND.cell(goal) {
            g.height[i] = 0.;
            g.height[i + W] = 0.;
        }
        let saddle = ISLAND.cell(p(0., 0.));
        g.claims[saddle] = 1;
        let clear = route(&g, start, goal).unwrap();
        assert!(!clear.country[saddle] && clear.country[saddle + W]);
        g.claims[saddle + W] = 2;
        let contested = route(&g, start, goal).unwrap();
        assert!(contested.country[saddle] && !contested.country[saddle + W]);
        g.height[saddle] = 1.25;
        let steep = route(&g, start, goal).unwrap();
        assert!(steep.country[saddle + W] && !steep.country[saddle]);
        g.height[saddle + W] = f32::INFINITY;
        assert!(route(&g, start, goal).is_none());
    }

    #[test]
    fn an_unreachable_nucleus_needs_a_substantial_connected_interior() {
        let mut g = ground();
        let start = ISLAND.cell(p(0., 0.));
        let center = p(64., 0.);
        for i in ISLAND.area(p(0., 0.), p(16., 16.)) {
            g.height[i] = 0.;
        }
        let walk = g.walk([(start, (0, 0))]);
        assert!(walk.nearest(ISLAND, center, |_| true).is_none());
        assert!(walk.stand(&g, center, |_| 0.8).is_none());
        assert!(
            walk.stand(&g, center, |q| if q.z == 0. { 1. } else { 0. })
                .is_none()
        );
        let i = walk.stand(&g, center, |_| 1.).unwrap();
        assert!(walk.cost[i] != UNREACHED);
        assert!(ISLAND.adjacent(i).all(|j| walk.cost[j] != UNREACHED));
    }
}
