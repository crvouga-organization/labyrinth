//! Shared collision and canopy inventory. Each tile is one contiguous run
//! of stems. Visiting a tile never runs the land-use or spacing models.
use crate::{
    p,
    region::{self, Tile, Tree},
    stream,
    valley::PAGES,
};
use std::sync::OnceLock;

pub const X: std::ops::Range<i32> = -12..12;
pub const Z: std::ops::Range<i32> = -22..1;
const WIDTH: usize = (X.end - X.start) as usize;
const CELLS: usize = WIDTH * (Z.end - Z.start) as usize;
const DIRECTORY: usize = 4 * (CELLS * PAGES + 1);
const RECORD: usize = 7;
const BUNDLED: &[u8] = include_bytes!("../../content/current/grove.pack");

fn inventory() -> &'static [u8] {
    static DATA: OnceLock<&[u8]> = OnceLock::new();
    DATA.get_or_init(|| {
        let data = crate::content::read("grove", BUNDLED, b"MILLg001", 2_000_000)
            .expect("validate grove bank");
        let bundled = &BUNDLED[8..BUNDLED.len() - 32];
        assert!(
            data.as_ref() == bundled,
            "grove collision release differs from the connected build"
        );
        let (directory, stems) = bundled.split_at(DIRECTORY);
        let mut previous = 0;
        for (i, word) in directory.chunks_exact(4).enumerate() {
            let end = u32::from_le_bytes(word.try_into().unwrap()) as usize;
            assert!(end >= previous && end <= previous + 42 && (i > 0 || end == 0));
            previous = end;
        }
        assert_eq!(previous * RECORD, stems.len());
        bundled
    })
}

pub fn trees(seed: u64, cell: Tile) -> Vec<Tree> {
    if !X.contains(&cell.0) || !Z.contains(&cell.1) {
        return Vec::new();
    }
    let page = seed % PAGES as u64;
    let tile = (cell.1 - Z.start) as usize * WIDTH + (cell.0 - X.start) as usize;
    let (directory, stems) = inventory().split_at(DIRECTORY);
    let i = 4 * (page as usize * CELLS + tile);
    let offset =
        |k: usize| u32::from_le_bytes(directory[k..k + 4].try_into().unwrap()) as usize * RECORD;
    let rows = &stems[offset(i)..offset(i + 4)];
    let base = region::corner(cell);
    let prefix = stream(stream(page, cell.0 as u64), cell.1 as u64);
    rows.chunks_exact(RECORD)
        .map(|r| {
            let metres = |i: usize| u16::from_le_bytes([r[i], r[i + 1]]) as f32 / 1000.;
            // The low byte is a dictionary key within a tile. Zero names the old oak.
            Tree {
                pos: base + p(metres(0), metres(2)),
                height: metres(4),
                seed: if r[6] == 0 {
                    stream(page, 2711)
                } else {
                    stream(prefix, r[6] as u64)
                },
            }
        })
        .collect()
}
