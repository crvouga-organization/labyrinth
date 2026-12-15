//! Immutable southern survey. No settlement has yet moved any earth.
//! A page fixes both the pre-human terrain and the addresses it can support.
use crate::{P, p, valley::PAGES};
use std::sync::OnceLock;

mod format;
pub use format::{
    EAST, HALF, MILL_HALF, MILL_OFFSET, NORTH, SOUTH, STEP, Site, Soil, WEST, inside,
};
use format::{FORMAT, PAGE, Page, Triangle};

static BUNDLED: &[u8] = include_bytes!("../../content/current/inlet.pack");

fn page(seed: u64) -> Page<'static> {
    static BANK: OnceLock<&[u8]> = OnceLock::new();
    let data = BANK.get_or_init(|| {
        let data = crate::content::read("inlet", BUNDLED, FORMAT, PAGE * PAGES + 40)
            .unwrap_or_else(|e| panic!("{e}"));
        assert!(
            data.len() == PAGES * PAGE
                && data
                    .as_chunks::<PAGE>()
                    .0
                    .iter()
                    .enumerate()
                    .all(|(i, page)| page[..8] == (i as u64).to_le_bytes())
                && data.as_ref() == &BUNDLED[8..BUNDLED.len() - 32],
            "Incompatible inlet survey. Select the release for this server."
        );
        &BUNDLED[8..BUNDLED.len() - 32]
    });
    let start = (seed % PAGES as u64) as usize * PAGE;
    Page(&data[start..start + PAGE])
}

pub fn site(seed: u64) -> Site {
    page(seed).site()
}

/// Natural ground in metres, including the seabed. None outside the survey.
pub fn height(seed: u64, q: P) -> Option<f32> {
    let tri = Triangle::at(q)?;
    Some(page(seed).ground(tri))
}

/// River stage in metres, extended under the banks for clipping surface meshes.
pub fn stage(seed: u64, q: P) -> Option<f32> {
    let tri = Triangle::at(q)?;
    page(seed).stage(tri)
}

/// River surface only over the wetted bed. The sea has its own datum.
pub fn water(seed: u64, q: P) -> Option<f32> {
    let tri = Triangle::at(q)?;
    page(seed).water(tri)
}

/// Horizontal river velocity in metres per second.
pub fn flow(seed: u64, q: P) -> Option<P> {
    let tri = Triangle::at(q)?;
    page(seed).flow(tri)
}

/// Fractions in [0,1]. Outside the survey all channels are zero.
pub fn soil(seed: u64, q: P) -> Soil {
    Triangle::at(q).map_or_else(Soil::default, |tri| page(seed).soil(tri))
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn every_world_uses_one_compatible_survey() {
        assert!(height(0, p(EAST + 0.001, NORTH)).is_none());
        assert!(stage(0, p(0., f32::NAN)).is_none());
        for i in 0..PAGES as u64 {
            let s = site(i);
            assert_eq!(s, site(i + PAGES as u64));
            assert!(water(i, s.landing).is_none());
            assert!(water(i, s.wheel).is_some());
            assert!(flow(i, s.wheel).unwrap().z < 0.);
            assert!(water(i, s.bridge).is_some());
            for q in [s.market, s.well, s.exit, s.beacon] {
                assert!(height(i, q).unwrap() > crate::harbor::SEA);
                assert!(water(i, q).is_none());
                assert_eq!(soil(i, q), soil(i + PAGES as u64, q));
            }
        }
    }
}
