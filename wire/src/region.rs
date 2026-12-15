//! A finite island on a 32 m tile grid, shared by visibility and collision.
//! The two small authored sites keep a finer mesh. Their outside edges
//! lie exactly on the coarse two-metre grid.
use crate::{COUNTRY, P, basin, country, harbor, p, terrain};
pub type Tile = (i32, i32);
pub const SIZE: f32 = 32.;
pub const STEP: f32 = 2.;
pub const CELLS: usize = 16;
pub const MILL_END: f32 = -28. - COUNTRY;
pub const MILL_START: f32 = terrain::SOUTH - COUNTRY;
pub const WALL_START: f32 = -38.;
pub const SITES: [(f32, f32); 2] = [(MILL_START, MILL_END), (WALL_START, terrain::NORTH)];

pub fn key(q: P) -> Tile {
    ((q.x / SIZE).floor() as i32, (q.z / SIZE).floor() as i32)
}
pub fn corner((i, j): Tile) -> P {
    p(i as f32 * SIZE, j as f32 * SIZE)
}

/// True only if the complete tile lies on the deep bed. Tiles inside the
/// survey may still be submerged. Use their actual vertex heights to cull.
pub fn offshore(tile: Tile) -> bool {
    let q = corner(tile);
    q.x >= basin::EAST
        || q.x + SIZE <= basin::WEST
        || q.z >= basin::NORTH
        || q.z + SIZE <= basin::SOUTH
}

/// Still-water depth in metres above the same triangle used for contact.
pub fn sea_depth(seed: u64, q: P) -> f32 {
    (harbor::SEA - height(seed, q.x, q.z)).max(0.)
}

/// Use cell centres, so adjacent meshes neither overlap nor leave gaps.
pub fn detailed(x: f32, z: f32) -> bool {
    x.abs() < terrain::BANK && SITES.iter().any(|&(south, north)| z > south && z < north)
        || x.abs() < 14. && z > 8. && z < 56.
}
pub fn site(x: f32, z: f32) -> bool {
    x.abs() <= terrain::BANK && SITES.iter().any(|&(south, north)| z >= south && z <= north)
}
fn surface(x: f32, z: f32, vertex: impl Fn(f32, f32) -> f32) -> f32 {
    if site(x, z) || (x.abs() <= 14. && (8. ..=56.).contains(&z)) {
        terrain::ground(x, z)
    } else {
        terrain::interpolate(x, z, STEP, vertex)
    }
}
fn baked(seed: u64, x: f32, z: f32) -> Option<f32> {
    let h = basin::height(seed, x, z)?;
    // The nearest possible pond bank ends at 244 m - 44 m.
    if x.abs() < 200. {
        return Some(h);
    }
    Some(crate::haven::site(seed).ground(p(x, z), h))
}
pub fn height(seed: u64, x: f32, z: f32) -> f32 {
    surface(x, z, |x, z| baked(seed, x, z).unwrap_or(country::SEABED))
}
pub fn sample(seed: u64, x: f32, z: f32) -> f32 {
    baked(seed, x, z).unwrap_or_else(|| height(seed, x, z))
}

// Follow the fine perimeter for a short distance on either side of the
// nearest sample. At a corner the stencil turns onto the adjoining edge.
fn border(q: P, south: f32, north: f32, offset: f32) -> f32 {
    let w = terrain::BANK;
    if q.z == south || q.z == north {
        let x = q.x + offset;
        let turn = (x.abs() - w).max(0.);
        terrain::survey(
            x.clamp(-w, w),
            q.z + if q.z == south { turn } else { -turn },
        )
    } else {
        let z = q.z + offset;
        let turn = (south - z).max(z - north).max(0.);
        terrain::survey(q.x - q.x.signum() * turn, z.clamp(south, north))
    }
}

/// Offline ground before the pond excavation. Fit even fractional positions
/// to the same triangles as the game, without reading a previous release.
pub fn source_sample(seed: u64, x: f32, z: f32) -> f32 {
    surface(x, z, |x, z| source_vertex(seed, x, z))
}

fn source_vertex(seed: u64, x: f32, z: f32) -> f32 {
    if site(x, z) {
        return terrain::raw(x, z);
    }
    let q = p(x, z);
    let mut h = country::survey(seed, x, z);
    for (south, north) in SITES {
        let edge = p(
            x.clamp(-terrain::BANK, terrain::BANK),
            z.clamp(south, north),
        );
        let d = q.dist(edge);
        if d < 24. {
            // Widen the footprint with distance. A detail one metre across
            // cannot extrude straight out to sea as a twenty-metre fin.
            let span = 0.7 * d;
            let mid = terrain::survey(edge.x, edge.z);
            let low = border(edge, south, north, -span);
            let high = border(edge, south, north, span);
            let support = 0.25 * (low + 2. * mid + high);
            let length = (8. + (support - h).abs()).min(24.);
            h = blend(support, h, d / length);
        }
    }
    // Extend the sloping floor under the mill, including its far edge.
    let yard = p(x.clamp(-14., 14.), z.clamp(terrain::NORTH, 56.));
    h = blend(crate::height(yard.z), h, q.dist(yard) / 18.);
    // Flat sill at the lifted opening, feathered to the available apron.
    let gate = crate::valley::PORTALS[0];
    let (along, across) = gate.offset(q);
    let d = p(along, (across - gate.half_width).max(0.)).len();
    blend(gate.base, h, (d - 1.) / (gate.center.z - MILL_END - 1.))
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
        self.height
            * if self.pos == country::OAK {
                0.047
            } else {
                0.029
            }
    }
}
/// Keep a shared set of trunk positions even when canopies simplify.
pub use crate::grove::trees;
