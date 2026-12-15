//! Shared by the offline writer and the release reader. Little-endian metres.
use super::{BANK, SPACING};
use crate::{P, region, valley};

pub const MAGIC: &[u8; 8] = b"MILLt001";
pub const WIDTH: usize = (2. * BANK / SPACING) as usize + 1;
pub const ROWS: usize = ((region::MILL_END - region::MILL_START) / SPACING) as usize + 1;
pub const CELLS: usize = WIDTH * ROWS;
pub const MIN: usize = 22;
pub const MAX: usize = 34;
pub const RECORD: usize = 7 * 4; // Block and door
pub const PAGE: usize = 8 + 1 + MAX * RECORD + CELLS;
pub const BYTES: usize = 8 + CELLS * 4 + valley::PAGES * PAGE + 32;

/// Use the same diagonal and world origin for fitting, contact and tread.
pub fn sample(at: P, read: impl Fn(usize) -> f32) -> f32 {
    super::interpolate(at.x, at.z, SPACING, |x, z| {
        // The other vertex of the last cell has zero weight on the rim.
        let i = ((x + BANK) / SPACING) as usize;
        let j = ((z - region::MILL_START) / SPACING) as usize;
        read(j.min(ROWS - 1) * WIDTH + i.min(WIDTH - 1))
    })
}
