//! Two different planar bounds on the release data. This never follows
//! the route planner's graph, or uses the generator's upper/lower split.
//! Static masonry is treated as unclimbable. Live contact, sliding on a
//! grade and actual carrying are tested separately in the expedition.
use std::collections::VecDeque;
use wire::{
    P, harbor, p, region, stream,
    valley::{self, Portal, grid, lock},
};

// Player capsule in physics::World. A square inscribed in that capsule
// is a subset of the space required by a player at ground level.
const RADIUS: f32 = 0.31;
const GAP: f32 = 0.01; // lateral shutter clearance in physics::lock
const FREE: u8 = 0;
const SOLID: u8 = 1;
const REACHED: u8 = 2;

struct Floor {
    origin: P,
    width: usize,
    step: f32,
    cells: Vec<u8>,
}

impl Floor {
    fn new(step: f32) -> Self {
        // One unoccupied bay beyond every wall, including corner returns.
        let origin = p(grid::WEST - grid::SPAN, grid::SOUTH - grid::SPAN);
        let width = ((grid::EAST + grid::SPAN - origin.x) / step) as usize + 1;
        let rows = ((grid::NORTH + grid::SPAN - origin.z) / step) as usize + 1;
        Self {
            origin,
            width,
            step,
            cells: vec![FREE; width * rows],
        }
    }

    fn point(&self, i: usize) -> P {
        self.origin + p((i % self.width) as f32, (i / self.width) as f32) * self.step
    }

    fn index(&self, q: P) -> usize {
        let d = (q - self.origin) * (1. / self.step);
        d.z.round() as usize * self.width + d.x.round() as usize
    }

    fn reached(&self, q: P) -> bool {
        self.cells[self.index(q)] == REACHED
    }

    fn cover(&mut self, centre: P, half: P, padding: f32) {
        let centre = centre - self.origin;
        let extent = half + p(padding, padding);
        let low = (centre - extent) * (1. / self.step);
        let high = (centre + extent) * (1. / self.step);
        let x = low.x.ceil().max(0.) as usize;
        let end = (high.x.floor() as isize + 1).clamp(0, self.width as isize) as usize;
        if x >= end {
            return;
        }
        let rows = self.cells.len() / self.width;
        let first = low.z.ceil().max(0.) as usize;
        let last = (high.z.floor() as isize + 1).clamp(0, rows as isize) as usize;
        for z in first..last {
            let base = z * self.width;
            self.cells[base + x..base + end].fill(SOLID);
        }
    }

    fn shutter(&mut self, gate: Portal, padding: f32) {
        let w = gate.half_width - GAP;
        let d = lock::DEPTH * 0.5;
        let half = if gate.outward.x == 0. {
            p(w, d)
        } else {
            p(d, w)
        };
        self.cover(gate.center, half, padding);
    }

    fn flood(&mut self, from: P, ground: Option<&[f32]>) {
        let first = self.index(from);
        assert_eq!(self.cells[first], FREE, "obstructed apron at {from:?}");
        self.cells[first] = REACHED;
        let mut queue = VecDeque::from([first]);
        let w = self.width;
        while let Some(i) = queue.pop_front() {
            if i < w || i + w >= self.cells.len() || i % w == 0 || i % w == w - 1 {
                assert!(
                    ground.is_some(),
                    "the closed district leaks to the exterior at {:?}",
                    self.point(i)
                );
                continue;
            }
            let edges = [
                i - 1,
                i + 1,
                i - w,
                i + w,
                i - w - 1,
                i - w + 1,
                i + w - 1,
                i + w + 1,
            ];
            for &j in &edges[..if ground.is_some() { 4 } else { 8 }] {
                if self.cells[j] != FREE {
                    continue;
                }
                if let Some(h) = ground
                    && (h[j] < harbor::SEA + 0.5 || (h[j] - h[i]).abs() > 0.61 * self.step)
                {
                    continue;
                }
                self.cells[j] = REACHED;
                queue.push_back(j);
            }
        }
    }
}

// Project only walls that rise above the feet throughout the approach.
// The half-metre grid contains vertices of both the coarse and fine
// contact meshes. Omitting a doubtful run makes the bypass test harder.
fn stands_above_ground(seed: u64, wall: &wire::Block) -> bool {
    let edge = wall.half + p(RADIUS, RADIUS);
    let low = wall.center - edge;
    let high = wall.center + edge;
    let step = wire::terrain::SPACING;
    let ticks = |a: f32, b: f32| (a / step).floor() as i32..=(b / step).ceil() as i32;
    ticks(low.z, high.z).all(|z| {
        ticks(low.x, high.x).all(|x| {
            let y = region::height(seed, x as f32 * step, z as f32 * step);
            y + RADIUS < wall.top
        })
    })
}

fn check_sill(seed: u64, door: Portal) {
    let side = p(door.outward.z, -door.outward.x);
    let count = (door.half_width * 2. / 0.25).ceil() as i32;
    for i in 0..=count {
        let q = door.center + side * (door.half_width * (2. * i as f32 / count as f32 - 1.));
        for depth in [-lock::DEPTH * 0.5, 0., lock::DEPTH * 0.5] {
            let at = q + door.outward * depth;
            let gap = door.base - region::height(seed, at.x, at.z);
            assert!(
                gap < 1.76 && gap + lock::LIFT > 1.76,
                "seed {seed}, shutter at {at:?} has {gap} m closed clearance"
            );
        }
    }
}

fn survey(seed: u64) -> usize {
    let site = lock::site(seed);
    check_sill(seed, site.gate);
    check_sill(seed, site.shortcut);
    let high = site.gate.center + site.gate.outward * 4.;
    let low = site.gate.center - site.gate.outward * 4.;
    let intake = p(0., region::WALL_START - 4.);

    // Flood backwards with both shutters down. Omit ALL hinged leaves,
    // daylight doors, trees, water and slope restrictions. Even a diagonal
    // corner touch connects two cells. Block a 25 cm cell only if the
    // inscribed square intersects stone at every point in the cell, with
    // 2 cm extra slack. A continuous ground path would leave a connected
    // trail in this deliberately generous mask.
    let mut closed = Floor::new(0.25);
    let pad = RADIUS * std::f32::consts::FRAC_1_SQRT_2 - closed.step * 0.5 - 0.02;
    for wall in valley::walls(seed) {
        if stands_above_ground(seed, wall) {
            closed.cover(wall.center, wall.half, pad);
        }
    }
    closed.shutter(site.gate, pad);
    closed.shutter(site.shortcut, pad);
    closed.flood(high, None);
    assert!(
        closed.reached(intake),
        "seed {seed} intake disconnected from upper court"
    );
    assert!(closed.reached(site.shortcut.center + site.shortcut.outward * 4.));
    for q in [
        low,
        site.plate,
        site.ballast,
        valley::gates(seed)[0].center,
        site.shortcut.center - site.shortcut.outward * 4.,
    ] {
        assert!(!closed.reached(q), "seed {seed} bypass from {q:?}");
    }

    // Independently under-count useful floor. Lift only the main gate,
    // keep wickets and shortcut closed. Reserve the entire one-metre
    // square plus body clearance at each surviving sample. Adjacent dry
    // samples must meet the compiler's 0.61 m/m grade criterion. This is a
    // plan-area estimate, not a claim about every contact on the slopes.
    let mut open = Floor::new(1.);
    let pad = RADIUS + open.step * 0.5;
    let layout = domain::layout(seed, sim::Rules::load());
    for wall in valley::walls(seed).iter().chain(&layout.blocks) {
        open.cover(wall.center, wall.half, pad);
    }
    open.shutter(site.shortcut, pad);
    for w in valley::wicket::sites(seed) {
        let half = p(valley::wicket::HALF, valley::wicket::THICK * 0.5);
        let size = if w.outward.x == 0. {
            half
        } else {
            p(half.z, half.x)
        };
        open.cover(w.center, size, pad);
    }
    let (x0, z0) = region::key(open.origin);
    let (x1, z1) = region::key(open.point(open.cells.len() - 1));
    for x in x0..=x1 {
        for z in z0..=z1 {
            for tree in region::trees(seed, (x, z)) {
                open.cover(tree.pos, p(tree.radius(), tree.radius()), pad);
            }
        }
    }
    open.cover(
        site.plate + p(0., lock::STOP),
        p(lock::ROLL, lock::ROLL),
        pad,
    );
    let ground: Vec<_> = (0..open.cells.len())
        .map(|i| {
            let q = open.point(i);
            region::height(seed, q.x, q.z)
        })
        .collect();
    open.flood(low, Some(&ground));
    for q in [high, intake, valley::gates(seed)[0].center] {
        assert!(open.reached(q), "seed {seed} no open path to {q:?}");
    }
    let bays = valley::bays(seed);
    open.cells
        .iter()
        .enumerate()
        .filter(|&(i, state)| {
            let q = open.point(i);
            *state == REACHED
                && closed.reached(q)
                && grid::index(q).is_some_and(|j| bays[j] & grid::ACTIVE != 0)
        })
        .count()
}

// A substantial new district must offer at least 64 full bay-equivalents
// of usable floor, excluding the mill, outside paths and the approach.
const MINIMUM_M2: usize = (64. * grid::SPAN * grid::SPAN) as usize;

#[test]
fn side_passages_do_not_bypass_the_main_lock() {
    let area = survey(7);
    println!("seed 7 newly reachable district floor {area} m²");
    assert!(area >= MINIMUM_M2);
}

#[test]
#[ignore = "all compiled pages and additional seeds at quarter-metre resolution"]
fn every_district_opens_substantial_new_ground() {
    let mut areas = Vec::new();
    for seed in (0..valley::PAGES as u64).chain([stream(41, 177), stream(9, 124)]) {
        areas.push((survey(seed), seed));
    }
    areas.sort_unstable();
    println!(
        "newly reachable floor (m², seed), min {:?}, median {:?}, max {:?}",
        areas[0],
        areas[areas.len() / 2],
        areas.last().unwrap()
    );
    assert!(areas[0].0 >= MINIMUM_M2, "{areas:?}");
}
