//! Pre-settlement island, seafloor, water and habitats. The selected
//! addresses and compass are metadata. Humans have moved no terrain here.
use crate::{P, harbor::SEA, p, valley::PAGES};
use std::sync::OnceLock;

mod format;
pub use format::{
    EAST, Frame, HALF, MILL_HALF, MILL_OFFSET, NORTH, SOUTH, STEP, Site, Soil, WEST, inside,
};
use format::{FORMAT, PAGE, Page, Triangle};

static BUNDLED: &[u8] = include_bytes!("../../content/current/inlet.pack");

fn page(seed: u64) -> Page<'static> {
    static BANK: OnceLock<Vec<(u64, Page<'static>)>> = OnceLock::new();
    let pages = BANK.get_or_init(|| {
        let data = crate::content::read("inlet", BUNDLED, FORMAT, PAGE * PAGES + 40)
            .unwrap_or_else(|e| panic!("{e}"));
        let body = &BUNDLED[8..BUNDLED.len() - 32];
        assert!(
            data.len() == PAGES * PAGE && data.as_ref() == body,
            "Incompatible inlet survey. Select the release for this server."
        );
        let mut pages: Vec<_> = body
            .chunks_exact(PAGE)
            .map(|page| {
                (
                    u64::from_le_bytes(page[..8].try_into().unwrap()),
                    Page(page),
                )
            })
            .collect();
        pages.sort_unstable_by_key(|p| p.0);
        assert!(
            pages.windows(2).all(|w| w[0].0 != w[1].0),
            "duplicate island"
        );
        pages
    });
    let slot = pages
        .binary_search_by_key(&seed, |p| p.0)
        .unwrap_or_else(|_| panic!("No compiled inlet survey for island {seed}"));
    pages[slot].1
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
        for i in 0..PAGES as u64 {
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
