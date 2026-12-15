//! Infinite 32 m squares, sampled the same way by visibility and collision.
//! The two small authored sites keep a finer mesh. Their outside edges
//! lie exactly on the coarse two-metre grid.
use crate::{COUNTRY, P, country, p, terrain};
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

/// Use cell centres, so adjacent meshes neither overlap nor leave gaps.
pub fn detailed(x: f32, z: f32) -> bool {
    x.abs() < terrain::BANK && SITES.iter().any(|&(south, north)| z > south && z < north)
        || x.abs() < 14. && z > 8. && z < 56.
}
pub fn site(x: f32, z: f32) -> bool {
    x.abs() <= terrain::BANK && SITES.iter().any(|&(south, north)| z >= south && z <= north)
}
pub fn height(seed: u64, x: f32, z: f32) -> f32 {
    if site(x, z) || (x.abs() <= 14. && (8. ..=56.).contains(&z)) {
        terrain::ground(x, z)
    } else {
        terrain::interpolate(x, z, STEP, |x, z| sample(seed, x, z))
    }
}
pub fn sample(seed: u64, x: f32, z: f32) -> f32 {
    let page = seed % crate::valley::PAGES as u64;
    let h = crate::basin::height(seed, x, z).unwrap_or_else(|| source_sample(page, x, z));
    if x.abs() < 200. && z > -450. && z < 100. {
        return h;
    }
    crate::haven::site(seed).ground(p(x, z), h)
}

/// Offline survey input. Never use the derived grid to generate itself.
pub fn source_sample(seed: u64, x: f32, z: f32) -> f32 {
    if x.abs() <= 15. && (8. ..=56.).contains(&z) {
        return crate::height(z);
    }
    let mut h = country::survey(seed, x, z);
    for (south, north) in SITES {
        let a = x.clamp(-terrain::BANK, terrain::BANK);
        let b = z.clamp(south, north);
        let span = (a - x).abs().max((b - z).abs());
        if span < 20. {
            let u = span / 20.;
            let v = terrain::raw(a, b);
            h = v + (h - v) * u * u * (3. - 2. * u);
        }
    }
    // Cut a level sill for the daily lift and let the survey roll away
    // behind it. Bake the capes into the same triangulation as the road.
    let gate = crate::valley::PORTALS[0];
    let d = (z - gate.center.z).abs().max(x.abs());
    let fall = ((d - 4.) / 7.).clamp(0., 1.);
    h *= fall * fall * (3. - 2. * fall);
    if z < MILL_START {
        let cape = (x.abs() - 14.).clamp(0., 15.);
        let face = MILL_START - z;
        let strike = (x * 0.88 + z * 0.10).sin() * 0.22 + 0.10 * (x * 2.39).sin();
        let along = (face / (10. + 2.7 * cape)).clamp(0., 1.);
        let cut = (along + 3.6 * along * (1. - along) * strike * (cape / 15.)).clamp(0., 1.);
        let bed = crate::harbor::SEA - 4.5;
        h += (bed - h) * cut * cut * (3. - 2. * cut);
    }
    h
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
