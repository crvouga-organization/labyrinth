//! The workshop and renderer share these data types. Stored mesh arrays
//! face down Bevy -Z. The shared terrain grid remains in survey metres.
use crate::house as reader;
use crate::{Paint, v};
use serde::{Deserialize, Serialize};
use wire::{
    inlet,
    terrain::{
        format::{CELLS, Grid, WIDTH},
        town,
    },
    worlds,
};

pub const MAGIC: &[u8; 8] = b"MILLE003";
pub const LIMIT: usize = 48_000_000;
pub const RIVER: f32 = 12.5;
/// Two centimetre precision over the full surveyed coast, including ±576 m.
pub const RIVER_XZ: f32 = 48.;

#[derive(Serialize, Deserialize)]
pub struct Page {
    pub id: u64,
    pub houses: Vec<House>,
    pub earth: Vec<[u8; 7]>,
    pub shore: Vec<Vertex>,
    pub faces: Vec<u16>,
    pub river: Vec<River>,
    pub stream: Vec<u32>,
}

#[derive(Serialize, Deserialize)]
pub struct River {
    /// X, stage, Z, downstream X and Z velocity (mm/s), depth (mm).
    pub survey: [i16; 6],
    /// Occluded diffuse sky and the mill's mean wake, each in 0..255.
    pub shelter: u8,
    pub wake: u8,
}

/// Fixed local origin. Two millimetres per step in the horizontal plane.
#[derive(Serialize, Deserialize)]
pub struct Vertex {
    pub xyz: [i16; 3],
    pub normal: [i8; 3],
    pub dye: [u8; 4],
    pub material: u8,
    pub contact: u8,
    pub damp: u8,
}

// Survey, occupancy and building function are compiled once. Sharing
// a shell across sites leaves only address-space transforms for upload.
#[derive(Serialize, Deserialize)]
#[serde(remote = "reader::Fit")]
struct FitData {
    center: wire::P,
    out: wire::P,
    right: wire::P,
    width: f32,
    depth: f32,
    sill: f32,
    height: f32,
    foot: f32,
    offset: f32,
    hand: f32,
    bank: [f32; 3],
}

#[derive(Serialize, Deserialize)]
pub struct House {
    #[serde(with = "FitData")]
    pub fit: reader::Fit,
    pub trade: u8,
    pub style: u8,
    pub patina: u8,
    pub damp: u8,
}

pub struct District {
    pub houses: Vec<House>,
    pub soil: Paint,
    pub village: Paint,
    pub water: Paint,
}

fn linear(s: u8) -> f32 {
    let v = s as f32 / 220.;
    v * v
}

fn bounded(faces: &[u32], len: usize) -> bool {
    !faces.is_empty() && faces.len().is_multiple_of(3) && faces.iter().all(|&i| (i as usize) < len)
}

impl Page {
    pub fn assemble(self, indices: Vec<u32>) -> Option<District> {
        if self.earth.len() != CELLS
            || !bounded(&indices, CELLS)
            || self.shore.len() > u16::MAX as usize
            || !bounded(&self.stream, self.river.len())
        {
            return None;
        }
        let seed = self.id;
        let plots = town::plots(seed);
        if self.houses.len() != plots.len()
            || self.houses.iter().zip(plots).any(|(h, lot)| {
                h.trade as usize >= reader::TRADES.len()
                    || h.style as usize >= reader::STYLES
                    || h.fit.center.dist(lot.center) > 0.001
                    || ![
                        h.fit.width,
                        h.fit.depth,
                        h.fit.height,
                        h.fit.sill,
                        h.fit.foot,
                        h.fit.offset,
                        h.fit.hand,
                        h.fit.center.x,
                        h.fit.center.z,
                        h.fit.right.x,
                        h.fit.right.z,
                        h.fit.out.x,
                        h.fit.out.z,
                    ]
                    .into_iter()
                    .chain(h.fit.bank)
                    .all(f32::is_finite)
                    || (h.fit.sill + h.fit.height - lot.top).abs() > 0.001
            })
        {
            return None;
        }
        let origin = inlet::site(seed).origin;
        let grid = Grid(origin);
        let mut soil = Paint {
            indices,
            ..Paint::default()
        };
        soil.points.reserve(CELLS);
        soil.normals.reserve(CELLS);
        soil.colors.reserve(CELLS);
        soil.detail.reserve(CELLS);
        for (i, [r, g, b, x, z, contact, damp]) in self.earth.into_iter().enumerate() {
            let q = grid.point(i);
            let h = town::height(seed, q);
            let slope = v((x as f32 - 128.) / 64., 1., (z as f32 - 128.) / 64.).normalize();
            soil.points.push([q.x, h, -q.z]);
            soil.normals.push(slope.to_array());
            soil.colors.push([linear(r), linear(g), linear(b), 1.]);
            soil.detail
                .push([6. + contact as f32 / 510., damp as f32 / 255.]);
        }
        let mut village = Paint {
            indices: self.faces.into_iter().map(u32::from).collect(),
            ..Paint::default()
        };
        if !bounded(&village.indices, self.shore.len()) {
            return None;
        }
        for a in self.shore {
            let [x, y, z] = a.xyz;
            let [r, g, b, k] = a.dye;
            village.points.push([
                origin.x + x as f32 / 512.,
                y as f32 / 256.,
                -origin.z + z as f32 / 512.,
            ]);
            village.normals.push(a.normal.map(|v| v as f32 / 127.));
            village
                .colors
                .push([linear(r), linear(g), linear(b), k as f32 / 255.]);
            village.detail.push([
                a.material as f32 + a.contact as f32 / 510.,
                a.damp as f32 / 255.,
            ]);
        }
        let mut water = Paint {
            indices: self.stream,
            ..Paint::default()
        };
        for vertex in self.river {
            let [x, y, z, dx, dz, depth] = vertex.survey;
            if depth < 0 || dx.unsigned_abs() >= 4000 {
                return None;
            }
            water
                .points
                .push([x as f32 / RIVER_XZ, y as f32 / 256., -(z as f32) / RIVER_XZ]);
            water.normals.push([0., 1., 0.]);
            // Family 12 uses RGB for physical inputs. Alpha stays rigid.
            water.colors.push([
                depth as f32 / 1000.,
                vertex.shelter as f32 / 255.,
                vertex.wake as f32 / 255.,
                1.,
            ]);
            water
                .detail
                .push([RIVER + dx as f32 / 8000., -(dz as f32) / 1000.]);
        }
        Some(District {
            houses: self.houses,
            soil,
            village,
            water,
        })
    }
}

pub fn read(bytes: &[u8], seed: u64) -> Option<District> {
    use bincode::Options;
    let wanted = worlds::try_slot(seed).ok()?;
    // Shared diagonals are stored once, independently of surface colour.
    let topology = 6 * (WIDTH - 1) * (CELLS / WIDTH - 1);
    let (grid, mut bank) = bytes.split_at_checked(topology * 2)?;
    let mut chosen = None;
    for &id in worlds::installed() {
        let (header, rest) = bank.split_first_chunk::<4>()?;
        let n = u32::from_le_bytes(*header) as usize;
        let (body, rest) = rest.split_at_checked(n)?;
        if n < 8 || body[..8] != id.to_le_bytes() {
            return None;
        }
        if id == worlds::id(wanted) {
            chosen = Some(body);
        }
        bank = rest;
    }
    if !bank.is_empty() {
        return None;
    }
    let content = chosen?;
    let page: Page = bincode::DefaultOptions::new()
        .with_fixint_encoding()
        .with_limit(content.len() as u64)
        .reject_trailing_bytes()
        .deserialize(content)
        .ok()?;
    let triangles = grid
        .chunks_exact(2)
        .map(|w| u16::from_le_bytes([w[0], w[1]]) as u32)
        .collect();
    page.assemble(triangles)
}
