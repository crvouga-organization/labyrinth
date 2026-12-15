//! Infinite 32 m squares, sampled the same way by visibility and collision.
//! The two small authored sites keep a finer mesh. Their outside edges
//! lie exactly on the coarse two-metre grid.
use crate::{COUNTRY, P, country, p, stream, terrain};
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
    crate::basin::height(seed, x, z).unwrap_or_else(|| source_sample(seed, x, z))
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
pub fn trees(seed: u64, cell: Tile) -> Vec<Tree> {
    let mut list = Vec::new();
    if key(country::OAK) == cell {
        list.push(Tree {
            pos: country::OAK,
            height: 19.,
            seed: stream(seed, 2711),
        });
    }
    let q = corner(cell);
    let hash = stream(stream(seed, cell.0 as u64), cell.1 as u64);
    let unit = |a: u64| (a >> 40) as f32 / (1u32 << 24) as f32;
    for i in 0..24 {
        let id = stream(hash, i + 100);
        let x = q.x + 0.55 + unit(id) * 30.9;
        let z = q.z + 0.55 + unit(stream(id, 11)) * 30.9;
        let pos = p(x, z);
        let road = country::trail(z);
        if site(x, z)
            || (x.abs() < 155. && (-1. ..78.).contains(&z))
            || (x - road).abs() < 4.3 && (-329. ..10.).contains(&z)
            || pos.dist(country::OAK) < 13.
            || (z + 218.).abs() < 3.8 && x > -20. && x < 50.
        {
            continue;
        }
        let lush = country::moisture(seed, x, z);
        let density = (lush * 1.3 - 0.48).clamp(0.024, 0.65);
        if unit(stream(id, 14)) > density {
            continue;
        }
        let h = sample(seed, x, z);
        let grade =
            ((h - sample(seed, x + 2., z)).abs() + (h - sample(seed, x, z + 2.)).abs()) * 0.5;
        if grade > 0.67 || list.iter().any(|t| t.pos.dist(pos) < 4.3) {
            continue;
        }
        list.push(Tree {
            pos,
            height: 4.7 + 3.25 * lush + 3.5 * unit(stream(id, 21)),
            seed: id,
        });
    }
    list
}
