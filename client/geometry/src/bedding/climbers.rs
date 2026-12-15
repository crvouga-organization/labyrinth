//! One climbing plant grows against one surveyed flank. Coordinates are
//! relative to the roots. The only motion after baking is leaf flex.
use crate::Paint;
use bincode::Options;
use serde::{Deserialize, Serialize};
use wire::{Block, P, valley, worlds};

pub const MAGIC: &[u8; 8] = b"MILLJ101";
pub const LIMIT: usize = 5_000_000;
pub const FORMS: usize = 6;
pub const KINDS: usize = 3;
pub const NEAR: usize = 1450;
pub const FAR: usize = 180;
pub const GUST: f32 = 0.058;

#[derive(Clone, Copy, Serialize, Deserialize, Debug, PartialEq)]
pub struct Root {
    pub wall: u16,
    pub model: u8,
    pub side: i8,
    /// Millimetres along the run from its centre.
    pub offset: i16,
    pub grade: f32,
    /// Lateral spread and reach in thousandths. Depth stays in metres.
    pub spread: u16,
    pub reach: u16,
}

impl Root {
    /// Match the taper of the actual dressed stone. Local positive Z
    /// points away from the mortar. Return horizontal position and normal.
    pub fn frame(&self, r: &Block) -> (P, P) {
        let (u, n, depth) = super::axes(r);
        let x = self.offset as f32 * 0.001;
        let face = n * self.side as f32;
        let taper = 0.013 * (1. + x / u.len());
        (r.center + u.unit() * x + face * (depth - taper), face)
    }
    pub fn scale(&self) -> [f32; 3] {
        [self.spread as f32 * 0.001, self.reach as f32 * 0.001, 1.]
    }
}

pub type Model = [Paint; 2];

pub fn table() -> usize {
    (worlds::installed().len() + 1) * 4
}

fn offset(data: &[u8], i: usize) -> Result<usize, &'static str> {
    let word = data
        .get(4 * i..4 * i + 4)
        .ok_or("short climber directory")?;
    Ok(u32::from_le_bytes(word.try_into().unwrap()) as usize)
}

fn valid(b: &Paint, budget: usize) -> bool {
    b.len() == b.normals.len()
        && b.len() == b.colors.len()
        && !b.indices.is_empty()
        && b.indices.len().is_multiple_of(3)
        && b.indices.len() <= 3 * budget
        && b.indices.iter().all(|&i| (i as usize) < b.len())
        && b.points.iter().all(|&[x, y, z]| {
            x.abs() < 3.5 && (-0.15..=5.2).contains(&y) && (-0.24..=0.08).contains(&z)
        })
        && b.normals
            .iter()
            .all(|&n| (0.96..=1.04).contains(&glam::Vec3::from(n).length_squared()))
        && b.colors
            .iter()
            .all(|c| c.iter().all(|&v| (0.0..=1.).contains(&v)) && c[3] >= 0.80)
}

pub fn read(data: &[u8], seed: u64) -> Result<(Vec<Model>, Vec<Root>), &'static str> {
    let id = worlds::slot(seed);
    let end = offset(data, 0)?;
    let a = offset(data, id)?;
    let b = offset(data, id + 1)?;
    if end <= table()
        || a < end
        || b <= a
        || b > data.len()
        || offset(data, worlds::installed().len())? != data.len()
    {
        return Err("bad climber range");
    }
    let codec = bincode::DefaultOptions::new()
        .with_fixint_encoding()
        .with_limit(LIMIT as u64);
    let models: Vec<Model> = codec
        .deserialize(&data[table()..end])
        .map_err(|_| "bad climber model")?;
    if models.len() != FORMS * KINDS
        || models
            .iter()
            .any(|[near, far]| !valid(near, NEAR) || !valid(far, FAR))
    {
        return Err("bad climber shape");
    }
    let (address, roots): (u64, Vec<Root>) = codec
        .deserialize(&data[a..b])
        .map_err(|_| "bad climber root")?;
    let walls = valley::walls(seed);
    if address != seed
        || roots.len() > walls.len() * 2
        || roots.iter().any(|root| {
            root.wall as usize >= walls.len()
                || root.model as usize >= models.len()
                || !matches!(root.side, -1 | 1)
                || !root.grade.is_finite()
                || !(320..=1500).contains(&root.spread)
                || !(260..=1900).contains(&root.reach)
                || (root.offset as f32).abs() * 0.001
                    > super::axes(&walls[root.wall as usize]).0.len()
        })
    {
        return Err("climbers do not match the walls");
    }
    Ok((models, roots))
}
