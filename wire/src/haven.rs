//! Land use belongs to a surveyed watershed. The height correction is applied to
//! two-metre survey vertices before the renderer and Rapier triangulate them.
use crate::{P, p, worlds};
use std::sync::OnceLock;
#[doc(hidden)]
pub mod format;
pub use format::{BANK_SIDE, MASK_SIDE};
use format::{BANK_STEP, MASK, MASK_STEP, ROW};

pub const FIELD_HALF: P = p(34., 20.);
pub(crate) static BUNDLED: &[u8] = include_bytes!("../../content/current/haven.pack");

pub struct Site {
    pub pond: P,
    pub water_y: f32,
    pub radius: f32,
    pub forest: P,
    pub plain: P,
    pub farm: P,
    woods: &'static [u8],
    grass: &'static [u8],
    bank: &'static [u8],
}

pub fn site(seed: u64) -> &'static Site {
    static SITES: OnceLock<[Site; worlds::COUNT]> = OnceLock::new();
    &SITES.get_or_init(|| {
        let data = crate::content::read("haven", BUNDLED, format::MAGIC, format::LIMIT)
            .expect("validate Haven bank");
        assert!(
            data.len() == 8 + worlds::COUNT * ROW
                && data[..8] == format::header(worlds::COUNT)
                && data.as_ref() == &BUNDLED[8..BUNDLED.len() - 32],
            "Haven collision release differs from the connected build"
        );
        std::array::from_fn(|i| {
            let row = &BUNDLED[16 + i * ROW..][..ROW];
            assert_eq!(
                row[..8],
                worlds::id(i).to_le_bytes(),
                "incompatible habitat identity"
            );
            Site::decode(&row[8..])
        })
    })[worlds::slot(seed)]
}

// Edge samples are zero. Linear interpolation softens the four-metre
// habitat margins. Collision always consumes exact two-metre vertices.
fn sample(q: P, side: usize, step: f32, read: impl Fn(usize) -> f32) -> f32 {
    let half = (side / 2) as f32 * step;
    if q.x.abs().max(q.z.abs()) >= half {
        return 0.;
    }
    let x = (q.x + half) / step;
    let z = (q.z + half) / step;
    let i = (x as usize).min(side - 2);
    let j = (z as usize).min(side - 2);
    let k = j * side + i;
    if x == i as f32 && z == j as f32 {
        return read(k);
    }
    let row = |n| read(n) * (1. - (x - i as f32)) + read(n + 1) * (x - i as f32);
    row(k) * (1. - (z - j as f32)) + row(k + side) * (z - j as f32)
}

impl Site {
    /// Unpack a single page, also used by offline consumers of the same survey.
    pub fn decode(row: &'static [u8]) -> Self {
        assert_eq!(row.len(), ROW - 8);
        let mut words = row[..40].chunks_exact(4);
        let mut next = || f32::from_le_bytes(words.next().unwrap().try_into().unwrap());
        Site {
            pond: p(next(), next()),
            water_y: next(),
            radius: next(),
            forest: p(next(), next()),
            plain: p(next(), next()),
            farm: p(next(), next()),
            woods: &row[40..40 + MASK],
            grass: &row[40 + MASK..40 + 2 * MASK],
            bank: &row[40 + 2 * MASK..],
        }
    }

    pub fn ground(&self, q: P, original: f32) -> f32 {
        let delta = q - self.pond;
        if delta.x.abs().max(delta.z.abs()) >= (BANK_SIDE / 2 * BANK_STEP) as f32 {
            return original;
        }
        original
            + sample(delta, BANK_SIDE, BANK_STEP as f32, |i| {
                i16::from_le_bytes([self.bank[3 * i], self.bank[3 * i + 1]]) as f32 * 0.001
            })
    }
    /// Horizontal water plane above the same two-metre cells used by the
    /// pond mesh. The dry rim clips the plane against the bed. Always test
    /// the local floor against this level before applying buoyancy.
    pub fn pond_stage(&self, q: P) -> Option<f32> {
        let step = BANK_STEP as f32;
        let corner = p((q.x / step).floor(), (q.z / step).floor()) * step;
        (corner.dist(self.pond) <= self.radius * 1.30).then_some(self.water_y)
    }

    /// Saturation continues several metres past the water's edge.
    pub fn wet(&self, q: P) -> f32 {
        sample(q - self.pond, BANK_SIDE, BANK_STEP as f32, |i| {
            self.bank[3 * i + 2] as f32
        }) / 255.
    }
    pub fn forest(&self, q: P) -> f32 {
        sample(q - self.forest, MASK_SIDE, MASK_STEP as f32, |i| {
            self.woods[i] as f32
        }) / 255.
    }
    pub fn plain(&self, q: P) -> f32 {
        sample(q - self.plain, MASK_SIDE, MASK_STEP as f32, |i| {
            self.grass[i] as f32
        }) / 255.
    }
    pub fn field(&self, q: P) -> bool {
        let d = q - self.farm;
        d.x.abs() <= FIELD_HALF.x && d.z.abs() <= FIELD_HALF.z
    }
}
