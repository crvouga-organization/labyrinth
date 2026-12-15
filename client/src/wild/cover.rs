//! Address a compiled stand without allocating per tile. The only reconstructed
//! geometry is the active distance band, projected onto the physics grid.
use super::{CELLS, STEP, Tile, atlas::*, colour, region};
use std::{borrow::Cow, sync::OnceLock};

static BUNDLED: &[u8] = include_bytes!("../../../content/current/meadow.pack");

struct Meadow {
    bytes: Cow<'static, [u8]>,
    offset: usize,
    forms: Vec<Stamp>,
}

impl Meadow {
    fn decode(bytes: Cow<'static, [u8]>) -> Result<Self, &'static str> {
        let Some((header, body)) = bytes.split_at_checked(8) else {
            return Err("truncated header");
        };
        if header[..4] != GRID {
            return Err("different meadow survey dimensions");
        }
        let n = u32::from_le_bytes(header[4..8].try_into().unwrap()) as usize;
        let Some((mut cursor, rest)) = body.split_at_checked(n) else {
            return Err("truncated stamp library");
        };
        let mut forms = Vec::with_capacity(FORMS);
        for _ in 0..FORMS {
            let stamp =
                bincode::deserialize_from(&mut cursor).map_err(|_| "invalid stamp format")?;
            if !valid(&stamp) {
                return Err("invalid stem geometry");
            }
            forms.push(stamp);
        }
        if !cursor.is_empty() {
            return Err("trailing stamp data");
        }
        let offset = 8 + n;
        let Some((index, data)) = rest.split_at_checked(DIRECTORY) else {
            return Err("truncated directory");
        };
        let mut n = 0;
        for item in index.chunks_exact(2) {
            let block = u16::from_le_bytes([item[0], item[1]]);
            if block != 0 {
                n += 1;
                if block != n {
                    return Err("invalid meadow block order");
                }
            }
        }
        if n == 0 || n as usize * BLOCK != data.len() {
            return Err("wrong meadow extent");
        }
        Ok(Self {
            bytes,
            offset,
            forms,
        })
    }

    fn block(&self, seed: u64, key: Tile) -> Option<&[u8]> {
        let i = self.offset + index(seed, key)?;
        let k = u16::from_le_bytes([self.bytes[i], self.bytes[i + 1]]) as usize;
        let pos = self.offset + DIRECTORY + k.checked_sub(1)? * BLOCK;
        Some(&self.bytes[pos..pos + BLOCK])
    }
}

pub(super) struct Surface {
    pub pigment: u32,
    pub wear: f32,
    pub shade: f32,
}

#[derive(Clone, Copy, PartialEq)]
pub(super) enum Bed {
    Grass,
    Rock,
    Paving,
}

pub(super) struct CoverTile {
    stamps: &'static [Stamp],
    data: &'static [u8],
}

pub(super) fn lookup(seed: u64, key: Tile) -> Option<CoverTile> {
    static STORE: OnceLock<Meadow> = OnceLock::new();
    let meadow = STORE.get_or_init(|| {
        let data = wire::content::read("meadow", BUNDLED, MAGIC, LIMIT).expect("meadow release");
        Meadow::decode(data).unwrap_or_else(|e| {
            panic!("{e}. Verify meadow.pack with python3 tools/content.py check meadow")
        })
    });
    Some(CoverTile {
        stamps: &meadow.forms,
        data: meadow.block(seed, key)?,
    })
}

impl CoverTile {
    pub fn vertex(&self, x: usize, z: usize) -> Surface {
        let k = ((CELLS + 1) * z + x) * 4;
        let p = &self.data[k..k + 4];
        Surface {
            pigment: u32::from_be_bytes([0, p[0], p[1], p[2]]),
            shade: (p[3] >> 4) as f32 / 15.,
            wear: (p[3] & 15) as f32 / 15.,
        }
    }
    fn code(&self, x: usize, z: usize) -> u16 {
        let k = VERTICES + 2 * (CELLS * z + x);
        u16::from_le_bytes([self.data[k], self.data[k + 1]])
    }
    pub fn bed(&self, x: usize, z: usize) -> Option<Bed> {
        match self.code(x, z) {
            OMIT => None,
            PAVING => Some(Bed::Paving),
            BEDROCK => Some(Bed::Rock),
            _ => Some(Bed::Grass),
        }
    }
    pub fn square(&self, x: usize, z: usize) -> (&Stamp, u16) {
        let code = self.code(x, z);
        (&self.stamps[code as usize >> TUFTS], code & ROOTS)
    }
}

/// Detailed surveys blend against the exact colour on either side of the join.
pub(super) fn pigment(seed: u64, x: f32, z: f32) -> u32 {
    let key = region::key(wire::p(x, z));
    let tile = lookup(seed, key).expect("detail boundary inside meadow survey");
    let q = region::corner(key);
    let (u, w) = ((x - q.x) / STEP, (z - q.z) / STEP);
    let i = (u as usize).min(CELLS - 1);
    let j = (w as usize).min(CELLS - 1);
    let row = |k| {
        colour(
            tile.vertex(i, k).pigment,
            tile.vertex(i + 1, k).pigment,
            u - i as f32,
        )
    };
    colour(row(j), row(j + 1), w - j as f32)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn reject_wrong_geometry_and_truncated_blocks() {
        let data = &BUNDLED[8..BUNDLED.len() - 32];
        assert!(Meadow::decode(Cow::Borrowed(&data[..8])).is_err());
        assert!(Meadow::decode(Cow::Borrowed(&data[..data.len() - 1])).is_err());
        let mut corrupt = data.to_vec();
        corrupt[8..12].copy_from_slice(&f32::NAN.to_le_bytes());
        assert!(Meadow::decode(Cow::Owned(corrupt)).is_err());
    }
}
