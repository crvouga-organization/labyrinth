//! Read-only settlement history. The heavy grids are borrowed directly from
//! the validated release. Only the selected page's small directory is decoded.
use super::format::*;
pub use super::format::{COHORT_YEARS, Generation, History, Holding, Household, Trade};
use crate::{Block, P, content, inlet, p, worlds};
use std::sync::OnceLock;

pub(crate) static BUNDLED: &[u8] = include_bytes!("../../../content/current/town.pack");

struct Page {
    grid: Grid,
    plots: Vec<Block>,
    doors: Vec<P>,
    trades: Vec<Trade>,
    stall: P,
    well: P,
    deck: Block,
    route: Vec<P>,
    history: Option<History>,
    heights: &'static [[u8; 4]],
    wear: &'static [u8],
}

fn metres(bytes: &[u8]) -> impl Iterator<Item = f32> + '_ {
    bytes
        .as_chunks::<4>()
        .0
        .iter()
        .copied()
        .map(f32::from_le_bytes)
}

fn decode(seed: u64, page: &'static [u8]) -> Page {
    let site = inlet::site(seed);
    let grid = Grid(site.origin);
    let (header, body) = page.split_at(HEADER);
    assert_eq!(header[..8], seed.to_le_bytes(), "wrong town page");
    let mut values = metres(&header[8..]);
    let mut next = || values.next().unwrap();
    let stall = p(next(), next());
    let well = p(next(), next());
    let deck = bridge_block(site, next(), next());
    assert!(grid.contains(stall) && grid.contains(well));
    assert!(deck.half.x.max(deck.half.z) > DECK_HALF && deck.top.is_finite());
    let n = header[HEADER - 3] as usize;
    let points = u16::from_le_bytes(header[HEADER - 2..].try_into().unwrap()) as usize;
    assert!((MIN..=MAX).contains(&n) && (2..=WAYPOINTS).contains(&points));

    let (lots, body) = body.split_at(MAX * RECORD);
    let (path, body) = body.split_at(WAYPOINTS * 8);
    let (heights, wear) = body.split_at(CELLS * 4);
    let mut plots = Vec::with_capacity(n);
    let mut doors = Vec::with_capacity(n);
    let mut trades = Vec::with_capacity(n);
    for record in &lots.as_chunks::<RECORD>().0[..n] {
        let mut values = metres(record);
        let mut next = || values.next().unwrap();
        let b = Block {
            center: p(next(), next()),
            half: p(next(), next()),
            top: next(),
        };
        let door = p(next(), next());
        assert!(
            grid.contains(door)
                && grid.contains(b.center - b.half)
                && grid.contains(b.center + b.half)
                && b.half.x > 0.
                && b.half.z > 0.
                && b.top.is_finite()
                && !b.contains(door, 0.6),
            "invalid town record"
        );
        plots.push(b);
        doors.push(door);
        trades.push(Trade::ALL[record[RECORD - 1] as usize]);
    }
    assert_eq!(trades[super::MILL], Trade::Mill);
    assert_eq!(trades[super::INN], Trade::Inn);
    let mut coords = metres(path);
    let route: Vec<_> = (0..points)
        .map(|_| p(coords.next().unwrap(), coords.next().unwrap()))
        .collect();
    assert!(route.iter().all(|&q| grid.contains(q)));
    assert_eq!(route[0], site.landing);
    assert_eq!(route[points - 1], site.exit);
    assert!(metres(heights).all(f32::is_finite));
    Page {
        grid,
        plots,
        doors,
        trades,
        stall,
        well,
        deck,
        route,
        history: History::read(&path[points * 8..], n, grid),
        heights: heights.as_chunks::<4>().0,
        wear,
    }
}

fn page(seed: u64) -> &'static Page {
    struct Lot {
        bytes: &'static [u8],
        page: OnceLock<Page>,
    }
    static PAGES: OnceLock<Box<[Lot]>> = OnceLock::new();
    let i = worlds::slot(seed);
    let pages = PAGES.get_or_init(|| {
        let ids = worlds::installed();
        let bytes = content::resident("town", BUNDLED, MAGIC, 40 + ids.len() * PAGE)
            .expect("validate town pack");
        assert_eq!(bytes.len(), ids.len() * PAGE, "incompatible town size");
        bytes
            .chunks_exact(PAGE)
            .zip(ids)
            .map(|(bytes, &id)| {
                assert_eq!(bytes[..8], id.to_le_bytes(), "wrong town page");
                Lot {
                    bytes,
                    page: OnceLock::new(),
                }
            })
            .collect()
    });
    pages[i].page.get_or_init(|| decode(seed, pages[i].bytes))
}

/// Habitable footprints in world metres. Indices are stable on a page.
pub fn plots(seed: u64) -> &'static [Block] {
    &page(seed).plots
}

/// Centre of the front yard one metre out along the outward wall normal.
pub fn door(seed: u64, index: usize) -> P {
    page(seed).doors[index]
}

pub fn trade(seed: u64, index: usize) -> Trade {
    page(seed).trades[index]
}

/// Compiled generations and their surviving holdings. Original MILLt002
/// releases contain the geometry and founding trades alone.
pub fn history(seed: u64) -> Option<&'static History> {
    page(seed).history.as_ref()
}

pub fn household(seed: u64, index: usize) -> Option<&'static Household> {
    history(seed)?.households.get(index)
}

/// The principal freight walk, from the dry pier end to the inland track.
pub fn route(seed: u64) -> &'static [P] {
    &page(seed).route
}

/// A separate slab above the streambed. Include this floor in foot contacts.
pub fn bridge(seed: u64) -> Block {
    page(seed).deck
}

pub fn rails(seed: u64) -> [Block; 2] {
    rail_blocks(bridge(seed))
}

/// Standing points for errands. The surveyed centres themselves are solid.
pub fn well_side(seed: u64) -> P {
    page(seed).well
}

pub fn stall(seed: u64) -> P {
    page(seed).stall
}

pub fn inside(seed: u64, at: P) -> bool {
    page(seed).grid.contains(at)
}

/// Ground inside the fine rectangle, including cuts and foundations. Excludes
/// bridge and pier slabs. Use the same triangles for contact and the mesh.
pub fn height(seed: u64, at: P) -> f32 {
    let page = page(seed);
    debug_assert!(page.grid.contains(at));
    page.grid
        .sample(at, |i| f32::from_le_bytes(page.heights[i]))
}

/// Historical use on those triangles. Outside the site the tracks own wear.
pub fn wear(seed: u64, at: P) -> f32 {
    let page = page(seed);
    if !page.grid.contains(at) {
        return 0.;
    }
    (page.grid.sample(at, |i| page.wear[i] as f32) / 255.).clamp(0., 1.)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::{harbor, terrain};

    #[test]
    fn selected_page_agrees_with_the_survey_and_its_footprints() {
        for &seed in crate::worlds::installed() {
            let site = inlet::site(seed);
            let homes = plots(seed);
            assert!(std::ptr::eq(homes, plots(seed)));
            if let Some(h) = history(seed) {
                assert_eq!(h.households.len(), homes.len());
                assert_eq!(household(seed, homes.len()), None);
            }
            assert_eq!(homes[terrain::MILL].center, site.wheel + inlet::MILL_OFFSET);
            assert_eq!(route(seed).first(), Some(&site.landing));
            assert_eq!(route(seed).last(), Some(&site.exit));
            for &q in route(seed).iter().chain([&well_side(seed), &stall(seed)]) {
                assert!(wear(seed, q) >= 0.25);
                assert!(!homes.iter().any(|b| b.contains(q, 0.60)));
            }
            assert_eq!(bridge(seed).center, site.bridge);
            assert!(height(seed, site.bridge) < bridge(seed).top);
            assert!(
                rails(seed)
                    .iter()
                    .all(|rail| !rail.contains(site.bridge, 1.30))
            );
            for (i, b) in homes.iter().enumerate() {
                let q = door(seed, i);
                let d = q - b.center;
                assert!(d.x == 0. || d.z == 0.);
                assert!(!homes.iter().any(|r| r.contains(q, 0.60)));
                assert!(wear(seed, q) > 0.25);
                assert_eq!(wear(seed, b.center), 0.);
                assert!(height(seed, q) > harbor::SEA);
                assert!(inlet::water(seed, q).is_none());
            }
            for q in [site.origin + HALF + p(0.1, 0.), p(f32::NAN, site.origin.z)] {
                assert!(!inside(seed, q));
                assert_eq!(wear(seed, q), 0.);
            }
        }
    }

    #[test]
    fn each_fine_border_uses_the_original_inlet_triangles() {
        for &seed in crate::worlds::installed() {
            let grid = Grid(inlet::site(seed).origin);
            for i in 0..CELLS {
                if i % WIDTH == 0
                    || i % WIDTH == WIDTH - 1
                    || i / WIDTH == 0
                    || i / WIDTH == ROWS - 1
                {
                    let q = grid.point(i);
                    assert_eq!(
                        height(seed, q),
                        inlet::height(seed, q).unwrap(),
                        "page {seed} at {q:?}"
                    );
                }
            }
        }
    }
}
