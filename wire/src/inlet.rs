//! Pre-settlement island, seafloor, water and habitats. The selected
//! addresses and compass are metadata. Humans have moved no terrain here.
use crate::{P, harbor::SEA, p, valley::PAGES};
use std::sync::OnceLock;

pub mod format;
pub use format::{
    EAST, Frame, HALF, MILL_HALF, MILL_OFFSET, NORTH, SOUTH, STEP, Site, Soil, WEST, inside,
};
use format::{FORMAT, PAGE, Page, Triangle};

pub(crate) static BUNDLED: &[u8] = include_bytes!("../../content/current/inlet.pack");

fn page(seed: u64) -> Page<'static> {
    static BANK: OnceLock<Vec<Page<'static>>> = OnceLock::new();
    let pages = BANK.get_or_init(|| {
        let data = crate::content::read("inlet", BUNDLED, FORMAT, PAGE * PAGES + 40)
            .unwrap_or_else(|e| panic!("{e}"));
        let body = &BUNDLED[8..BUNDLED.len() - 32];
        assert!(
            data.len() == PAGES * PAGE && data.as_ref() == body,
            "Incompatible inlet survey. Select the release for this server."
        );
        body.chunks_exact(PAGE)
            .enumerate()
            .map(|(slot, bytes)| {
                assert_eq!(
                    u64::from_le_bytes(bytes[..8].try_into().unwrap()),
                    crate::worlds::id(slot),
                    "inlet catalogue mismatch"
                );
                Page(bytes)
            })
            .collect()
    });
    pages[crate::worlds::slot(seed)]
}

pub fn frame(seed: u64) -> Frame {
    page(seed).frame()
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
        for &i in crate::worlds::installed() {
            let s = site(i);
            let f = frame(i);
            assert!((f.north.len() - 1.).abs() < 0.00001);
            assert!(f.game(f.geographic(s.landing)).dist(s.landing) < 0.0002);
            assert!(water(i, s.landing).is_none());
            assert!(water(i, s.wheel).is_some());
            assert!(flow(i, s.wheel).unwrap().z < 0.);
            assert!(water(i, s.bridge).is_some());
            for q in [s.market, s.well, s.exit, s.beacon] {
                assert!(height(i, q).unwrap() > crate::harbor::SEA);
                assert!(water(i, q).is_none());
                assert!((0.0..=1.0).contains(&soil(i, q).moisture));
            }
        }
    }
}
