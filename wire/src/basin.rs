//! Two-metre survey shared by Rapier, surface pigment, plants and contact audio.
//! The bundled authority fixes the collision surface. A compatible external
//! release can vary the history of the soil without moving anyone's feet.
use std::{borrow::Cow, sync::OnceLock};

use crate::valley::PAGES;
const WIDTH: usize = 193;
const ROWS: usize = 273;
const CELL: usize = 6;
const PAGE: usize = 8 + WIDTH * ROWS * CELL;
// One address across codegen units. Inlining the byte slice as a const can
// embed a second complete copy of the survey in the browser module.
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

fn survey(seed: u64) -> Option<&'static [u8]> {
    static BANK: OnceLock<Cow<'static, [u8]>> = OnceLock::new();
    let data = BANK.get_or_init(|| {
        let data = crate::content::read("basin", BUNDLED, b"MILLb002", 40 + PAGES * PAGE)
            .unwrap_or_else(|e| panic!("{e}"));
        assert!(
            data.len() == PAGES * PAGE && (matches!(data, Cow::Borrowed(_)) || compatible(&data)),
            "Incompatible survey. Select the basin release for this server."
        );
        data
    });
    let index = (seed % PAGES as u64) as usize;
    let page = &data[index * PAGE..][..PAGE];
    assert_eq!(page[..8], (index as u64).to_le_bytes());
    Some(&page[8..])
}

fn grid(x: f32, z: f32) -> Option<(f32, f32)> {
    if (-192. ..=192.).contains(&x) && (-448. ..=96.).contains(&z) {
        Some(((x + 192.) * 0.5, (z + 448.) * 0.5))
    } else {
        None
    }
}

/// Collision needs the exact f32 samples, including the shared edges of tiles.
/// Never bilinearly smooth a height. region::height owns triangle selection.
pub(super) fn height(seed: u64, x: f32, z: f32) -> Option<f32> {
    let (u, v) = grid(x, z)?;
    if x % 2. != 0. || z % 2. != 0. {
        return None;
    }
    let offset = (v as usize * WIDTH + u as usize) * CELL;
    Some(f32::from_le_bytes(
        survey(seed)?[offset..offset + 4].try_into().unwrap(),
    ))
}

pub fn sample(seed: u64, x: f32, z: f32) -> Option<Soil> {
    // Blend against the same climate page as the surrounding unsurveyed ground.
    let seed = seed % PAGES as u64;
    let (u, v) = grid(x, z)?;
    let page = survey(seed)?;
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
    let mut damp = channel(4);
    let mut runoff = channel(5);
    let edge = (192. - x.abs()).min(z + 448.).min(96. - z);
    if edge < 16. {
        let cover = edge / 16.;
        damp = lerp(crate::country::moisture(seed, x, z), damp, cover);
        runoff *= cover;
    }
    Some(Soil { damp, runoff })
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn release_preserves_the_server_surface_and_borders() {
        for seed in 0..PAGES as u64 {
            for (x, z) in [
                (-192., -448.),
                (192., 96.),
                (16., -218.),
                (0., -38.),
                (-22., -280.),
            ] {
                assert_eq!(
                    height(seed, x, z).unwrap().to_bits(),
                    crate::region::source_sample(seed, x, z).to_bits()
                );
                let s = sample(seed, x, z).unwrap();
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
        let mut data = BUNDLED[8..BUNDLED.len() - 32].to_vec();
        data[12] ^= 1;
        assert!(compatible(&data));
        data[8] ^= 1;
        assert!(!compatible(&data));
    }
}
