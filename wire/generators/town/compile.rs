//! Offline, downstream of the complete natural survey. No existing town,
//! gameplay route, fixture camera or player state is an input.
mod land;
mod paths;
mod settle;
#[cfg(test)]
mod tests;
mod verify;

use land::Land;
use paths::Streets;
use std::{env, fs};
use wire::{
    Block, P, harbor,
    inlet::{self, Site},
    p, stream,
    terrain::{self, SPACING, format::*},
    valley,
};

const PAD: f32 = 0.60;
// The carried centre is 0.89 m forward and 0.19 m to the side. Include
// its radius and some tracking error, with room to turn between the rails.
const CARRY: f32 = 1.34;
const DRY: f32 = harbor::SEA + 0.30;
const GRADE: f32 = 0.48;
const ROAD_GRADE: f32 = 0.38;
const DIRECTIONS: [P; 4] = [p(1., 0.), p(-1., 0.), p(0., 1.), p(0., -1.)];

fn rect(center: P, half: P) -> Block {
    Block {
        center,
        half,
        top: 0.,
    }
}

fn square(r: f32) -> P {
    p(r, r)
}

fn overlaps(a: Block, b: Block, gap: f32) -> bool {
    rect(a.center, a.half + b.half).contains(b.center, gap)
}

fn civic(site: Site, deck: Block) -> [Block; 6] {
    let [a, b] = rail_blocks(deck);
    [
        rect(site.well, WELL_HALF),
        rect(site.market, MARKET_HALF),
        rect(site.beacon, LIGHT_HALF),
        rect(site.wheel, WHEEL_HALF),
        a,
        b,
    ]
}

fn mill(site: Site) -> Lot {
    let block = rect(site.wheel + inlet::MILL_OFFSET, inlet::MILL_HALF);
    Lot {
        block: Block { top: 5.2, ..block },
        door: block.center - p(block.half.x + 1., 0.),
        trade: Trade::Mill,
    }
}

/// Wall heights stay relative until the last earthworks are complete.
#[derive(Clone, Copy, Debug)]
struct Lot {
    block: Block,
    door: P,
    trade: Trade,
}

impl Lot {
    fn yard(self) -> Block {
        rect(self.door, square(0.80))
    }
}

struct Plan {
    land: Land,
    lots: Vec<Lot>,
    wear: Vec<u8>,
    stall: P,
    well: P,
    route: Vec<P>,
    crossings: u32,
    fleet: u16,
}

impl Plan {
    fn write(&self, seed: u64, out: &mut Vec<u8>) {
        let start = out.len();
        let deck = self.land.deck;
        out.extend(seed.to_le_bytes());
        for f in [
            self.stall.x,
            self.stall.z,
            self.well.x,
            self.well.z,
            deck.half.x.max(deck.half.z),
            deck.top,
        ] {
            out.extend(f.to_le_bytes());
        }
        out.push(self.lots.len() as u8);
        out.extend((self.route.len() as u16).to_le_bytes());
        assert_eq!(out.len(), start + HEADER);
        for &Lot {
            block: b,
            door,
            trade,
        } in &self.lots
        {
            for f in [
                b.center.x, b.center.z, b.half.x, b.half.z, b.top, door.x, door.z,
            ] {
                out.extend(f.to_le_bytes());
            }
            out.push(trade as u8);
        }
        out.resize(start + HEADER + MAX * RECORD, 0);
        for q in &self.route {
            out.extend(q.x.to_le_bytes());
            out.extend(q.z.to_le_bytes());
        }
        out.resize(start + HEADER + MAX * RECORD + WAYPOINTS * 8, 0);
        for h in &self.land.height {
            out.extend(h.to_le_bytes());
        }
        out.extend_from_slice(&self.wear);
        assert_eq!(out.len(), start + PAGE);
    }
}

fn bake() -> Vec<u8> {
    let mut out = Vec::with_capacity(BYTES);
    out.extend(MAGIC);
    let mut batch = verify::Batch::default();
    for seed in 0..valley::PAGES as u64 {
        let plan = settle::grow(seed, inlet::site(seed), settle::boats(seed));
        batch.check(seed, &plan);
        plan.write(seed, &mut out);
    }
    batch.finish();
    out.extend(blake3::hash(&out).as_bytes());
    assert_eq!(out.len(), BYTES);
    out
}

pub fn build() {
    let path = env::args_os().nth(1).expect("town OUTFILE");
    fs::write(path, bake()).unwrap();
}
