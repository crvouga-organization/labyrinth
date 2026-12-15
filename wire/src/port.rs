//! The port is the last layer of the survey. Every footprint lives in
//! world metres, including buildings outside the half-metre street grid.
use crate::{
    Block, P, harbor, inlet, region,
    terrain::{self, format, town},
};

pub mod current;

pub const WELL_RADIUS: f32 = format::WELL_HALF.x;
pub const MARKET_HALF: P = format::MARKET_HALF;
pub const LIGHT_HALF: f32 = format::LIGHT_HALF.x;

pub fn wheel(seed: u64) -> Block {
    let center = inlet::site(seed).wheel;
    let surface = inlet::water(seed, center).expect("mill must stand on flowing water");
    Block {
        center,
        half: format::WHEEL_HALF,
        top: surface + 4.,
    }
}

/// The exposed transmission spans the gap between the west trunnion
/// and the mill wall. Planners reserve its footprint. The authority
/// uses the round section, leaving the stream bed underneath open.
pub fn shaft(seed: u64) -> Block {
    let wheel = wheel(seed);
    let wall = wheel.center.x + inlet::MILL_OFFSET.x + inlet::MILL_HALF.x;
    let end = wheel.center.x - wheel.half.x;
    let radius = 0.24;
    Block {
        center: crate::p((wall + end) * 0.5, wheel.center.z),
        half: crate::p((end - wall) * 0.5, radius),
        top: current::drive(seed).axle + radius,
    }
}

pub fn buildings(seed: u64) -> Vec<Block> {
    let mut sites = terrain::plots(seed).to_vec();
    let s = inlet::site(seed);
    sites.extend(town::rails(seed));
    sites.extend([
        wheel(seed),
        Block {
            center: s.beacon,
            half: format::LIGHT_HALF,
            top: harbor::light_height(seed),
        },
        Block {
            center: s.well,
            half: format::WELL_HALF,
            top: town::height(seed, s.well) + 3.17,
        },
        Block {
            center: s.market,
            half: MARKET_HALF,
            top: town::height(seed, s.market) + 2.77,
        },
        shaft(seed),
    ]);
    sites
}

/// Support for ordinary movement. Leave the bed beneath bridges intact
/// for the channel, the physical slab and the sound of the river.
pub fn floor(seed: u64, q: P) -> f32 {
    let ground = region::height(seed, q.x, q.z);
    if q.z > inlet::NORTH || q.z < inlet::SOUTH {
        return ground;
    }
    for deck in [harbor::pier(seed), town::bridge(seed)] {
        if deck.contains(q, 0.) {
            return ground.max(deck.top);
        }
    }
    ground
}
