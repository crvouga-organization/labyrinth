//! Read-only fine grid and settlement pages. No planning in the authority.
use super::{BANK, format::*};
use crate::{Block, P, content, p, region, valley};
use std::sync::OnceLock;

// Bootstrap the independent compiler before content/current/town.pack exists.
// Integrator replaces the literal with include_bytes!("../../../content/current/town.pack").
static BUNDLED: &[u8] = b"MILLt001";

struct Page {
    plots: Vec<Block>,
    doors: Vec<P>,
    wear: Box<[u8]>,
}

struct Survey {
    heights: Vec<f32>,
    pages: Vec<Page>,
}

fn metres(bytes: &[u8]) -> impl Iterator<Item = f32> {
    bytes
        .as_chunks::<4>()
        .0
        .iter()
        .copied()
        .map(f32::from_le_bytes)
}

fn decode(data: &[u8]) -> Survey {
    assert_eq!(data.len() + 40, BYTES, "incompatible town size");
    let (grid, pages) = data.split_at(CELLS * 4);
    let heights: Vec<_> = metres(grid).collect();
    assert!(heights.iter().all(|h| h.is_finite()));
    let pages = pages
        .as_chunks::<PAGE>()
        .0
        .iter()
        .enumerate()
        .map(|(index, page)| {
            assert_eq!(page[..8], (index as u64).to_le_bytes());
            let n = page[8] as usize;
            assert!((MIN..=MAX).contains(&n));
            let (records, wear) = page[9..].split_at(MAX * RECORD);
            let mut plots = Vec::with_capacity(n);
            let mut doors = Vec::with_capacity(n);
            for bytes in &records.as_chunks::<RECORD>().0[..n] {
                let mut words = metres(bytes);
                let mut next = || words.next().unwrap();
                let block = Block {
                    center: p(next(), next()),
                    half: p(next(), next()),
                    top: next(),
                };
                let at = p(next(), next());
                assert!(
                    inside(at.x, at.z)
                        && inside(block.center.x, block.center.z)
                        && block.half.x > 0.
                        && block.half.z > 0.
                        && block.top.is_finite()
                        && !block.contains(at, 0.6),
                    "invalid town record"
                );
                plots.push(block);
                doors.push(at);
            }
            Page {
                plots,
                doors,
                wear: wear.into(),
            }
        })
        .collect();
    Survey { heights, pages }
}

fn survey() -> &'static Survey {
    static BANK_DATA: OnceLock<Survey> = OnceLock::new();
    BANK_DATA.get_or_init(|| {
        let bytes = content::read("town", BUNDLED, MAGIC, BYTES).expect("validate town pack");
        if BUNDLED.len() > MAGIC.len() {
            assert_eq!(BUNDLED.len(), BYTES);
            assert!(
                bytes.as_ref() == &BUNDLED[8..BYTES - 32],
                "town collision release differs from this build"
            );
        }
        decode(&bytes)
    })
}

fn page(seed: u64) -> &'static Page {
    &survey().pages[(seed % valley::PAGES as u64) as usize]
}

/// Habitable footprints in world metres. Indices are stable within a survey page.
pub fn plots(seed: u64) -> &'static [Block] {
    &page(seed).plots
}

/// Centre of the front yard, one metre out along the outward wall normal.
/// The index must come from `plots(seed)`.
pub fn door(seed: u64, index: usize) -> P {
    page(seed).doors[index]
}

pub(super) fn inside(x: f32, z: f32) -> bool {
    x.abs() <= BANK && (region::MILL_START..=region::MILL_END).contains(&z)
}

/// Use the same diagonal as both the mesh and the height field.
pub(super) fn height(x: f32, z: f32) -> f32 {
    let grid = &survey().heights;
    sample(p(x, z), |i| grid[i])
}

/// Historical tread on the same triangles, normalized from quiet ground to
/// the busiest cartway. Beyond the fine site the country owns its own trails.
pub fn wear(seed: u64, at: P) -> f32 {
    if !inside(at.x, at.z) {
        return 0.;
    }
    let grid = &page(seed).wear;
    (sample(at, |i| grid[i] as f32) / 255.).clamp(0., 1.)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::{START, terrain};

    #[test]
    fn compiled_pages_keep_positions_and_footfall_aligned() {
        let period = valley::PAGES as u64;
        for seed in (0..period).chain([18_374_613, 958_318, u64::MAX]) {
            let homes = plots(seed);
            assert!(std::ptr::eq(homes, plots(seed % period)));
            assert!((MIN..=MAX).contains(&homes.len()));
            assert!(wear(seed, START) > 0.75);
            for (i, b) in homes.iter().enumerate() {
                let q = door(seed, i);
                let d = q - b.center;
                assert!(d.x == 0. || d.z == 0.);
                assert!(!homes.iter().any(|r| r.contains(q, 0.60)));
                assert!(wear(seed, q) > 0.25);
                assert_eq!(wear(seed, b.center), 0.);
                assert_eq!(door(seed % period, i), q);
                assert!(terrain::ground(q.x, q.z) > crate::harbor::SEA);
            }
        }
        for q in [p(0., 0.), p(-BANK - 0.1, START.z), p(f32::NAN, START.z)] {
            assert_eq!(wear(7, q), 0.);
        }
    }

    #[test]
    fn shipping_heights_match_every_fine_survey_vertex() {
        for i in 0..CELLS {
            let x = (i % WIDTH) as f32 * terrain::SPACING - BANK;
            let z = (i / WIDTH) as f32 * terrain::SPACING + region::MILL_START;
            assert_eq!(
                height(x, z),
                terrain::source_survey(x, z),
                "vertex {x}, {z}"
            );
        }
    }
}
