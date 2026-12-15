//! Reserve the paths that existed before the counter arrived. The town
//! freight survey protects a turning load, the daily errands protect a
//! walker and basket, and each doorway retains its full approach.
use super::{Access, route::RADIUS};
use std::collections::BTreeSet;
use wire::{
    P,
    commerce::Counter,
    harbor,
    lanes::{self, GOALS, MARKET, QUAY},
    p,
    terrain::town,
};

const BASKET: f32 = RADIUS + 0.05;
const PASS: f32 = RADIUS + BASKET + 0.06;

pub(super) struct Frontage {
    errands: Vec<(P, P)>,
}

fn beside(q: P, a: P, b: P, clearance: f32) -> bool {
    let d = b - a;
    let t = (q - a).dot(d) / d.dot(d).max(f32::EPSILON);
    q.dist(a + d * t.clamp(0., 1.)) > clearance
}

impl Frontage {
    pub fn survey(access: &Access) -> Self {
        let paths = access.streets;
        let grid = paths.grid;
        let seed = access.map.seed;
        let mut edges = BTreeSet::new();
        for goal in 0..GOALS {
            // Once two errands join they share the rest of the same field.
            let mut visited = BTreeSet::new();
            for from in 0..GOALS {
                let mut i = grid.cell(paths.destination(from)).unwrap();
                while visited.insert(i) {
                    let next = paths.next(i, goal, 1);
                    if next == i {
                        assert_eq!(grid.position(i), paths.destination(goal));
                        break;
                    }
                    // Protect the short look-ahead used when rounding corners.
                    let lead = paths.lead(grid.position(i), goal).unwrap();
                    for j in [next, grid.cell(lead).unwrap()] {
                        edges.insert((i.min(j), i.max(j)));
                    }
                    i = next;
                }
            }
        }
        let mut errands: Vec<_> = edges
            .into_iter()
            .map(|(a, b)| (grid.position(a), grid.position(b)))
            .collect();
        for id in 0..wire::RESIDENTS {
            let home = lanes::dwelling(seed, id);
            errands.push((home.door, home.approach));
        }
        for h in town::history(seed)
            .unwrap()
            .households
            .iter()
            .filter(|h| h.residents > 0)
        {
            errands.push((h.workplace, h.workplace));
        }
        for i in 1..paths.trail_len() {
            errands.push((paths.trail(i - 1), paths.trail(i)));
        }
        Self { errands }
    }

    pub fn fits(&self, access: &Access, table: Counter, point: P, stand: P) -> bool {
        let seed = access.map.seed;
        let paths = access.streets;
        let edge = table.half.len() + 0.06;
        if access
            .map
            .blocks
            .iter()
            .any(|b| b.contains(table.center, edge))
        {
            return false;
        }
        // Same turning envelope as town/verify.rs::freight. Protect every
        // segment, including the space between freight survey samples.
        let carry = harbor::HANDS.hypot(0.19) + harbor::RADIUS;
        if town::route(seed)
            .windows(2)
            .any(|e| table.blocks(e[0], e[1], carry) || !beside(point, e[0], e[1], carry + RADIUS))
            || self
                .errands
                .iter()
                .any(|&(a, b)| table.blocks(a, b, BASKET) || !beside(point, a, b, PASS))
        {
            return false;
        }
        let forward = (stand - point).unit();
        let right = p(forward.z, -forward.x);
        for x in [-table.half.x, table.half.x] {
            for z in [-table.half.z, table.half.z] {
                if !paths.clear(table.center + right * x + forward * z) {
                    return false;
                }
            }
        }
        // Customers must be able to join a public street and walk the
        // same way back after an unattended purchase.
        [QUAY, MARKET].into_iter().any(|goal| {
            let mut cell = paths.grid.cell(stand).unwrap();
            for _ in 0..paths.grid.cells() {
                let next = paths.next(cell, goal, 1);
                let a = paths.grid.position(cell);
                let b = paths.grid.position(next);
                if table.blocks(a, b, 0.31) || !beside(point, a, b, PASS) {
                    return false;
                }
                if next == cell {
                    return a == paths.destination(goal);
                }
                cell = next;
            }
            false
        })
    }
}
