//! Shared format of meadow.pack. Survey positions are metres, +Z inland.
//! Each 2 m square references a stamp and a nine-bit mask of living tufts.
use serde::{Deserialize, Serialize};
use wire::{
    P,
    region::{CELLS, Tile},
    worlds,
};

pub const MAGIC: &[u8; 8] = b"MILLm002";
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
pub const DIRECTORY_PAGE: usize = 2 * WIDTH * ROWS;
/// Directory entries identify the compact tile. Each palette header
/// stores an exact world identity followed by the number of RGBA values.
pub const WORLD_RECORD: usize = 12;
pub fn grid() -> [u8; 4] {
    [
        WIDTH as u8,
        ROWS as u8,
        worlds::installed().len() as u8,
        CELLS as u8,
    ]
}
pub const VERTICES: usize = (CELLS + 1) * (CELLS + 1) * 2;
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
        (wire::country::moisture(seed, x, z), 0.)
    }
}

pub fn index(seed: u64, (x, z): Tile) -> Option<usize> {
    let column = (x - EASTING.start) as usize;
    let row = (z - NORTHING.start) as usize;
    if column >= WIDTH || row >= ROWS {
        return None;
    }
    Some(DIRECTORY_PAGE * worlds::slot(seed) + 2 * (row * WIDTH + column))
}

/// Directory, ordered palette headers, raw palette bytes and fixed-size
/// tile records. Keep a slice per world and read two bytes per point. No
/// texture quantisation, dictionary expansion or per-tile allocation.
pub struct Tiles {
    palettes: Vec<std::ops::Range<usize>>,
    blocks: usize,
}

impl Tiles {
    pub fn read(bytes: &[u8]) -> Result<Self, &'static str> {
        Self::read_for(bytes, worlds::installed())
    }

    fn read_for(bytes: &[u8], ids: &[u64]) -> Result<Self, &'static str> {
        let (index, tail) = bytes
            .split_at_checked(DIRECTORY_PAGE * ids.len())
            .ok_or("truncated meadow directory")?;
        let (headers, _) = tail
            .split_at_checked(WORLD_RECORD * ids.len())
            .ok_or("truncated palette catalog")?;
        let mut blocks = index.len() + headers.len();
        let mut palettes = Vec::with_capacity(ids.len());
        for (record, &seed) in headers.chunks_exact(WORLD_RECORD).zip(ids) {
            let id = u64::from_le_bytes(record[..8].try_into().unwrap());
            let count = u32::from_le_bytes(record[8..].try_into().unwrap()) as usize;
            if id != seed {
                return Err("incompatible meadow world identity");
            }
            if !(1..=65536).contains(&count) {
                return Err("invalid meadow palette size");
            }
            let end = blocks + count * 4;
            palettes.push(blocks..end);
            blocks = end;
        }
        let mut n = 0_usize;
        for pair in index.chunks_exact(2) {
            let code = u16::from_le_bytes([pair[0], pair[1]]) as usize;
            if code != 0 {
                n += 1;
                if n != code {
                    return Err("invalid meadow block order");
                }
            }
        }
        if n == 0 || blocks + n * BLOCK != bytes.len() {
            return Err("wrong meadow extent");
        }
        Ok(Self { palettes, blocks })
    }

    pub fn block<'a>(&self, bytes: &'a [u8], seed: u64, key: Tile) -> Option<(&'a [u8], &'a [u8])> {
        let i = index(seed, key)?;
        let number = u16::from_le_bytes([bytes[i], bytes[i + 1]]) as usize;
        let start = self.blocks + number.checked_sub(1)? * BLOCK;
        let palette = self.palettes[i / DIRECTORY_PAGE].clone();
        Some((&bytes[start..start + BLOCK], &bytes[palette]))
    }
}

#[test]
fn one_world_uses_a_local_directory_and_the_full_seed() {
    let seed = u64::MAX;
    let mut data = vec![0; DIRECTORY_PAGE];
    data[0] = 1;
    data.extend(seed.to_le_bytes());
    data.extend(1u32.to_le_bytes());
    data.extend([1, 2, 3, 4]);
    data.resize(data.len() + BLOCK, 0);
    let page = Tiles::read_for(&data, &[seed]).unwrap();
    assert_eq!(&data[page.palettes[0].clone()], &[1, 2, 3, 4]);
    assert_eq!(page.blocks + BLOCK, data.len());
    assert!(Tiles::read_for(&data, &[seed ^ (1 << 63)]).is_err());
    assert!(Tiles::read_for(&data, &[0, seed]).is_err());
    data.push(0);
    assert!(Tiles::read_for(&data, &[seed]).is_err());
}

pub fn vertex(data: &[u8], palette: &[u8], i: usize, j: usize) -> [u8; 4] {
    let k = (j * (CELLS + 1) + i) * 2;
    let offset = u16::from_le_bytes([data[k], data[k + 1]]) as usize * 4;
    palette[offset..offset + 4].try_into().unwrap()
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
