//! Trace the walk backwards from the seller's feet. Prefer the surveyed
//! way home and detour around the new counter where those headings cross it.
use super::Access;
use std::{cmp::Reverse, collections::BinaryHeap};
use wire::{
    Block, P, RESIDENTS,
    commerce::{
        Channel, Counter, Port,
        format::{Duty, STEP_LIMIT},
    },
    harbor, husbandry,
    lanes::{self, DIRECTIONS, HOMES, STEP, Streets},
    p, port,
    terrain::town::{self, Trade},
};

// Same shoulder clearance as domain/src/village/walking.rs.
pub(super) const RADIUS: f32 = 0.265;

struct Street {
    seed: u64,
    paths: Streets<'static>,
    table: Option<Counter>,
    decks: [Block; 2],
}

impl Street {
    // Reuse the dry, connected mask. Match the diagonal, grade and deck
    // limits in lanes/compile.rs::field for every alternative heading.
    fn open(&self, a: P, b: P) -> bool {
        let diagonal = a.x != b.x && a.z != b.z;
        if self.table.is_some_and(|table| table.blocks(a, b, RADIUS))
            || !self.paths.clear(b)
            || diagonal && !(self.paths.clear(p(a.x, b.z)) && self.paths.clear(p(b.x, a.z)))
        {
            return false;
        }
        let ha = port::floor(self.seed, a);
        let hb = port::floor(self.seed, b);
        let rise = (hb - ha).abs();
        let deck = |q, h| self.decks.iter().any(|d| d.contains(q, 0.) && d.top == h);
        rise <= 0.71 * STEP * if diagonal { 1.41 } else { 1. }
            && (rise <= 0.28 || deck(a, ha) == deck(b, hb))
    }

    fn walk(&self, point: P, id: usize) -> Vec<P> {
        let grid = self.paths.grid;
        let start = grid.cell(point).unwrap();
        let home = lanes::dwelling(self.seed, id).approach;
        let end = grid.cell(home).unwrap();
        assert_eq!(grid.position(start), point);
        assert!(self.paths.clear(point) && self.paths.clear(home));
        // A* on the eight lane headings. Cardinal steps cost 100, diagonals
        // 141. Leaving the worn way home costs one extra half-metre.
        let remaining = |i: usize| {
            let x = (i % grid.width).abs_diff(end % grid.width);
            let z = (i / grid.width).abs_diff(end / grid.width);
            100 * x.max(z) + 41 * x.min(z)
        };
        let mut best = vec![usize::MAX; grid.cells()];
        let mut prior = vec![usize::MAX; grid.cells()];
        let mut queue = BinaryHeap::from([Reverse((remaining(start), 0, start))]);
        best[start] = 0;
        while let Some(Reverse((_, cost, i))) = queue.pop() {
            if cost != best[i] {
                continue;
            }
            if i == end {
                let mut walk = vec![home];
                let mut cell = end;
                while cell != start {
                    cell = prior[cell];
                    walk.push(grid.position(cell));
                }
                assert!((2..=STEP_LIMIT + 1).contains(&walk.len()));
                return walk;
            }
            let preferred = usize::from(self.paths.direction(i, HOMES + id));
            for (dir, step) in DIRECTIONS.into_iter().enumerate() {
                let Some(j) = grid.neighbour(i, step) else {
                    continue;
                };
                let next =
                    cost + if dir < 4 { 100 } else { 141 } + 100 * usize::from(dir != preferred);
                if next < best[j] && self.open(grid.position(i), grid.position(j)) {
                    prior[j] = i;
                    best[j] = next;
                    queue.push(Reverse((next + remaining(j), next, j)));
                }
            }
        }
        panic!(
            "island {} has no walk from household {id} to {point:?}",
            self.seed
        )
    }
}

pub(super) fn assign(access: &Access, port: &Port) -> Duty {
    if port.abandoned || port.channel == Channel::Boat {
        return Duty::default();
    }
    let seed = access.map.seed;
    let paths = access.streets;
    let farmer = husbandry::site(seed).farmer;
    let id = (0..RESIDENTS)
        .filter(|&i| i != farmer)
        .filter_map(|i| Some((i, paths.household(i)?)))
        .min_by_key(|(_, h)| {
            (
                h.work != Trade::Market,
                (h.workplace.dist(port.point) * 100.).round() as u32,
            )
        })
        .expect("a settled port requires a second working household")
        .0;
    let street = Street {
        seed,
        paths,
        table: port.counter(),
        decks: [harbor::pier(seed), town::bridge(seed)],
    };
    let walk = street.walk(port.point, id);
    Duty {
        attendant: Some(id),
        walk,
    }
}

#[test]
fn only_walks_through_the_new_table_change_when_it_arrives() {
    use wire::{commerce, worlds};
    let mut changed = 0;
    let mut spared = 0;
    for &seed in worlds::installed() {
        let Some(id) = commerce::attendant(seed) else {
            continue;
        };
        let offer = commerce::site(seed);
        let table = offer.counter().unwrap();
        let street = Street {
            seed,
            paths: lanes::streets(seed),
            table: None,
            decks: [harbor::pier(seed), town::bridge(seed)],
        };
        let before = street.walk(offer.point, id);
        let after = commerce::to_counter(seed);
        assert_eq!(before.first(), after.first());
        assert_eq!(before.last(), after.last());
        if before.windows(2).any(|e| table.blocks(e[0], e[1], RADIUS)) {
            changed += 1;
            assert_ne!(
                before.as_slice(),
                after,
                "walk still crosses the table on {seed}"
            );
        } else {
            spared += 1;
            assert_eq!(before.as_slice(), after, "unnecessary detour on {seed}");
        }
    }
    println!("tables diverted {changed} walks and spared {spared}");
    assert!(changed > 0 && spared > 0);
}

pub(super) fn encode(seed: u64, duty: &Duty, out: &mut Vec<u8>) {
    out.extend(seed.to_le_bytes());
    out.push(duty.attendant.map_or(u8::MAX, |id| id.try_into().unwrap()));
    let steps = u16::try_from(duty.walk.len().saturating_sub(1)).unwrap();
    out.extend(steps.to_le_bytes());
    // The port record already holds the exact first point of the way home.
    for pair in duty.walk.windows(2).rev() {
        let delta = pair[0] - pair[1];
        let dir = DIRECTIONS
            .iter()
            .position(|&(dx, dz)| delta == p(dx as f32, -dz as f32) * STEP)
            .expect("non-adjacent street cells");
        out.push(dir as u8);
    }
}
