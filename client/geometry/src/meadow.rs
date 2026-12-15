//! Shared format of meadow.pack. Survey positions are metres, +Z inland.
//! Each 2 m square references a stamp and a nine-bit mask of living tufts.
use serde::{Deserialize, Serialize};
use wire::{
    P,
    region::{CELLS, Tile},
    valley::PAGES,
};

pub const MAGIC: &[u8; 8] = b"MILLm001";
pub const LIMIT: usize = 30_000_000;
pub const FORMS: usize = 128;
pub const TUFTS: usize = 9;
pub const ROOTS: u16 = (1 << TUFTS) - 1;
/// Empty mask and reserved code. A fitted cell with zero roots uses code zero.
pub const PAVING: u16 = !ROOTS;
pub const BEDROCK: u16 = 1 << TUFTS;
pub const OMIT: u16 = 2 << TUFTS;
// Below the lowest possible trough in wind.wgsl (0.116 + 0.061 m).
pub const TIDE: f32 = wire::harbor::SEA - 0.30;
pub const EXPOSED: usize = 2; // preserve the first pair at middle distance
pub const EASTING: std::ops::Range<i32> = (wire::basin::WEST / wire::region::SIZE) as i32
    ..(wire::basin::EAST / wire::region::SIZE) as i32;
pub const NORTHING: std::ops::Range<i32> = (wire::basin::SOUTH / wire::region::SIZE) as i32
    ..(wire::basin::NORTH / wire::region::SIZE) as i32;
pub const WIDTH: usize = (EASTING.end - EASTING.start) as usize;
pub const ROWS: usize = (NORTHING.end - NORTHING.start) as usize;
pub const DIRECTORY: usize = 2 * WIDTH * ROWS * PAGES;
pub const GRID: [u8; 4] = [WIDTH as u8, ROWS as u8, PAGES as u8, CELLS as u8];
pub const VERTICES: usize = (CELLS + 1) * (CELLS + 1) * 4;
pub const BLOCK: usize = VERTICES + CELLS * CELLS * 2;

/// The catchment feeds a green shoulder first. Only the strongest channels
/// scour the soil bare. Detailed and coarse ground share these two weights.
pub fn growth(seed: u64, x: f32, z: f32) -> (f32, f32) {
    let q = wire::p(x, z);
    if wire::inlet::inside(q) {
        let soil = wire::inlet::soil(seed, q);
        (soil.moisture, soil.flood)
    } else if let Some(soil) = wire::basin::island_soil(seed, x, z) {
        (
            (soil.damp + soil.runoff * 0.43).min(1.),
            ((soil.runoff - 0.43) * 2.3).clamp(0., 1.),
        )
    } else {
        (wire::country::moisture(seed % PAGES as u64, x, z), 0.)
    }
}

pub fn index(seed: u64, (x, z): Tile) -> Option<usize> {
    let column = (x - EASTING.start) as usize;
    let row = (z - NORTHING.start) as usize;
    if column >= WIDTH || row >= ROWS {
        return None;
    }
    Some(2 * (((seed % PAGES as u64) as usize * ROWS + row) * WIDTH + column))
}

#[derive(Serialize, Deserialize, Clone, Copy)]
pub struct Blade {
    pub radial: P,
    pub distance: f32,
    pub width: f32,
    pub scale: f32,
}

impl Blade {
    pub fn feet(&self, stem: P) -> [P; 2] {
        let foot = stem + self.radial * self.distance;
        let w = wire::p(-self.radial.z, self.radial.x) * self.width;
        [foot - w, foot + w]
    }
}

#[derive(Serialize, Deserialize, Clone, Copy)]
pub enum Detail {
    Plain,
    Blossom(u32),
    Gravel,
}

#[derive(Serialize, Deserialize, Clone, Copy)]
pub struct Tuft {
    pub origin: P,
    pub lean: P,
    pub length: f32,
    pub green: u32,
    pub tip: u32,
    pub detail: Detail,
    pub blades: [Blade; 4],
}

pub type Stamp = [Tuft; TUFTS];

pub fn valid(form: &Stamp) -> bool {
    form.iter().all(|tuft| {
        [tuft.origin.x, tuft.origin.z]
            .into_iter()
            .all(|x| (0. ..wire::region::STEP).contains(&x))
            && tuft.lean.dot(tuft.lean) <= 2.
            && (0.01..=0.78).contains(&tuft.length)
            && tuft.green <= 0xffffff
            && tuft.tip <= 0xffffff
            && !matches!(tuft.detail,Detail::Blossom(color) if color>0xffffff)
            && tuft.blades.iter().all(|b| {
                (b.radial.dot(b.radial) - 1.).abs() < 0.0001
                    && (0.01..=0.18).contains(&b.distance)
                    && (0.02..=0.075).contains(&b.width)
                    && (0.25..=1.45).contains(&b.scale)
            })
    })
}
