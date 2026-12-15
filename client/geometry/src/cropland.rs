//! Shared upload format. Each plant, patch of water and reflection is a
//! fitted copy of an indexed mesh. All coordinates already face Bevy -Z.
use crate::Paint;
use bincode::Options;
use serde::{Deserialize, Serialize};
use wire::worlds;

pub const MAGIC: &[u8; 8] = b"MILLf002";
pub const LIMIT: usize = 4_000_000;
pub const STATIC: usize = 60_000;
pub const HARVEST: usize = 486;

#[derive(Serialize, Deserialize)]
pub struct Vertex {
    pub point: [f32; 3],
    pub normal: [f32; 3],
    pub color: [f32; 4],
}

#[derive(Default, Serialize, Deserialize)]
pub struct Model {
    pub vertices: Vec<Vertex>,
    pub indices: Vec<u8>,
}

#[derive(Clone, Copy, Serialize, Deserialize)]
pub struct Fit {
    pub model: u16,
    pub at: [f32; 3],
    /// Local X in the world XZ plane. Its length is the horizontal scale.
    pub right: [f32; 2],
    pub height: f32,
    pub dye: [u8; 3],
}

impl Model {
    pub fn valid(&self) -> bool {
        (3..=256).contains(&self.vertices.len())
            && !self.indices.is_empty()
            && self.indices.len().is_multiple_of(3)
            && self.indices.len() <= self.vertices.len() * 6
            && self
                .indices
                .iter()
                .all(|&i| (i as usize) < self.vertices.len())
            && self.vertices.iter().all(|v| {
                v.point.iter().all(|x| x.abs() <= 3.)
                    && v.normal.iter().all(|x| x.abs() <= 1.)
                    && v.color.iter().all(|x| (0. ..=1.).contains(x))
            })
    }
}

/// The compiler encloses the complete sweep of the flexible tips. Each
/// group has its own bounds even when the field and pond are far apart.
#[derive(Serialize, Deserialize)]
pub struct Stand {
    pub low: [f32; 3],
    pub high: [f32; 3],
    pub plots: Vec<Fit>,
}

pub struct Patch {
    pub low: [f32; 3],
    pub high: [f32; 3],
    pub mesh: Paint,
}

pub fn assemble(kit: &[Model], plots: &[Fit], budget: usize) -> Option<Paint> {
    let (mut vertices, mut indices) = (0, 0);
    for fit in plots {
        let model = kit.get(fit.model as usize)?;
        vertices += model.vertices.len();
        indices += model.indices.len();
        if vertices > budget {
            return None;
        }
    }
    let mut mesh = Paint {
        points: Vec::with_capacity(vertices),
        colors: Vec::with_capacity(vertices),
        normals: Vec::with_capacity(vertices),
        indices: Vec::with_capacity(indices),
        ..Paint::default()
    };
    for fit in plots {
        let [x, y, z] = fit.at;
        let [dx, dz] = fit.right;
        let width = (dx * dx + dz * dz).sqrt();
        if !fit.at.iter().all(|a| a.is_finite())
            || !(0.05..=3.).contains(&width)
            || !(0.05..=3.).contains(&fit.height)
        {
            return None;
        }
        let (c, s) = (dx / width, dz / width);
        let [red, green, blue] = fit.dye.map(|x| x as f32 / 200.);
        let model = &kit[fit.model as usize];
        let base = mesh.points.len() as u32;
        for v in &model.vertices {
            let [u, h, w] = v.point;
            mesh.points
                .push([x + dx * u - dz * w, y + fit.height * h, z + dz * u + dx * w]);
            // The kit carries softened foliage normals, rotated like the shoot.
            let [a, up, b] = v.normal;
            mesh.normals.push([c * a - s * b, up, s * a + c * b]);
            let [r, g, b, wind] = v.color;
            mesh.colors.push([r * red, g * green, b * blue, wind]);
        }
        mesh.indices
            .extend(model.indices.iter().map(|&i| base + u32::from(i)));
    }
    Some(mesh)
}

fn block<'a>(data: &mut &'a [u8]) -> Option<&'a [u8]> {
    let n = u32::from_le_bytes(data.split_off(..4)?.try_into().ok()?) as usize;
    data.split_off(..n)
}

/// Only the selected world allocates meshes. The fourth stand can be harvested.
pub fn read(mut data: &[u8], seed: u64) -> Option<([Patch; 3], Patch)> {
    worlds::try_slot(seed).ok()?;
    let decode = || {
        bincode::options()
            .with_fixint_encoding()
            .with_limit(LIMIT as u64)
    };
    let kit: Vec<Model> = decode().deserialize(block(&mut data)?).ok()?;
    if !kit.iter().all(Model::valid) {
        return None;
    }
    let mut selected = None;
    for &id in worlds::installed() {
        if data.split_off(..8)? != id.to_le_bytes() {
            return None;
        }
        let page = block(&mut data)?;
        if id == seed {
            selected = Some(page);
        }
    }
    if !data.is_empty() {
        return None;
    }
    let draw = |Stand { low, high, plots }: Stand, remaining: &mut usize| {
        if plots.is_empty()
            || (0..3).any(|i| !low[i].is_finite() || !high[i].is_finite() || low[i] >= high[i])
        {
            return None;
        }
        let mesh = assemble(&kit, &plots, *remaining)?;
        *remaining -= mesh.points.len();
        Some(Patch { low, high, mesh })
    };
    let [west, east, pond, harvest]: [Stand; 4] = decode().deserialize(selected?).ok()?;
    let mut left = STATIC;
    let mut sheaf = HARVEST;
    Some((
        [
            draw(west, &mut left)?,
            draw(east, &mut left)?,
            draw(pond, &mut left)?,
        ],
        draw(harvest, &mut sheaf)?,
    ))
}
