//! The last metres of the walk home. The lane roster selects a real plot
//! and the house survey sets its threshold. No address lives in a save.
use super::{HOMES, HOUSEHOLDS, streets};
use crate::{Block, P, p, port, region, terrain, worlds};
use std::sync::OnceLock;

#[derive(Clone, Copy, Debug)]
pub struct Dwelling {
    pub plot: usize,
    pub approach: P,
    pub door: P,
    pub outward: P,
    pub bed: P,
    pub sill: f32,
    pub floor: f32,
    shell: Block,
}

/// Metres in the island frame. Only the assigned resident uses this private
/// passage. The solid plot still bounds the street for everyone else.
impl Dwelling {
    pub const HALF_OPENING: f32 = 0.566;
    pub const LEAF_INSET: f32 = 0.13;
    pub const INNER_EDGE: f32 = 0.20;
    pub const TREAD: f32 = 0.234;
    pub const BED_LENGTH: f32 = 1.90;
    pub const BED_WIDTH: f32 = 0.84;
    pub const BED_MAT: f32 = 0.028;
    pub const BED_TOP: f32 = 0.059;
    pub const PILLOW_TOP: f32 = 0.140;
    pub const PILLOW_INSET: f32 = 0.20;

    fn fit(seed: u64, plot: usize, approach: P) -> Self {
        let shell = terrain::plots(seed)[plot];
        let access = terrain::door(seed, plot) - shell.center;
        // The same bearing and three grade samples fit the archived façade.
        // Use the original opening even if the approach snapped to a grid cell.
        let (outward, depth) = if access.x.abs() - shell.half.x > access.z.abs() - shell.half.z {
            (p(access.x.signum(), 0.), shell.half.x)
        } else {
            (p(0., access.z.signum()), shell.half.z)
        };
        let right = p(outward.z, -outward.x);
        let door = shell.center + outward * depth + right * access.dot(right);
        let sill = [-0.5, 0., 0.5]
            .map(|offset| {
                let q = door + right * offset;
                region::height(seed, q.x, q.z)
            })
            .into_iter()
            .fold(f32::NEG_INFINITY, f32::max)
            + 0.065;
        // Leave room to swing the full leaf inward before the sleeping place.
        // One oak board lifts the private floor above the stone threshold.
        let bed = door - outward * (2. * depth - 0.95).min(2.);
        Self {
            plot,
            approach,
            door,
            outward,
            bed,
            sill,
            floor: sill + 0.028,
            shell,
        }
    }

    /// Positive inside, zero on the face of the wall.
    pub fn depth(self, q: P) -> f32 {
        (self.door - q).dot(self.outward)
    }

    pub fn across(self, q: P) -> f32 {
        (q - self.door).dot(p(self.outward.z, -self.outward.x))
    }

    pub fn at_home(self, q: P) -> bool {
        self.depth(q) >= Self::LEAF_INSET && self.shell.contains(q, 0.)
    }

    /// Support along the private crossing, from street to stone to wood.
    pub fn height(self, seed: u64, q: P) -> f32 {
        let d = self.depth(q);
        if d >= Self::INNER_EDGE {
            self.floor
        } else if d >= -Self::TREAD {
            self.sill
        } else {
            port::floor(seed, q)
        }
    }
}

pub fn dwelling(seed: u64, id: usize) -> Dwelling {
    static HOMES_BY_WORLD: OnceLock<Box<[OnceLock<[Dwelling; HOUSEHOLDS]>]>> = OnceLock::new();
    let homes = HOMES_BY_WORLD.get_or_init(|| {
        worlds::installed()
            .iter()
            .map(|_| OnceLock::new())
            .collect()
    });
    homes[worlds::slot(seed)].get_or_init(|| {
        let paths = streets(seed);
        let (addresses, _) = paths.roster.expect("missing household addresses");
        std::array::from_fn(|i| {
            Dwelling::fit(
                seed,
                usize::from(addresses[i]),
                paths.destination(HOMES + i),
            )
        })
    })[id]
}

#[test]
fn every_key_reaches_a_distinct_occupied_door_and_a_sheltered_bed() {
    use crate::{RESIDENTS, terrain::town};
    let mut count = 0;
    let mut shortest = f32::INFINITY;
    let mut longest = 0_f32;
    let mut step = 0_f32;
    for &seed in worlds::installed() {
        let paths = streets(seed);
        let solids = port::buildings(seed);
        let mut plots = std::collections::BTreeSet::new();
        for id in 0..RESIDENTS {
            let h = dwelling(seed, id);
            let tenant = town::household(seed, h.plot).unwrap();
            assert!(tenant.adults() > 0 && plots.insert(h.plot), "{seed} {id}");
            assert_eq!(Some(tenant), paths.household(id));
            assert_eq!(h.approach, paths.destination(HOMES + id));
            assert!(paths.clear(h.approach));
            assert!(h.across(h.approach).abs() + 0.265 < Dwelling::HALF_OPENING);
            assert!(h.depth(h.approach) < -Dwelling::TREAD);
            assert!(!h.at_home(h.approach) && h.at_home(h.bed));
            let right = p(h.outward.z, -h.outward.x);
            for x in [-0.5, 0.5] {
                for z in [-0.5, 0.5] {
                    let corner = h.bed
                        + right * (x * Dwelling::BED_LENGTH)
                        + h.outward * (z * Dwelling::BED_WIDTH);
                    assert!(h.shell.contains(corner, -0.12), "bed outside {seed} {id}");
                }
            }
            assert!(h.depth(h.bed) > 2. * Dwelling::HALF_OPENING + Dwelling::LEAF_INSET + 0.265);
            assert!(h.shell.top > h.floor + 2.);
            shortest = shortest.min(h.door.dist(h.approach));
            longest = longest.max(h.door.dist(h.approach));
            let mut previous = h.height(seed, h.approach);
            for i in 0..=96 {
                let q = h.approach + (h.bed - h.approach) * (i as f32 / 96.);
                let y = h.height(seed, q);
                step = step.max((previous - y).abs());
                assert!((previous - y).abs() <= 0.28, "step at {seed} {id} {q:?}");
                assert!(
                    y + 0.001 >= port::floor(seed, q),
                    "buried {seed} {id} {q:?}"
                );
                assert!(
                    solids
                        .iter()
                        .enumerate()
                        .all(|(lot, b)| lot == h.plot || !b.contains(q, 0.265)),
                    "obstructed entrance {seed} {id} {q:?}"
                );
                previous = y;
            }
            count += 1;
        }
    }
    eprintln!(
        "{count} separate homes, front walks {shortest:.3}–{longest:.3} m, largest step {step:.3} m"
    );
}
