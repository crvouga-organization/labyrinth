//! One immutable stem run per tile. Rapier reads the millimetre positions
//! and sizes. The canopy gets the same row's growth history in Tree::seed.
use crate::{
    P, p,
    region::{self, Tile, Tree},
    worlds,
};
use std::sync::OnceLock;

pub const X: std::ops::Range<i32> =
    (crate::basin::WEST / region::SIZE) as i32..(crate::basin::EAST / region::SIZE) as i32;
pub const Z: std::ops::Range<i32> =
    (crate::basin::SOUTH / region::SIZE) as i32..(crate::basin::NORTH / region::SIZE) as i32;
const WIDTH: usize = (X.end - X.start) as usize;
const CELLS: usize = WIDTH * (Z.end - Z.start) as usize;
const RECORD: usize = 12;
pub(crate) static BUNDLED: &[u8] = include_bytes!("../../content/current/grove.pack");

/// Each sector runs counterclockwise in survey x,z, starting at +X.
/// The same axes are used to sample shelter and grow the supporting limb.
pub const DIRECTIONS: [P; 8] = {
    const D: f32 = std::f32::consts::FRAC_1_SQRT_2;
    [
        p(1., 0.),
        p(D, D),
        p(0., 1.),
        p(-D, D),
        p(-1., 0.),
        p(-D, -D),
        p(0., -1.),
        p(D, -D),
    ]
};

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
#[repr(u8)]
pub enum Species {
    Oak,
    Willow,
    Birch,
    Pine,
}

// Horizontal excursion at full flex in wind.wgsl, including the turn of
// a leaf tip: (0.11 + 0.16 + 0.8 * 0.074) * hypot(1, 0.23) < 0.34 m.
pub const SWAY: f32 = 0.34;
/// The flared base and bark ridges occupy this many trunk radii.
pub const FLARE: f32 = 1.6;

impl Species {
    /// Space from the root to the outer leaf in a gust, in metres.
    /// The woodland mesh fixtures check the still-air part at every LOD.
    pub fn clearance(self, height: f32) -> f32 {
        [0.68, 0.62, 0.49, 0.56][self as usize] * height + SWAY
    }
}

/// Eight branch patterns, from an open-grown crown to a wind-pruned fan.
/// The compiler rotates each looking for the closest match to the surviving
/// buds. Four species and two life stages share 64 normalized silhouettes.
#[derive(Clone, Copy)]
pub struct Form {
    pub species: Species,
    pub mature: bool,
    pub branches: [u8; 8],
    pub sweep: f32,
}

impl Form {
    pub const COUNT: u16 = 64;

    pub fn new(key: u16) -> Self {
        assert!(key < Self::COUNT);
        let (branches, sweep) = [
            ([3, 2, 2, 3, 1, 2, 3, 0], 0.08),
            ([2, 3, 1, 0, 3, 2, 1, 2], 0.12),
            ([3, 1, 0, 3, 0, 2, 2, 1], 0.21),
            ([3, 0, 2, 1, 0, 2, 0, 2], 0.36),
            ([3, 2, 2, 0, 1, 0, 2, 3], 0.52),
            ([3, 2, 0, 1, 0, 1, 2, 0], 0.63),
            ([3, 1, 2, 0, 0, 0, 1, 3], 0.81),
            ([3, 2, 0, 0, 0, 0, 2, 1], 0.96),
        ][key as usize % 8];
        Self {
            species: [Species::Oak, Species::Willow, Species::Birch, Species::Pine]
                [key as usize / 16],
            mature: key & 8 != 0,
            branches,
            sweep,
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Crown {
    pub model: u16,
    /// Rotation of the model in eighths of a turn towards survey +Z.
    pub turn: u8,
    pub years: u8,
    /// Relative incident light and available water, 0..1.
    pub light: f32,
    pub water: f32,
    /// Residual lean towards the opening, relative to the shared form.
    pub sweep: f32,
    /// Pruned, short, full and dominant laterals, in DIRECTIONS order.
    pub buds: [u8; 8],
}

impl Crown {
    pub fn encode(self) -> [u8; 5] {
        let level = |v: f32| (v.clamp(0., 1.) * 15.).round() as u8;
        assert!(self.model < Form::COUNT && self.turn < 8);
        let mut buds = 0u16;
        for (i, bud) in self.buds.into_iter().enumerate() {
            assert!(bud <= 3);
            buds |= (bud as u16) << (2 * i);
        }
        let [a, b] = buds.to_le_bytes();
        [
            (self.years.clamp(4, 124) / 4) << 3 | self.turn,
            level(self.light) << 4 | level(self.water),
            self.model as u8 | (((self.sweep.clamp(0., 1.) * 3.).round() as u8) << 6),
            a,
            b,
        ]
    }

    /// No second look-up or neighbourhood search when a plant changes detail.
    pub fn from_seed(seed: u64) -> Self {
        let [_, _, _, kind, soil, drift, a, b] = seed.to_le_bytes();
        let buds = u16::from_le_bytes([a, b]);
        Self {
            model: (drift & 63) as u16,
            turn: kind & 7,
            years: (kind >> 3) * 4,
            light: (soil >> 4) as f32 / 15.,
            water: (soil & 15) as f32 / 15.,
            sweep: (drift >> 6) as f32 / 3.,
            buds: std::array::from_fn(|i| ((buds >> (2 * i)) & 3) as u8),
        }
    }

    /// The seed source and original microsite remain fixed when neighbouring
    /// plants alter the light or a finer representation adds more leaflets.
    pub fn identity(seed: u64) -> u64 {
        seed & 0xff_ffff
    }

    pub fn page(seed: u64) -> u64 {
        crate::worlds::id((Self::identity(seed) >> 8) as usize / CELLS)
    }
}

fn inventory() -> (&'static [u8], &'static [u8]) {
    static DATA: OnceLock<(&[u8], &[u8])> = OnceLock::new();
    *DATA.get_or_init(|| {
        let data = crate::content::resident("grove", BUNDLED, b"MILLg002", 2_000_000)
            .expect("validate grove bank");
        let cells = CELLS * worlds::installed().len();
        // A stem identity reserves two bytes for its cell in this bank.
        assert!(cells <= 65536, "grove bank exceeds the cell address space");
        let (directory, stems) = data.split_at(4 * (cells + 1));
        let mut previous = 0;
        for (i, word) in directory.chunks_exact(4).enumerate() {
            let end = u32::from_le_bytes(word.try_into().unwrap()) as usize;
            assert!(end >= previous && end <= previous + 42 && (i > 0 || end == 0));
            previous = end;
        }
        assert_eq!(previous * RECORD, stems.len());
        (directory, stems)
    })
}

fn decode(cell: Tile, index: usize, rows: &[u8]) -> Vec<Tree> {
    let [lo, hi] = (index as u16).to_le_bytes();
    let base = region::corner(cell);
    rows.chunks_exact(RECORD)
        .map(|r| {
            let metres = |i: usize| u16::from_le_bytes([r[i], r[i + 1]]) as f32 / 1000.;
            Tree {
                pos: base + p(metres(0), metres(2)),
                height: metres(4),
                seed: u64::from_le_bytes([r[6], lo, hi, r[7], r[8], r[9], r[10], r[11]]),
            }
        })
        .collect()
}

fn rows(seed: u64, cell: Tile) -> Option<(usize, &'static [u8])> {
    if !X.contains(&cell.0) || !Z.contains(&cell.1) {
        return None;
    }
    let page = crate::worlds::slot(seed);
    let tile = (cell.1 - Z.start) as usize * WIDTH + (cell.0 - X.start) as usize;
    let (directory, stems) = inventory();
    let index = page * CELLS + tile;
    let i = 4 * index;
    let offset =
        |k: usize| u32::from_le_bytes(directory[k..k + 4].try_into().unwrap()) as usize * RECORD;
    let rows = &stems[offset(i)..offset(i + 4)];
    (!rows.is_empty()).then_some((index, rows))
}

/// Let a streaming pass skip empty tiles without allocating or decoding.
pub fn occupied(seed: u64, tile: Tile) -> bool {
    rows(seed, tile).is_some()
}

pub fn trees(seed: u64, cell: Tile) -> Vec<Tree> {
    rows(seed, cell).map_or_else(Vec::new, |(index, rows)| decode(cell, index, rows))
}

#[test]
fn growth_record_round_trip_at_a_tile_seam() {
    let crown = Crown {
        model: 27,
        turn: 7,
        years: 56,
        light: 0.8,
        water: 1.,
        sweep: 1.,
        buds: [0, 2, 1, 3, 3, 0, 2, 0],
    };
    let mut row = vec![];
    for value in [31_999u16, 0, 8_520] {
        row.extend(value.to_le_bytes());
    }
    row.push(28);
    row.extend(crown.encode());
    let cell = (X.start, Z.start);
    for (slot, &id) in worlds::installed().iter().enumerate() {
        let tree = decode(cell, slot * CELLS, &row)[0];
        assert_eq!(region::key(tree.pos), cell);
        assert_eq!(tree.height, 8.52);
        assert_eq!(Crown::from_seed(tree.seed), crown);
        assert_eq!(Crown::page(tree.seed), id);
        assert_eq!(Crown::identity(tree.seed), (slot * CELLS) as u64 * 256 + 28);
    }
}
