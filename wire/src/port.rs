//! Shared ground and solid survey of the working port, in world metres.
//! Use the same footprints for construction, local routes, sight and Rapier.
use crate::{Block, COUNTRY, MILL_RACE, P, harbor, p, region, terrain};

pub const WELL_RADIUS: f32 = 0.94;
pub const MARKET_HALF: P = p(1.2, 1.5);
pub const LIGHT_HALF: f32 = 1.85;

pub fn buildings(seed: u64) -> Vec<Block> {
    let mut sites = terrain::plots(seed).to_vec();
    for side in [-1., 1.] {
        sites.push(Block {
            center: p(side * 1.365, -39.58 - COUNTRY),
            half: p(0.075, 1.24),
            top: 1.,
        });
    }
    sites.extend([
        MILL_RACE,
        Block {
            center: harbor::BEACON,
            half: p(LIGHT_HALF, LIGHT_HALF),
            top: harbor::LIGHT,
        },
        Block {
            center: terrain::WELL,
            half: p(WELL_RADIUS, WELL_RADIUS),
            top: terrain::town_height(terrain::WELL.x, -54.) + 3.17,
        },
        Block {
            center: terrain::MARKET,
            half: MARKET_HALF,
            top: terrain::town_height(terrain::MARKET.x, -54.) + 2.77,
        },
    ]);
    sites
}

pub fn floor(seed: u64, q: P) -> f32 {
    let ground = region::height(seed, q.x, q.z);
    if harbor::PIER.contains(q, 0.) {
        ground.max(harbor::DECK)
    } else {
        ground
    }
}
