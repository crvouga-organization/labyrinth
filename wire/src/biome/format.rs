//! Exact totals are taken over the unoccupied, emerged survey. Resolve a
//! mixed island once here, before the first house or resident is selected.
pub const MAGIC: &[u8; 8] = b"MILLB201";
pub const LIMIT: usize = 65_536;
pub const ONE: u64 = 63;
pub const AREA: u64 = ONE.pow(4);

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
#[repr(u8)]
pub enum Biome {
    Grove,
    Reed,
    Crag,
}

/// The three fictional communities share crafts within a settlement.
/// The order is also the skin bank's order, never a random draw per person.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
#[repr(u8)]
pub enum People {
    Linden,
    Nacre,
    Flint,
}

#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Island {
    pub climate: super::Climate,
    pub setting: super::Setting,
    pub biome: Biome,
    /// Shares of woodland, water meadow and exposed ground sum to one.
    pub shares: [f32; 3],
    pub moisture: f32,
    pub fertility: f32,
    pub flood: f32,
    pub cover: f32,
}

impl Island {
    pub fn people(self) -> People {
        match self.biome {
            Biome::Grove => People::Linden,
            Biome::Reed => People::Nacre,
            Biome::Crag => People::Flint,
        }
    }

    /// Shared craft dyes in sRGB. Primary, light inlay, deep trim.
    pub fn palette(self) -> [u32; 3] {
        match self.biome {
            Biome::Grove => [0x98b476, 0xe4ba57, 0x275946],
            Biome::Reed => [0x71b5b2, 0xf1a789, 0x355574],
            Biome::Crag => [0xac91aa, 0xf3ce96, 0x773e38],
        }
    }
}

pub fn read(bytes: &[u8], seeds: &[u64]) -> Result<Vec<Island>, &'static str> {
    let prefix = seeds
        .len()
        .checked_mul(9 * 8)
        .ok_or("biome count overflow")?;
    let (census, weather) = bytes.split_at_checked(prefix).ok_or("short biome census")?;
    let mut islands = read_census(census, seeds)?;
    if !weather.is_empty() {
        super::climate::read(weather, seeds, &mut islands)?;
    }
    Ok(islands)
}

pub use super::climate::{CLIMATE, append};

fn read_census(bytes: &[u8], seeds: &[u64]) -> Result<Vec<Island>, &'static str> {
    const ROW: usize = 9 * 8;
    if bytes.len() != ROW * seeds.len() {
        return Err("wrong number of island censuses");
    }
    seeds
        .iter()
        .zip(bytes.chunks_exact(ROW))
        .map(|(&seed, row)| {
            let [id, n, wood, wet, open, moisture, fertility, flood, cover] =
                std::array::from_fn(|i| {
                    u64::from_le_bytes(row[i * 8..i * 8 + 8].try_into().unwrap())
                });
            if id != seed || n == 0 || n > u32::MAX.into() {
                return Err("missing island or impossible survey extent");
            }
            let sum = n * AREA;
            if [wood, wet, open].iter().any(|&v| v > sum)
                || wood + wet + open != sum
                || [moisture, fertility, flood, cover]
                    .iter()
                    .any(|&v| v > ONE * n)
            {
                return Err("inconsistent areas or soil samples");
            }
            // Exact ties prefer sheltered timber, then rushes, then open stone.
            // Classify with integers to keep the choice invariant across targets.
            let biome = if wood >= wet.max(open) {
                Biome::Grove
            } else if wet >= open {
                Biome::Reed
            } else {
                Biome::Crag
            };
            let mean = |q| q as f32 / (ONE * n) as f32;
            Ok(Island {
                climate: super::Climate::LEGACY,
                setting: super::Setting::default(),
                biome,
                shares: [wood, wet, open].map(|v| v as f32 / sum as f32),
                moisture: mean(moisture),
                fertility: mean(fertility),
                flood: mean(flood),
                cover: mean(cover),
            })
        })
        .collect()
}
