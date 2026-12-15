//! Offline, downstream of the complete natural survey. No existing town,
//! gameplay route, fixture camera or player state is an input.
mod economy;
mod land;
mod paths;
mod settle;
mod study;
#[cfg(test)]
mod tests;
mod verify;

use land::Land;
use paths::Streets;
use std::{env, fs, path::Path};
use wire::{
    Block, P, harbor,
    inlet::{self, Site},
    p, stream,
    terrain::{self, SPACING, format::*},
};

const PAD: f32 = 0.60;
// The carried centre is 0.89 m forward and 0.19 m to the side. Include
// its radius and some tracking error, with room to turn between the rails.
const CARRY: f32 = 1.34;
const DRY: f32 = harbor::SEA + 0.30;
const GRADE: f32 = 0.48;
const ROAD_GRADE: f32 = 0.38;
const DIRECTIONS: [P; 4] = [p(1., 0.), p(-1., 0.), p(0., 1.), p(0., -1.)];

fn draw(seed: u64, tag: u64) -> f32 {
    (stream(seed, tag) >> 40) as f32 / 16_777_216.
}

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

fn civic(site: Site, deck: Block) -> [Block; 7] {
    let [a, b] = rail_blocks(deck);
    [
        rect(site.well, WELL_HALF),
        rect(site.market, MARKET_HALF),
        rect(site.beacon, LIGHT_HALF),
        rect(site.wheel, WHEEL_HALF),
        a,
        b,
        shaft_block(site, 0.),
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
    fn capacity(self) -> u8 {
        let rooms = if self.block.top > 4. { 1.55 } else { 1. };
        let area = 4. * self.block.half.x * self.block.half.z;
        (area * rooms / 4.).round().clamp(3., 8.) as u8
    }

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
    history: History,
    early: study::Snapshot,
}

impl Plan {
    fn write(&self, seed: u64, out: &mut Vec<u8>) {
        assert!(self.lots.len() <= MAX, "town {seed} lot directory overflow");
        assert!(
            self.route.len() <= WAYPOINTS,
            "town {seed} waypoint directory overflow"
        );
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
        let end = start + HEADER + MAX * RECORD + WAYPOINTS * 8;
        let ledger = out.len();
        write_history(&self.history, out);
        assert!(
            out.len() <= end,
            "town {seed} route and history overflow by {} bytes",
            out.len().saturating_sub(end)
        );
        out.resize(end, 0);
        assert_eq!(
            History::read(&out[ledger..end], self.lots.len(), self.land.grid).as_ref(),
            Some(&self.history),
            "town {seed} changed on history roundtrip"
        );
        for h in &self.land.height {
            out.extend(h.to_le_bytes());
        }
        out.extend_from_slice(&self.wear);
        assert_eq!(out.len(), start + PAGE);
    }
}

fn write_history(history: &History, out: &mut Vec<u8>) {
    out.extend(LEDGER);
    out.push(history.generations.len().try_into().unwrap());
    out.push(history.holdings.len().try_into().unwrap());
    for g in &history.generations {
        for n in [
            g.population,
            g.arrivals,
            g.births,
            g.deaths,
            g.departures,
            g.catch,
            g.harvest,
            g.grain,
            g.flour,
            g.imports,
            g.exports,
            g.carryover,
            g.stores,
            g.shortfall,
        ] {
            out.extend(n.to_le_bytes());
        }
        out.extend(g.crossings.to_le_bytes());
        out.extend([g.built, g.abandoned, g.reused, g.vacant]);
    }
    for h in &history.households {
        out.extend([h.founded, h.residents, h.vacant_for, h.work as u8]);
        out.extend(h.workplace.x.to_le_bytes());
        out.extend(h.workplace.z.to_le_bytes());
        out.extend(h.work_m.to_le_bytes());
        out.extend(h.income.to_le_bytes());
        out.push(h.shortfall);
        out.extend(h.stores.to_le_bytes());
        out.extend(h.trips.to_le_bytes());
    }
    for f in &history.holdings {
        out.push(f.tenant.try_into().unwrap());
        for n in [
            f.center.x, f.center.z, f.half.x, f.half.z, f.gate.x, f.gate.z,
        ] {
            out.extend(n.to_le_bytes());
        }
        out.extend(f.harvest.to_le_bytes());
    }
}

fn installed() -> impl Iterator<Item = u64> {
    wire::worlds::installed().iter().copied()
}

#[cfg(test)]
fn build_page(seed: u64) -> Plan {
    settle::grow(seed, seed, 100)
}

pub fn bake() -> Vec<u8> {
    try_bake().expect("no viable settlement on island")
}

/// Reject only the site whose physical survey failed. A catalogue is
/// returned only after every occupied page passes independent validation.
pub fn try_bake() -> Result<Vec<u8>, u64> {
    let bytes = 40 + wire::worlds::installed().len() * PAGE;
    let mut out = Vec::with_capacity(bytes);
    out.extend(MAGIC);
    let mut batch = verify::Batch::default();
    for seed in installed() {
        let plan = settle::try_grow(seed, seed, 100).map_err(|reason| {
            eprintln!("island {seed} rejected settlement site, {reason}");
            seed
        })?;
        batch.check(seed, &plan);
        plan.write(seed, &mut out);
    }
    batch.finish();
    out.extend(blake3::hash(&out).as_bytes());
    assert_eq!(out.len(), bytes);
    Ok(out)
}

pub fn build() {
    let mut args = env::args_os().skip(1);
    let path = args
        .next()
        .expect("town OUTFILE or town --study DIR [SEED...]");
    if path == "--study" || path == "--histories" {
        let dir = args.next().expect("gallery output directory");
        let ids = args
            .map(|s| s.to_str().unwrap().parse::<u64>().expect("u64 seed"))
            .collect();
        study::run(Path::new(&dir), ids, path == "--histories");
    } else {
        fs::write(path, bake()).unwrap();
    }
}
