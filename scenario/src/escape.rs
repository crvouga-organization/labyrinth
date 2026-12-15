//! Independent review walker. Search the published collision footprints,
//! without using the generator's connectivity tree or moving any player.
use super::{Step, Walk};
use std::collections::{BTreeMap, VecDeque};
use wire::{Layout, P, country, p, valley};

type Cell = (i32, i32);
const PITCH: f32 = 32.;

fn centre((i, j): Cell) -> P {
    // The central column is 48 m wide and the central row is 64 m deep.
    let axis = |n: i32, extra: f32| n as f32 * PITCH + n.signum() as f32 * extra;
    valley::CENTRE + p(axis(i, 8.), axis(j, 16.))
}

// Cardinal segments only. Expand each rectangle by the traveller's radius
// and a little clearance. Looking just at the midpoint misses wider cells.
fn clear(map: &Layout, a: P, b: P) -> bool {
    let d = (a - b) * 0.5;
    let mid = (a + b) * 0.5;
    valley::walls(map.seed)
        .iter()
        .chain(&map.blocks)
        .all(|wall| {
            let offset = mid - wall.center;
            offset.x.abs() > wall.half.x + d.x.abs() + 0.5
                || offset.z.abs() > wall.half.z + d.z.abs() + 0.5
        })
}

impl Walk {
    /// Continue the same route from the step recorded with a local checkpoint.
    pub fn resume_escape(map: &Layout, index: usize) -> Option<Self> {
        let mut walk = Self::escape(map)?;
        if index >= walk.steps.len() {
            return None;
        }
        walk.steps.drain(..index);
        walk.index = index;
        Some(walk)
    }
    /// Breadth-first search from both lateral approaches. Every step after
    /// planning goes through the same input path as a normal walking tour.
    pub fn escape(map: &Layout) -> Option<Self> {
        let mut queue = VecDeque::new();
        let mut parent = BTreeMap::new();
        for door in valley::PORTALS.iter().filter(|door| door.outward.x != 0.) {
            let first = ((door.center.x / PITCH).round() as i32, 0);
            let approach = door.center - door.outward * (PITCH * 0.5);
            if clear(map, approach, centre(first)) {
                parent.insert(first, first);
                queue.push_back(first);
            }
        }
        while let Some((i, j)) = queue.pop_front() {
            let here = centre((i, j));
            for (slot, exit) in valley::exits(map.seed).iter().enumerate() {
                if here != exit.center - exit.outward * (PITCH * 0.5) {
                    continue;
                }
                let beyond = exit.center + exit.outward * 6.;
                if !clear(map, here, beyond) {
                    continue;
                }
                let mut route = vec![here];
                let mut cell = (i, j);
                while parent[&cell] != cell {
                    cell = parent[&cell];
                    route.push(centre(cell));
                }
                let mut walk = Self::default();
                const TRACK: f32 = -300.;
                let start = centre(cell);
                let x = start.x - start.x.signum() * PITCH;
                let approach = [p(country::trail(TRACK), TRACK), p(x, TRACK), p(x, start.z)];
                walk.steps.extend(
                    map.route()
                        .into_iter()
                        .take_while(|q| q.z < TRACK)
                        .chain(approach)
                        .chain(route.into_iter().rev())
                        .map(Step::Walk),
                );
                // Wait clear of the swept volume. A closed leaf must
                // physically rise before the walker tries to pass.
                if slot < valley::DRIVES - valley::PORTALS.len() {
                    walk.steps
                        .push_back(Step::Walk(exit.center - exit.outward * 3.));
                    walk.steps
                        .push_back(Step::Passage(slot + valley::PORTALS.len()));
                }
                walk.steps.push_back(Step::Walk(beyond));
                return Some(walk);
            }
            for next in [(i + 1, j), (i - 1, j), (i, j + 1), (i, j - 1)] {
                let q = centre(next);
                if !parent.contains_key(&next)
                    && valley::depth(q) > 0.
                    && valley::outer_depth(map.seed, q) < 0.
                    && clear(map, here, q)
                {
                    parent.insert(next, (i, j));
                    queue.push_back(next);
                }
            }
        }
        None
    }
}
