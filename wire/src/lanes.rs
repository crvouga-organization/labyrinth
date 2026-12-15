//! District walking fields. The workshop traverses the street network once
//! per destination. At runtime each pedestrian reads the grade-aware direction
//! at their own feet and decides whether to follow it, yield or stop.
use crate::{BIRDS, P, p, worlds};

mod home;
pub use home::{Dwelling, dwelling};

pub const MARKET: usize = 0;
pub const WELL: usize = 1;
pub const MILL: usize = 2;
pub const QUAY: usize = 3;
pub const INN: usize = 4;
pub const SILL: usize = 5;
pub const SHORE: usize = 6;
pub const LIGHT: usize = 7;
pub const GARDEN: usize = 8;
pub const HOMES: usize = 9;
pub const HOUSEHOLDS: usize = 12;
pub const GOALS: usize = HOMES + HOUSEHOLDS;

// Household addresses are an optional suffix after the last direction run.
// Old pages retain their original routes and resident assignments.
pub const ROSTER: &[u8; 8] = b"HOMEv001";

pub use crate::terrain::town::Household;

pub fn households(seed: u64) -> Option<&'static [Household]> {
    crate::terrain::town::history(seed).map(|history| history.households.as_slice())
}

pub const STEP: f32 = crate::terrain::SPACING;
pub const STOP: u8 = 8;
pub const BLOCKED: u8 = 15;
pub const DIRECTIONS: [(i32, i32); 8] = [
    (1, 0),
    (0, 1),
    (-1, 0),
    (0, -1),
    (1, 1),
    (-1, 1),
    (-1, -1),
    (1, -1),
];

pub const TRAIL_LIMIT: usize = 512;
/// A byte stores up to sixteen consecutive copies of one heading. Independent
/// spans bound the work of sampling a direction in a much larger town.
pub const SPAN: usize = 128;
pub const MAGIC: &[u8; 8] = b"MILLd002";
pub(crate) static BUNDLED: &[u8] = include_bytes!("../../content/current/lanes.pack");

/// Each settlement pays for only its own footprint, including the pier.
/// Origins are signed half-metres, row zero faces uphill.
#[derive(Clone, Copy, Debug)]
pub struct Grid {
    pub west: i16,
    pub north: i16,
    pub width: usize,
    pub depth: usize,
}

impl Grid {
    pub fn cells(self) -> usize {
        self.width * self.depth
    }
    pub fn spans(self) -> usize {
        self.cells().div_ceil(SPAN)
    }
    pub fn cell(self, at: P) -> Option<usize> {
        let x = (at.x / STEP - f32::from(self.west)).round() as i32;
        let z = (f32::from(self.north) - at.z / STEP).round() as i32;
        if x >= 0 && z >= 0 && x < self.width as i32 && z < self.depth as i32 {
            Some(z as usize * self.width + x as usize)
        } else {
            None
        }
    }
    pub fn position(self, i: usize) -> P {
        p(
            (f32::from(self.west) + (i % self.width) as f32) * STEP,
            (f32::from(self.north) - (i / self.width) as f32) * STEP,
        )
    }
    pub fn neighbour(self, i: usize, (dx, dz): (i32, i32)) -> Option<usize> {
        let x = (i % self.width).checked_add_signed(dx as isize)?;
        let z = (i / self.width).checked_add_signed(dz as isize)?;
        (x < self.width && z < self.depth).then_some(z * self.width + x)
    }
}

#[derive(Clone, Copy)]
pub struct Streets<'a> {
    pub grid: Grid,
    trail: &'a [u8],
    goals: &'a [u8],
    perches: &'a [u8],
    trees: &'a [u8],
    offsets: &'a [u8],
    runs: &'a [u8],
    roster: Option<(&'a [u8], &'a [Household])>,
}

fn address(bytes: &[u8], i: usize) -> usize {
    u32::from_le_bytes(bytes[i * 4..i * 4 + 4].try_into().unwrap()) as usize
}

pub fn streets(seed: u64) -> Streets<'static> {
    use std::sync::OnceLock;
    struct Page {
        bytes: &'static [u8],
        streets: OnceLock<Streets<'static>>,
    }
    static SITES: OnceLock<Box<[Page]>> = OnceLock::new();
    let index = worlds::slot(seed);
    let pages = SITES.get_or_init(|| {
        let mut rest = crate::content::resident("lanes", BUNDLED, MAGIC, 6_500_000)
            .expect("Load pedestrian survey. Run python3 tools/content.py bake lanes");
        let pages = worlds::installed()
            .iter()
            .map(|_| {
                let (bytes, tail) = rest[4..].split_at(address(rest, 0));
                rest = tail;
                Page {
                    bytes,
                    streets: OnceLock::new(),
                }
            })
            .collect();
        assert!(rest.is_empty());
        pages
    });
    // Opening one room should load only that town's household ledger.
    *pages[index]
        .streets
        .get_or_init(|| Streets::read(seed, pages[index].bytes))
}

impl<'a> Streets<'a> {
    pub fn read(seed: u64, data: &'a [u8]) -> Self {
        let grid = Grid {
            west: i16::from_le_bytes([data[0], data[1]]),
            north: i16::from_le_bytes([data[2], data[3]]),
            width: u16::from_le_bytes([data[4], data[5]]) as usize,
            depth: u16::from_le_bytes([data[6], data[7]]) as usize,
        };
        let count = u16::from_le_bytes([data[8], data[9]]) as usize;
        assert!((2..=TRAIL_LIMIT).contains(&count));
        let (trail, fields) = data[8..].split_at(4 + count * 4);
        let (goals, fields) = fields.split_at(4 * GOALS);
        let (perches, fields) = fields.split_at(4 * BIRDS);
        let (trees, fields) = fields.split_at(grid.cells().div_ceil(8));
        let (offsets, runs) = fields.split_at(4 * grid.spans() * GOALS);
        let (runs, roster) = if let Some(homes) = households(seed) {
            let bytes = runs
                .strip_suffix(ROSTER)
                .expect("town ledger requires new lanes");
            let (runs, ids) = bytes.split_at(bytes.len() - HOUSEHOLDS);
            assert!(ids.iter().all(|&i| homes[i as usize].adults() > 0));
            (runs, Some((ids, homes)))
        } else {
            (runs, None)
        };
        Self {
            grid,
            trail,
            goals,
            perches,
            trees,
            offsets,
            runs,
            roster,
        }
    }
    pub fn household(&self, id: usize) -> Option<&'a Household> {
        let (addresses, homes) = self.roster?;
        Some(&homes[addresses[id] as usize])
    }
    /// The cart track into the fields is used in both directions. It is
    /// surveyed with the gate open. The door can still be shut right now.
    pub fn trail_len(&self) -> usize {
        u16::from_le_bytes([self.trail[0], self.trail[1]]) as usize
    }
    pub fn trail_metres(&self) -> f32 {
        f32::from(u16::from_le_bytes([self.trail[2], self.trail[3]])) * 0.1
    }
    pub fn trail(&self, index: usize) -> P {
        assert!(index < self.trail_len());
        let k = 4 + index * 4;
        let read = |n| f32::from(i16::from_le_bytes([self.trail[n], self.trail[n + 1]])) * 0.1;
        p(read(k), read(k + 2))
    }
    pub fn destination(&self, goal: usize) -> P {
        self.grid.position(address(self.goals, goal))
    }
    /// Dry, distinct spots on the market apron at creation. Once disturbed
    /// birds find their own landing sites.
    pub fn perch(&self, index: usize) -> P {
        self.grid.position(address(self.perches, index))
    }
    /// The same conservative trunk clearance used to plan foot travel,
    /// also applicable to short flights above otherwise impassable ground.
    pub fn wooded(&self, at: P) -> bool {
        self.grid
            .cell(at)
            .is_some_and(|i| self.trees[i / 8] & (1 << (i % 8)) != 0)
    }
    pub fn direction(&self, cell: usize, goal: usize) -> u8 {
        let span = goal * self.grid.spans() + cell / SPAN;
        let mut left = cell % SPAN;
        for &run in &self.runs[address(self.offsets, span)..] {
            let n = (run >> 4) as usize + 1;
            if left < n {
                return run & 15;
            }
            left -= n;
        }
        unreachable!("truncated pedestrian directions")
    }
    pub fn clear(&self, at: P) -> bool {
        self.grid
            .cell(at)
            .is_some_and(|i| self.direction(i, MARKET) != BLOCKED)
    }
    pub fn next(&self, mut i: usize, goal: usize, steps: usize) -> usize {
        for _ in 0..steps {
            let d = self.direction(i, goal) as usize;
            let Some(&delta) = DIRECTIONS.get(d) else {
                break;
            };
            let Some(j) = self.grid.neighbour(i, delta) else {
                break;
            };
            i = j;
        }
        i
    }

    /// Interpolate a short look-ahead inside the same free corridor. The
    /// directions encode static costs. A moving obstruction still matters.
    pub fn lead(&self, at: P, goal: usize) -> Option<P> {
        let i = self.grid.cell(at)?;
        if self.direction(i, goal) == BLOCKED {
            return None;
        }
        let near = self.next(i, goal, 1);
        let far = self.grid.position(self.next(near, goal, 2));
        let delta = far - at;
        if (1..=5).all(|k| self.clear(at + delta * (k as f32 / 6.))) {
            Some(far)
        } else {
            Some(self.grid.position(near))
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::{inlet, terrain::town};

    #[test]
    fn every_household_can_reach_the_stall_and_return() {
        for &seed in worlds::installed() {
            let bank = streets(seed);
            let site = inlet::site(seed);
            let stall = bank.destination(MARKET);
            assert!(stall.dist(town::stall(seed)) < 0.45);
            assert!(bank.destination(WELL).dist(town::well_side(seed)) < 0.61);
            assert!(bank.destination(SILL).dist(site.exit) < 0.61);
            assert!(bank.trail(0).dist(bank.destination(SILL)) < 0.01);
            if let Some((owners, homes)) = bank.roster {
                for (plot, home) in homes.iter().enumerate() {
                    let assigned = owners.iter().filter(|&&i| usize::from(i) == plot).count();
                    assert!(
                        assigned <= usize::from(home.adults()),
                        "too many workers at {plot} on {seed}"
                    );
                }
                for (i, &plot) in owners.iter().enumerate() {
                    let door = town::door(seed, usize::from(plot));
                    assert!(bank.destination(HOMES + i).dist(door) <= 1.5);
                    assert!(bank.household(i).unwrap().residents > 0);
                }
            }
            for id in HOMES..GOALS {
                let home = bank.destination(id);
                assert!((HOMES..id).all(|j| bank.destination(j).dist(home) > 0.59));
                assert!(
                    (0..town::plots(seed).len()).any(|j| town::door(seed, j).dist(home) <= 1.5)
                );
                for (from, goal) in [(home, MARKET), (stall, id)] {
                    let i = bank.grid.cell(from).unwrap();
                    let j = bank.next(i, goal, bank.grid.cells());
                    assert_eq!(
                        bank.grid.position(j),
                        bank.destination(goal),
                        "page {seed}, home {id}"
                    );
                }
            }
        }
    }
}
