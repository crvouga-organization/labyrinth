//! On disk, each water vertex needs just two integral metre coordinates,
//! the local shoaling factor and the resolved swell amplitude. Sea level
//! and the rest normal are identical for every point on every page.
use crate::Paint;
use wire::{basin, harbor::SEA, valley::PAGES};

pub const MAGIC: &[u8; 8] = b"MILLq004";
pub const LIMIT: usize = 8_000_000;
pub const EXTENT: i16 = 4096;
pub const VERTICES: usize = 18_000;

#[derive(Default, serde::Serialize, serde::Deserialize)]
pub struct Tide {
    pub vertices: Vec<(i16, i16, u8, u8)>,
    /// Each strip follows the previous row and stores the next row's
    /// length plus one bit per face selecting which endpoint advances.
    pub strips: Vec<(u16, Vec<u8>)>,
    /// Sorted two-metre basin vertex index and sRGB. The fine port
    /// terrain has its own, common half-metre survey.
    pub shingle: Vec<(u32, u32)>,
}

impl Tide {
    pub fn index_buffer(&self) -> Option<Vec<u32>> {
        let n = self.vertices.len();
        if !((4..=VERTICES).contains(&n)
            && self.vertices.iter().all(|&(x, z, _, _)| {
                (-EXTENT..=EXTENT).contains(&x) && (-EXTENT..=EXTENT).contains(&z)
            })
            && self.shingle.windows(2).all(|p| p[0].0 < p[1].0)
            && self.shingle.iter().all(|&(i, c)| {
                (i as usize) < basin::WIDTH * basin::ROWS && (1..=0xffffff).contains(&c)
            }))
        {
            return None;
        }
        let mut indices = Vec::with_capacity(6 * n);
        let (mut south, mut north) = (0, 2);
        for &(length, ref bits) in &self.strips {
            let end = north + usize::from(length);
            let count = end - south - 2;
            if length < 2 || end > n || bits.len() != count.div_ceil(8) {
                return None;
            }
            let (mut a, mut b) = (south as u32, north as u32);
            for i in 0..count {
                let advance_south = bits[i / 8] & (1 << (i % 8)) != 0;
                indices.extend([a, if advance_south { a + 1 } else { b + 1 }, b]);
                if advance_south { a += 1 } else { b += 1 }
            }
            if a as usize + 1 != north || b as usize + 1 != end {
                return None;
            }
            (south, north) = (north, end);
        }
        (north == n).then_some(indices)
    }

    pub fn paint(&self) -> Option<Paint> {
        let mut mesh = Paint {
            indices: self.index_buffer()?,
            ..Paint::default()
        };
        mesh.points.reserve(self.vertices.len());
        mesh.colors.reserve(self.vertices.len());
        for &(x, z, shoal, amplitude) in &self.vertices {
            mesh.points.push([x as f32, SEA, -(z as f32)]);
            mesh.colors
                .push([shoal as f32 / 255., amplitude as f32 / 255., 0., 2.]);
        }
        mesh.normals.resize(self.vertices.len(), [0., 1., 0.]);
        Some(mesh)
    }
}

/// Skip the other pages without allocating or uploading their geometry.
pub fn select(mut bank: &[u8], seed: u64) -> Option<&[u8]> {
    let mut page = None;
    for i in 0..PAGES {
        let (size, rest) = bank.split_first_chunk::<4>()?;
        let (data, tail) = rest.split_at_checked(u32::from_le_bytes(*size) as usize)?;
        if data.is_empty() {
            return None;
        }
        if i == (seed % PAGES as u64) as usize {
            page = Some(data);
        }
        bank = tail;
    }
    page.filter(|_| bank.is_empty())
}
