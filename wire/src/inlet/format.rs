//! Shared between the reader and the standalone (first bake) example.
use super::{P, p};

pub const WEST: f32 = -192.;
pub const EAST: f32 = 192.;
pub const SOUTH: f32 = -448.;
pub const NORTH: f32 = -246.;
pub const STEP: f32 = 2.;
pub const WIDTH: usize = ((EAST - WEST) / STEP) as usize + 1;
pub const ROWS: usize = ((NORTH - SOUTH) / STEP) as usize + 1;
pub const CELLS: usize = WIDTH * ROWS;

pub const MILL_OFFSET: P = p(-5.5, 0.);
pub const MILL_HALF: P = p(2.65, 3.5);
pub const HALF: P = p(56., 48.);

/// All points in island metres. A boat travels north towards the landing.
/// `across` is the unit vector along the span, from one abutment to the other.
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct Site {
    pub origin: P,
    pub landing: P,
    pub beacon: P,
    pub wheel: P,
    pub bridge: P,
    pub across: P,
    pub well: P,
    pub market: P,
    pub exit: P,
}

#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct Soil {
    /// Retained water in the root zone.
    pub moisture: f32,
    /// Growing potential after deposition, leaching and salt intrusion.
    pub fertility: f32,
    /// Relative tidal and freshwater inundation risk, not a probability.
    pub flood: f32,
    /// Potential vegetation cover before clearing.
    pub cover: f32,
}

pub const FORMAT: &[u8; 8] = b"MILLi001";
pub const HEADER: usize = 8 + 9 * 8;
pub const CELL: usize = 14;
pub const PAGE: usize = HEADER + CELLS * CELL;
pub const NO_RIVER: i16 = i16::MIN;

pub fn inside(q: P) -> bool {
    (WEST..=EAST).contains(&q.x) && (SOUTH..=NORTH).contains(&q.z)
}

/// The same SW–NE diagonal and arithmetic as terrain::interpolate. Use
/// coordinates relative to the *cell*, preserving fractional world positions.
#[derive(Clone, Copy)]
pub struct Triangle {
    pub index: [usize; 3],
    pub weight: [f32; 3],
}

impl Triangle {
    pub fn at(q: P) -> Option<Self> {
        if !inside(q) {
            return None;
        }
        let x = (((q.x / STEP).floor() - WEST / STEP) as usize).min(WIDTH - 2);
        let z = (((q.z / STEP).floor() - SOUTH / STEP) as usize).min(ROWS - 2);
        let u = (q.x - (WEST + x as f32 * STEP)) / STEP;
        let v = (q.z - (SOUTH + z as f32 * STEP)) / STEP;
        let i = z * WIDTH + x;
        let (middle, weight) = if u > v {
            (i + 1, [1. - u, u - v, v])
        } else {
            (i + WIDTH, [1. - v, v - u, u])
        };
        Some(Self {
            index: [i, middle, i + WIDTH + 1],
            weight,
        })
    }

    pub fn sample(self, f: impl Fn(usize) -> f32) -> f32 {
        let [i, j, k] = self.index;
        let [a, b, c] = self.weight;
        if a == 1. {
            return f(i);
        }
        a * f(i) + b * f(j) + c * f(k)
    }

    pub fn stage(self, f: impl Fn(usize) -> i16) -> Option<f32> {
        let mut level = 0.;
        for (i, w) in self.index.into_iter().zip(self.weight) {
            if w > 0. {
                let mm = f(i);
                if mm == NO_RIVER {
                    return None;
                }
                level += w * (mm as f32 * 0.001);
            }
        }
        Some(level)
    }
}

#[derive(Clone, Copy)]
pub struct Page<'a>(pub &'a [u8]);

impl Page<'_> {
    pub fn site(self) -> Site {
        let mut data = self.0[8..HEADER].as_chunks::<4>().0.iter();
        let mut read = || f32::from_le_bytes(*data.next().unwrap());
        let mut point = || p(read(), read());
        Site {
            origin: point(),
            landing: point(),
            beacon: point(),
            wheel: point(),
            bridge: point(),
            across: point(),
            well: point(),
            market: point(),
            exit: point(),
        }
    }

    fn short(self, i: usize, field: usize) -> i16 {
        let offset = HEADER + i * CELL + field;
        i16::from_le_bytes([self.0[offset], self.0[offset + 1]])
    }

    pub fn ground(self, tri: Triangle) -> f32 {
        tri.sample(|i| {
            let offset = HEADER + i * CELL;
            f32::from_le_bytes(self.0[offset..offset + 4].try_into().unwrap())
        })
    }

    pub fn stage(self, tri: Triangle) -> Option<f32> {
        tri.stage(|i| self.short(i, 4))
    }

    pub fn water(self, tri: Triangle) -> Option<f32> {
        self.stage(tri).filter(|&level| level > self.ground(tri))
    }

    pub fn flow(self, tri: Triangle) -> Option<P> {
        self.water(tri)?;
        let speed = |field| tri.sample(|i| self.short(i, field) as f32) * 0.001;
        Some(p(speed(6), speed(8)))
    }

    pub fn soil(self, tri: Triangle) -> Soil {
        let scalar = |field: usize| tri.sample(|i| self.0[HEADER + CELL * i + field] as f32) / 255.;
        Soil {
            moisture: scalar(10),
            fertility: scalar(11),
            flood: scalar(12),
            cover: scalar(13),
        }
    }
}
