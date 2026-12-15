//! MILLt002 is a fixed directory of independent settlements. World metres,
//! little-endian, then a BLAKE3 checksum of the header and all pages.
use super::SPACING;
use crate::{Block, P, inlet::Site, p, valley};

pub const MAGIC: &[u8; 8] = b"MILLt002";
pub use crate::inlet::HALF;
pub const WIDTH: usize = (2. * HALF.x / SPACING) as usize + 1;
pub const ROWS: usize = (2. * HALF.z / SPACING) as usize + 1;
pub const CELLS: usize = WIDTH * ROWS;
pub const MIN: usize = 22;
pub const MAX: usize = 38;
pub const WAYPOINTS: usize = 384;
pub const HEADER: usize = 8 + 6 * 4 + 1 + 2; // page, two stands, half span, deck, counts
pub const RECORD: usize = 7 * 4 + 1; // Block, door, trade
pub const PAGE: usize = HEADER + MAX * RECORD + WAYPOINTS * 8 + CELLS * 5;
pub const BYTES: usize = 8 + valley::PAGES * PAGE + 32;

/// Original use of the property. No current resident or activity is implied.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
#[repr(u8)]
pub enum Trade {
    Mill,
    Inn,
    Fish,
    Market,
    Garden,
    Grain,
}

pub const WELL_HALF: P = p(0.94, 0.94);
pub const MARKET_HALF: P = p(1.2, 1.5);
pub const LIGHT_HALF: P = p(2.2, 2.2);
pub const WHEEL_HALF: P = p(0.95, 2.2);
pub const DECK_HALF: f32 = 1.65;

/// Contiguous walkable floor over the river. The earth below stays separate.
pub fn bridge_block(site: Site, half_span: f32, top: f32) -> Block {
    Block {
        center: site.bridge,
        half: if site.across.x != 0. {
            p(half_span, DECK_HALF)
        } else {
            p(DECK_HALF, half_span)
        },
        top,
    }
}

pub fn rail_blocks(deck: Block) -> [Block; 2] {
    let (side, half) = if deck.half.x > deck.half.z {
        (p(0., 1.50), p(deck.half.x, 0.08))
    } else {
        (p(1.50, 0.), p(0.08, deck.half.z))
    };
    [-1., 1.].map(|sign| Block {
        center: deck.center + side * sign,
        half,
        top: deck.top + 1.05,
    })
}

/// The origin lies on the inlet's 2 m lattice. The finer triangles split
/// along exactly the same lower-left to upper-right diagonal.
#[derive(Clone, Copy)]
pub struct Grid(pub P);

impl Grid {
    pub fn contains(self, at: P) -> bool {
        let d = at - self.0;
        d.x.abs() <= HALF.x && d.z.abs() <= HALF.z
    }

    pub fn point(self, i: usize) -> P {
        self.0 - HALF + p((i % WIDTH) as f32, (i / WIDTH) as f32) * SPACING
    }

    pub fn sample(self, at: P, read: impl Fn(usize) -> f32) -> f32 {
        let min = self.0 - HALF;
        super::interpolate(at.x, at.z, SPACING, |x, z| {
            // The outermost neighbour has zero weight on the north and east edges.
            let i = ((x - min.x) / SPACING) as usize;
            let j = ((z - min.z) / SPACING) as usize;
            read(j.min(ROWS - 1) * WIDTH + i.min(WIDTH - 1))
        })
    }
}
