//! Surveyed masonry. The wall order is the order of the collision survey.
//! Both levels of detail share an exact skirt, soil line and quarry tint.
use bincode::Options;
use serde::{Deserialize, Serialize};
use wire::{Block, P, p, valley, worlds};

pub mod arches;
pub mod climbers;

pub const MAGIC: &[u8; 8] = b"MILLD202";
pub const LIMIT: usize = 8_000_000;
pub const COPING: f32 = 0.52;

#[derive(Clone, Copy, Debug, Serialize, Deserialize, PartialEq)]
pub struct Flank {
    /// Bearing points in metres, left, midspan, right.
    pub grade: [f32; 3],
    /// Colour multipliers in 1/128 of the quarry swatch.
    pub cuts: [u8; 3],
    pub foot: [u8; 3],
    pub cap: [u8; 3],
    pub seep: u8,
}

#[derive(Clone, Copy, Debug, Serialize, Deserialize, PartialEq)]
pub struct Fit {
    pub foot: f32,
    pub sides: [Flank; 2],
    pub treatment: u8,
    pub growth: u8,
}

pub fn axes(r: &Block) -> (P, P, f32) {
    if r.half.x >= r.half.z {
        (p(r.half.x, 0.), p(0., 1.), r.half.z)
    } else {
        (p(0., -r.half.z), p(1., 0.), r.half.x)
    }
}

pub fn table() -> usize {
    (worlds::installed().len() + 1) * 4
}

#[derive(Debug, PartialEq, Serialize, Deserialize)]
pub struct Page {
    pub seed: u64,
    pub courses: Vec<Fit>,
    pub arches: Vec<arches::Rib>,
}

pub fn read(data: &[u8], seed: u64) -> Result<Page, &'static str> {
    let at = |i: usize| {
        let word = data
            .get(i * 4..i * 4 + 4)
            .ok_or("short bedding directory")?;
        Ok::<_, &'static str>(u32::from_le_bytes(word.try_into().unwrap()) as usize)
    };
    let i = worlds::slot(seed);
    let a = at(i)?;
    let b = at(i + 1)?;
    if a < table() || b <= a || b > data.len() {
        return Err("bad bedding range");
    }
    let page: Page = bincode::DefaultOptions::new()
        .with_fixint_encoding()
        .with_limit(LIMIT as u64)
        .deserialize(&data[a..b])
        .map_err(|_| "bad bedding record")?;
    if seed != page.seed
        || page.courses.len() != valley::walls(seed).len()
        || page.arches.len() > valley::grid::BAYS
        || page.arches.iter().any(|rib| !rib.valid(seed))
        || page
            .courses
            .iter()
            .any(|v| v.treatment >= 128 || !v.foot.is_finite())
    {
        return Err("bedding does not match the installed walls");
    }
    Ok(page)
}

// A wall seated at either end of the lintel. Return its signed centre and
// half-depth along the road. Keep foliage out of the sliding guides.
pub fn abutment(g: &valley::Portal, r: &Block) -> Option<(f32, f32)> {
    let (along, side) = g.offset(r.center);
    let (w, d) = if g.outward.x == 0. {
        (r.half.x, r.half.z)
    } else {
        (r.half.z, r.half.x)
    };
    ((side - g.half_width).abs() <= w + 0.02 && along.abs() <= d + 0.02).then_some((along, d))
}

// MILLa001. Local signed length, signed mm from flank (+500 bias), height
// fraction, mm above bed, sRGB. Faces name an axis, trapped moisture,
// abrasion, threshold for growth and their corners (third repeated for tris).
pub type Corner = (i16, i16, u8, i16, [u8; 3]);
pub type Face = (i8, u8, u8, u8, [Corner; 4]);
pub type Treatment = (Vec<Face>, Vec<Face>);
pub const ASHLAR_LIMIT: usize = 800_000;

pub fn decode_ashlar(bytes: &[u8]) -> Result<Vec<Treatment>, String> {
    let bank: Vec<Treatment> = bincode::DefaultOptions::new()
        .with_fixint_encoding()
        .with_limit(ASHLAR_LIMIT as u64)
        .reject_trailing_bytes()
        .deserialize(bytes)
        .map_err(|e| e.to_string())?;
    let valid = |(axis, _, _, ivy, corners): &Face| {
        matches!(axis, -3 | -1 | 1 | 2 | 3)
            && corners.iter().all(|&(x, z, y, rise, _)| {
                x != i16::MIN
                    && (200..=630).contains(&z.unsigned_abs())
                    && (*ivy > 0 || z.unsigned_abs() <= 500)
                    && (0..=520).contains(&rise)
                    && (y == 255 || rise == 0)
            })
    };
    if bank.len() != 128
        || !bank.iter().all(|(near, far)| {
            (1..=140).contains(&near.len())
                && far.len() == 14
                && far.iter().all(|f| f.3 == 0)
                && ivy_side(near).is_some()
                && near.iter().chain(far).all(valid)
        })
    {
        return Err("invalid ashlar treatment".into());
    }
    Ok(bank)
}

/// The shoot hangs from a single joint on one of the two exposed faces.
/// Reject a malformed treatment rather than guessing which bank feeds it.
pub fn ivy_side(near: &[Face]) -> Option<usize> {
    let mut ivy = near.iter().filter(|f| f.3 != 0);
    let first = ivy.next()?;
    let axis = first.0;
    (axis.unsigned_abs() == 3 && ivy.all(|f| f.0 == axis)).then_some(usize::from(axis > 0))
}
