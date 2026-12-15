//! Two-metre survey shared by Rapier, surface pigment, plants and contact audio.
//! The bundled authority fixes the collision surface. A compatible external
//! release can vary the history of the soil without moving anyone's feet.
use std::{borrow::Cow, sync::OnceLock};

use crate::{region::STEP, valley::PAGES};
pub const WEST: f32 = -448.;
pub const EAST: f32 = 448.;
pub const SOUTH: f32 = -448.;
pub const NORTH: f32 = 160.;
pub const WIDTH: usize = ((EAST - WEST) / STEP) as usize + 1;
pub const ROWS: usize = ((NORTH - SOUTH) / STEP) as usize + 1;
pub const FORMAT: &[u8; 8] = b"MILLb003";
const CELL: usize = 6;
pub const PAGE: usize = 8 + WIDTH * ROWS * CELL;
// One address across codegen units. Inlining the byte slice as a const can
// embed a second complete copy of the survey in each executable.
static BUNDLED: &[u8] = include_bytes!("../../content/current/basin.pack");

#[derive(Clone, Copy, Debug)]
pub struct Soil {
    /// Water retained by this part of the slope, from dry to saturated.
    pub damp: f32,
    /// Log-scaled upstream catchment area, normalized to the range 0..1.
    pub runoff: f32,
}

fn compatible(bytes: &[u8]) -> bool {
    bytes.len() == PAGES * PAGE
        && BUNDLED.len() == bytes.len() + 40
        && BUNDLED.starts_with(FORMAT)
        && bytes
            .chunks_exact(PAGE)
            .zip(BUNDLED[8..].chunks_exact(PAGE))
            .all(|(page, base)| {
                page[..8] == base[..8]
                    && page[8..]
                        .chunks_exact(CELL)
                        .zip(base[8..].chunks_exact(CELL))
                        .all(|(a, b)| a[..4] == b[..4])
            })
}

fn survey(seed: u64) -> &'static [u8] {
    static BANK: OnceLock<Cow<'static, [u8]>> = OnceLock::new();
    let data = BANK.get_or_init(|| {
        let data = crate::content::read("basin", BUNDLED, FORMAT, 40 + PAGES * PAGE)
            .unwrap_or_else(|e| panic!("{e}"));
        assert!(
            data.len() == PAGES * PAGE
                && data
                    .chunks_exact(PAGE)
                    .enumerate()
                    .all(|(i, page)| page[..8] == (i as u64).to_le_bytes())
                && (matches!(data, Cow::Borrowed(_)) || compatible(&data)),
            "Incompatible survey. Select the basin release for this server."
        );
        data
    });
    let index = (seed % PAGES as u64) as usize;
    &data[index * PAGE + 8..(index + 1) * PAGE]
}

fn grid(x: f32, z: f32) -> Option<(f32, f32)> {
    if (WEST..=EAST).contains(&x) && (SOUTH..=NORTH).contains(&z) {
        Some(((x - WEST) / STEP, (z - SOUTH) / STEP))
    } else {
        None
    }
}

/// Collision needs the exact f32 samples, including the shared edges of tiles.
/// Never bilinearly smooth a height. region::height owns triangle selection.
pub(super) fn height(seed: u64, x: f32, z: f32) -> Option<f32> {
    let (u, v) = grid(x, z)?;
    if x % STEP != 0. || z % STEP != 0. {
        return None;
    }
    let offset = (v as usize * WIDTH + u as usize) * CELL;
    Some(f32::from_le_bytes(
        survey(seed)[offset..offset + 4].try_into().unwrap(),
    ))
}

/// Bilinear soil observations across the whole island, including its shores.
pub fn island_soil(seed: u64, x: f32, z: f32) -> Option<Soil> {
    let (u, v) = grid(x, z)?;
    let page = survey(seed);
    let i = (u as usize).min(WIDTH - 2);
    let j = (v as usize).min(ROWS - 2);
    let lerp = |a: f32, b: f32, t: f32| a + (b - a) * t;
    let channel = |k| {
        let row = |r: usize| {
            let offset = (r * WIDTH + i) * CELL + k;
            lerp(
                page[offset] as f32,
                page[offset + CELL] as f32,
                u - i as f32,
            )
        };
        lerp(row(j), row(j + 1), v - j as f32) / 255.
    };
    Some(Soil {
        damp: channel(4),
        runoff: channel(5),
    })
}

/// Preserve the extent and climate transition of the mill survey for
/// consumers switching to their own bank measurements outside the valley.
pub fn sample(seed: u64, x: f32, z: f32) -> Option<Soil> {
    let edge = (192. - x.abs()).min(z - SOUTH).min(96. - z);
    if edge < 0. {
        return None;
    }
    let mut soil = island_soil(seed, x, z)?;
    if edge < 16. {
        let cover = edge / 16.;
        let climate = crate::country::moisture(seed % PAGES as u64, x, z);
        soil.damp = climate + (soil.damp - climate) * cover;
        soil.runoff *= cover;
    }
    Some(soil)
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn release_preserves_the_server_surface_and_borders() {
        for seed in 0..PAGES as u64 {
            for (x, z) in [
                (WEST, SOUTH),
                (EAST, NORTH),
                (294., -100.),
                (16., -218.),
                (0., -38.),
                (-22., -280.),
            ] {
                assert_eq!(
                    height(seed, x, z).unwrap().to_bits(),
                    crate::region::source_sample(seed, x, z).to_bits()
                );
                let s = island_soil(seed, x, z).unwrap();
                assert!((0. ..=1.).contains(&s.damp) && (0. ..=1.).contains(&s.runoff));
            }
            assert_eq!(sample(seed, 192., 0.).unwrap().runoff, 0.);
            for (x, z) in [(191., -46.), (-192., 18.), (24., -448.), (9., 87.)] {
                let base = sample(seed, x, z).unwrap();
                let alias = sample(seed + PAGES as u64, x, z).unwrap();
                assert_eq!((alias.damp, alias.runoff), (base.damp, base.runoff));
            }
        }
        assert_eq!(height(8, 0., 0.), height(40, 0., 0.));
        assert!(height(7, 0.1, 0.).is_none());
        assert!(sample(7, 192.5, 0.).is_none());
        assert!(island_soil(7, 192.5, 0.).is_some());
        assert!(island_soil(7, EAST + 0.5, 0.).is_none());
        let mut data = BUNDLED[8..BUNDLED.len() - 32].to_vec();
        data[12] ^= 1;
        assert!(compatible(&data));
        data[8] ^= 1;
        assert!(!compatible(&data));
    }

    #[test]
    fn the_exterior_has_no_procedural_fallback_or_open_seam() {
        use crate::{country::SEABED, harbor, p, region, terrain};
        for seed in 0..PAGES as u64 {
            let site = crate::inlet::site(seed);
            let half = crate::inlet::HALF;
            for (sw, ne) in [
                (site.origin - half, site.origin + half),
                (
                    p(-terrain::BANK, region::WALL_START),
                    p(terrain::BANK, terrain::NORTH),
                ),
            ] {
                let check = |x, z| {
                    let coarse =
                        terrain::interpolate(x, z, STEP, |a, b| region::sample(seed, a, b));
                    assert!(
                        (coarse - region::height(seed, x, z)).abs() < 1e-5,
                        "{seed} ({x}, {z})"
                    );
                };
                for i in 0..=((ne.z - sw.z) / terrain::SPACING) as usize {
                    for x in [sw.x, ne.x] {
                        check(x, sw.z + i as f32 * terrain::SPACING);
                    }
                }
                for i in 0..=((ne.x - sw.x) / terrain::SPACING) as usize {
                    for z in [sw.z, ne.z] {
                        check(sw.x + i as f32 * terrain::SPACING, z);
                    }
                }
            }
            for q in [
                p(WEST - 1., 0.),
                p(EAST + 1., -119.),
                p(43., SOUTH - 2.),
                p(8., NORTH + 4.),
            ] {
                assert_eq!(region::height(seed, q.x, q.z), SEABED);
                assert!(region::offshore(region::key(q)));
                assert_eq!(region::sea_depth(seed, q), harbor::SEA - SEABED);
            }
            assert!(!region::offshore(region::key(harbor::berth(seed))));
            assert!(region::sea_depth(seed, harbor::berth(seed)) >= 1.5);
            assert_eq!(region::sea_depth(seed, site.landing), 0.);
            // Fractional root positions, including both diagonals, the old
            // pack boundary, a shore and the far side of the yard. Stay clear
            // of the independently excavated pond in this source comparison.
            for q in [
                site.origin + p(-23.5, -half.z - 2.75),
                site.origin + p(12.32, -half.z + 0.65),
                site.origin + p(half.x + 0.33, -11.6),
                p(-191.95, -202.2),
                p(-192.05, -202.2),
                p(331.3, -215.6),
                p(14.3, 56.1),
            ] {
                let expected = region::source_sample(seed, q.x, q.z);
                assert_eq!(region::height(seed, q.x, q.z), expected);
                assert_eq!(region::sample(seed, q.x, q.z), expected);
            }
        }
    }
}
