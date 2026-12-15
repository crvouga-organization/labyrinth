//! Offline settlement compiler. The source survey must not depend on a prior town pack.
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
    Block, COUNTRY, MILL_RACE, P, START, WHEEL, country, harbor, lane, p, region, stream,
    terrain::{self, BANK, MARKET, SPACING, WELL, format::*},
    valley,
};

const LANDING: P = p(
    harbor::PIER.center.x,
    harbor::PIER.center.z + harbor::PIER.half.z,
);
const LIGHT_DOOR: P = p(harbor::BEACON.x - 2.9, harbor::BEACON.z);
const WELL_SIDE: P = p(WELL.x - 2., WELL.z);
const STALL: P = p(MARKET.x + 2.3, MARKET.z);
const BRIDGE: P = p(0., -39.5 - COUNTRY);
const INTAKE: P = p(-3., MILL_RACE.center.z);
const PAD: f32 = 0.60;
const DRY: f32 = harbor::SEA + 0.30;
const GRADE: f32 = 0.49;
const DIRECTIONS: [P; 4] = [p(1., 0.), p(-1., 0.), p(0., 1.), p(0., -1.)];

fn exit() -> P {
    p(country::trail(region::MILL_END), region::MILL_END)
}

fn rect(center: P, half: P) -> Block {
    Block {
        center,
        half,
        top: 0.,
    }
}

// Surveyed solids also used by the existing layout. Include the tower's
// projecting stone footing and leave the clear span between the handrails.
fn civic() -> [Block; 6] {
    [
        rect(WELL, p(0.94, 0.94)),
        rect(MARKET, p(1.2, 1.5)),
        rect(harbor::BEACON, p(2.25, 2.25)),
        MILL_RACE,
        rect(p(-1.365, -39.58 - COUNTRY), p(0.075, 1.24)),
        rect(p(1.365, -39.58 - COUNTRY), p(0.075, 1.24)),
    ]
}

fn point(i: usize) -> P {
    p(
        (i % WIDTH) as f32 * SPACING - BANK,
        (i / WIDTH) as f32 * SPACING + region::MILL_START,
    )
}

fn node(at: P) -> usize {
    let i = ((at.x + BANK) / SPACING).round() as usize;
    let j = ((at.z - region::MILL_START) / SPACING).round() as usize;
    assert!(i < WIDTH && j < ROWS, "outside town {at:?}");
    j * WIDTH + i
}

fn patch(center: P, half: P) -> impl Iterator<Item = usize> {
    let corner = center - p(-BANK, region::MILL_START);
    let lo = (corner - half) * (1. / SPACING);
    let hi = (corner + half) * (1. / SPACING);
    let xs = lo.x.ceil() as usize..=(hi.x as usize).min(WIDTH - 1);
    (lo.z.ceil() as usize..=(hi.z as usize).min(ROWS - 1))
        .flat_map(move |row| xs.clone().map(move |x| row * WIDTH + x))
}

fn overlaps(a: Block, b: Block, gap: f32) -> bool {
    rect(a.center, a.half + b.half).contains(b.center, gap)
}

#[derive(Clone, Copy, Debug)]
struct Lot {
    block: Block,
    door: P,
}

impl Lot {
    fn yard(self) -> Block {
        rect(self.door, p(0.84, 0.84))
    }
}

struct Plan {
    lots: Vec<Lot>,
    wear: Vec<u8>,
}

impl Plan {
    fn write(&self, seed: u64, out: &mut Vec<u8>) {
        let start = out.len();
        out.extend(seed.to_le_bytes());
        out.push(self.lots.len() as u8);
        for &Lot { block: b, door } in &self.lots {
            for value in [
                b.center.x, b.center.z, b.half.x, b.half.z, b.top, door.x, door.z,
            ] {
                out.extend(value.to_le_bytes());
            }
        }
        out.resize(start + 9 + MAX * RECORD, 0);
        out.extend_from_slice(&self.wear);
        assert_eq!(out.len(), start + PAGE);
    }
}

fn bake() -> Vec<u8> {
    let land = Land::survey();
    verify::trunk(&land);
    let mut out = Vec::with_capacity(BYTES);
    out.extend(MAGIC);
    for h in &land.height {
        out.extend(h.to_le_bytes());
    }
    let mut batch = verify::Batch::default();
    for seed in 0..valley::PAGES as u64 {
        let plan = settle::grow(&land, seed);
        batch.check(&land, seed, &plan);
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
