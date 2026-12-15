//! The coarse island, generated town and waterworks share one survey.
//! Both detailed rectangles meet the coarse triangulation at exact vertices.
use crate::{P, basin, country, harbor, inlet, p, terrain};
pub type Tile = (i32, i32);
pub const SIZE: f32 = 32.;
pub const STEP: f32 = 2.;
pub const CELLS: usize = 16;
pub const WALL_START: f32 = -38.;
#[doc(hidden)]
pub mod strata;

pub fn key(q: P) -> Tile {
    ((q.x / SIZE).floor() as i32, (q.z / SIZE).floor() as i32)
}
pub fn corner((i, j): Tile) -> P {
    p(i as f32 * SIZE, j as f32 * SIZE)
}

/// True only for complete tiles on the deep bed.
pub fn offshore(tile: Tile) -> bool {
    let q = corner(tile);
    q.x >= basin::EAST
        || q.x + SIZE <= basin::WEST
        || q.z >= basin::NORTH
        || q.z + SIZE <= basin::SOUTH
}

pub fn sea_depth(seed: u64, q: P) -> f32 {
    (harbor::SEA - height(seed, q.x, q.z)).max(0.)
}

/// Cell centres belong to precisely one of the fine and coarse meshes.
pub fn detailed(seed: u64, x: f32, z: f32) -> bool {
    if z <= inlet::NORTH {
        let r = p(x, z) - inlet::site(seed).origin;
        return r.x.abs() < inlet::HALF.x && r.z.abs() < inlet::HALF.z;
    }
    x.abs() < terrain::BANK && z > WALL_START && z < terrain::NORTH
        || x.abs() < 14. && z > terrain::NORTH && z < 56.
}
pub fn site(seed: u64, x: f32, z: f32) -> bool {
    z <= inlet::NORTH && terrain::town::inside(seed, p(x, z)) || court(x, z)
}
fn court(x: f32, z: f32) -> bool {
    x.abs() <= terrain::BANK && (WALL_START..=terrain::NORTH).contains(&z)
}
fn surface(seed: u64, x: f32, z: f32, vertex: impl Fn(f32, f32) -> f32) -> f32 {
    let q = p(x, z);
    if z <= inlet::NORTH && terrain::town::inside(seed, q) {
        terrain::town::height(seed, q)
    } else if court(x, z) || (x.abs() <= 14. && (terrain::NORTH..=56.).contains(&z)) {
        terrain::ground(x, z)
    } else {
        terrain::interpolate(x, z, STEP, vertex)
    }
}
fn baked(seed: u64, x: f32, z: f32) -> Option<f32> {
    let h = basin::height(seed, x, z)?;
    if x.abs() < 200. {
        return Some(h);
    }
    Some(crate::haven::site(seed).ground(p(x, z), h))
}
pub fn height(seed: u64, x: f32, z: f32) -> f32 {
    surface(seed, x, z, |x, z| {
        baked(seed, x, z).unwrap_or(country::SEABED)
    })
}
pub fn sample(seed: u64, x: f32, z: f32) -> f32 {
    baked(seed, x, z).unwrap_or_else(|| height(seed, x, z))
}
/// Project back onto the already surveyed catchment before meeting the
/// surrounding ridges. The length is independent of human site choice.
fn tidal(seed: u64, q: P, other: f32) -> f32 {
    let edge = p(
        q.x.clamp(inlet::WEST, inlet::EAST),
        q.z.clamp(inlet::SOUTH, inlet::NORTH),
    );
    let d = q.dist(edge);
    if d >= 64. {
        return other;
    }
    blend(
        inlet::height(seed, edge).expect("inlet perimeter"),
        other,
        d / 64.,
    )
}
/// Offline surface used by drainage. The caller decides when the
/// pre-settlement terrain gives way to measured earthworks.
pub fn source_sample(seed: u64, x: f32, z: f32) -> f32 {
    surface(seed, x, z, |x, z| source_vertex(seed, x, z))
}
fn source_vertex(seed: u64, x: f32, z: f32) -> f32 {
    if court(x, z) {
        return terrain::raw(x, z);
    }
    let q = p(x, z);
    let mut h = strata::Formation::for_page(seed).height(q, country::survey(seed, x, z));
    if z < inlet::NORTH + 64. {
        return tidal(seed, q, h);
    }
    let edge = p(
        x.clamp(-terrain::BANK, terrain::BANK),
        z.clamp(WALL_START, terrain::NORTH),
    );
    let d = q.dist(edge);
    if d < 24. {
        let span = 0.7 * d;
        let mid = terrain::source_survey(edge.x, edge.z);
        let low = border(edge, WALL_START, terrain::NORTH, -span);
        let high = border(edge, WALL_START, terrain::NORTH, span);
        let support = 0.25 * (low + 2. * mid + high);
        h = blend(support, h, d / (8. + (support - h).abs()).min(24.));
    }
    let yard = p(x.clamp(-14., 14.), z.clamp(terrain::NORTH, 56.));
    blend(crate::height(yard.z), h, q.dist(yard) / 18.)
}

// Follow the fine perimeter for a short distance on either side of the
// nearest sample. At a corner the stencil turns onto the adjoining edge.
fn border(q: P, south: f32, north: f32, offset: f32) -> f32 {
    let w = terrain::BANK;
    if q.z == south || q.z == north {
        let x = q.x + offset;
        let turn = (x.abs() - w).max(0.);
        terrain::source_survey(
            x.clamp(-w, w),
            q.z + if q.z == south { turn } else { -turn },
        )
    } else {
        let z = q.z + offset;
        let turn = (south - z).max(z - north).max(0.);
        terrain::source_survey(q.x - q.x.signum() * turn, z.clamp(south, north))
    }
}

fn blend(a: f32, b: f32, t: f32) -> f32 {
    if t >= 1. {
        return b;
    }
    let u = t.max(0.);
    a + (b - a) * u * u * (3. - 2. * u)
}
#[derive(Clone, Copy)]
pub struct Tree {
    pub pos: P,
    pub height: f32,
    pub seed: u64,
}
impl Tree {
    pub fn radius(self) -> f32 {
        // Shared crown models and the physical trunk use the same scale.
        self.height * 0.029
    }
}
/// Keep a shared set of trunk positions even when canopies simplify.
pub use crate::grove::trees;
