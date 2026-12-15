//! Land use belongs to a valley page. The height correction is applied to
//! two-metre survey vertices before the renderer and Rapier triangulate them.
use crate::{P, p, valley::PAGES};
use std::sync::OnceLock;

pub const FIELD_HALF: P = p(34., 20.);
pub const BANK_SIDE: usize = 45;
pub const MASK_SIDE: usize = 37;
const MASK: usize = MASK_SIDE * MASK_SIDE;
const PAGE: usize = 40 + 2 * MASK + 3 * BANK_SIDE * BANK_SIDE;
const BUNDLED: &[u8] = include_bytes!("../../content/current/haven.pack");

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
    static SITES: OnceLock<[Site; PAGES]> = OnceLock::new();
    &SITES.get_or_init(|| {
        let data = crate::content::read("haven", BUNDLED, b"MILLn001", 40 + PAGES * PAGE)
            .expect("validate Haven bank");
        assert!(
            data.len() == PAGES * PAGE && data.as_ref() == &BUNDLED[8..BUNDLED.len() - 32],
            "Haven collision release differs from the connected build"
        );
        std::array::from_fn(|i| {
            let row = &BUNDLED[8 + i * PAGE..][..PAGE];
            Site::decode(row)
        })
    })[(seed % PAGES as u64) as usize]
}

// Edge samples are zero. Linear interpolation softens the eight-metre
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
        assert_eq!(row.len(), PAGE);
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
        if delta.x.abs().max(delta.z.abs()) >= 44. {
            return original;
        }
        original
            + sample(delta, BANK_SIDE, 2., |i| {
                i16::from_le_bytes([self.bank[3 * i], self.bank[3 * i + 1]]) as f32 * 0.001
            })
    }
    pub fn wet(&self, q: P) -> f32 {
        sample(q - self.pond, BANK_SIDE, 2., |i| {
            self.bank[3 * i + 2] as f32
        }) / 255.
    }
    pub fn forest(&self, q: P) -> f32 {
        sample(q - self.forest, MASK_SIDE, 8., |i| self.woods[i] as f32) / 255.
    }
    pub fn plain(&self, q: P) -> f32 {
        sample(q - self.plain, MASK_SIDE, 8., |i| self.grass[i] as f32) / 255.
    }
    pub fn field(&self, q: P) -> bool {
        let d = q - self.farm;
        d.x.abs() <= FIELD_HALF.x && d.z.abs() <= FIELD_HALF.z
    }
}
