//! Shared between the reader and the standalone (first bake) example.
use super::{P, p};

pub const EAST: f32 = 576.;
pub const WEST: f32 = -EAST;
pub const NORTH: f32 = EAST;
pub const SOUTH: f32 = -NORTH;
pub const STEP: f32 = 2.;
pub const WIDTH: usize = ((EAST - WEST) / STEP) as usize + 1;
pub const ROWS: usize = ((NORTH - SOUTH) / STEP) as usize + 1;
pub const CELLS: usize = WIDTH * ROWS;

pub const MILL_OFFSET: P = p(-5.5, 0.);
pub const MILL_HALF: P = p(2.65, 3.5);
pub const HALF: P = p(56., 48.);

/// The inland survey origin in geographic metres, and true north in game
/// coordinates. The vessel travels along game +z. No reflection or scale.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Frame {
    pub origin: P,
    pub north: P,
}

impl Frame {
    pub fn game(self, geographic: P) -> P {
        let d = geographic - self.origin;
        p(self.north.z, -self.north.x) * d.x + self.north * d.z
    }

    pub fn geographic(self, game: P) -> P {
        let east = p(self.north.z, -self.north.x);
        self.origin + p(game.dot(east), game.dot(self.north))
    }
}

/// All points in game metres. A boat travels along +z towards the landing.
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

pub const FORMAT: &[u8; 8] = b"MILLi002";
pub const HEADER: usize = 8 + 11 * 8;
// Each vertex has a 2 mm elevation and four six-bit soil channels.
// Only riparian vertices need a stage and two signed mm/s velocities.
pub const CELL: usize = 5;
pub const INDEX: usize = HEADER + CELLS * CELL;
pub const WATER: usize = INDEX + CELLS.div_ceil(32) * 6;
pub const STATIONS: usize = 32_768;
pub const PAGE: usize = WATER + STATIONS * 6;
pub const NO_RIVER: u16 = u16::MAX;

pub fn elevation(code: u16) -> f32 {
    super::SEA + (i32::from(code) - 2250) as f32 * 0.002
}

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

    pub fn stage(self, f: impl Fn(usize) -> u16) -> Option<f32> {
        let mut level = 0.;
        for (i, w) in self.index.into_iter().zip(self.weight) {
            if w > 0. {
                let code = f(i);
                if code == NO_RIVER {
                    return None;
                }
                level += w * elevation(code);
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

    pub fn frame(self) -> Frame {
        let mut values = self.0[HEADER - 16..HEADER].as_chunks::<4>().0.iter();
        let mut read = || f32::from_le_bytes(*values.next().unwrap());
        Frame {
            origin: p(read(), read()),
            north: p(read(), read()),
        }
    }

    fn short(self, offset: usize) -> u16 {
        u16::from_le_bytes([self.0[offset], self.0[offset + 1]])
    }

    fn channel(self, i: usize) -> Option<usize> {
        let group = INDEX + (i / 32) * 6;
        let mask = u32::from_le_bytes(self.0[group..group + 4].try_into().unwrap());
        let bit = 1 << (i % 32);
        if mask & bit == 0 {
            return None;
        }
        let rank = self.short(group + 4) as usize + (mask & (bit - 1)).count_ones() as usize;
        Some(WATER + rank * 6)
    }

    pub fn ground(self, tri: Triangle) -> f32 {
        tri.sample(|i| elevation(self.short(HEADER + i * CELL)))
    }

    pub fn stage(self, tri: Triangle) -> Option<f32> {
        tri.stage(|i| self.channel(i).map_or(NO_RIVER, |at| self.short(at)))
    }

    pub fn water(self, tri: Triangle) -> Option<f32> {
        self.stage(tri).filter(|&level| level > self.ground(tri))
    }

    pub fn flow(self, tri: Triangle) -> Option<P> {
        self.water(tri)?;
        let speed = |field: usize| {
            tri.sample(|i| {
                self.channel(i)
                    .map_or(0., |at| self.short(at + field) as i16 as f32)
            }) * 0.001
        };
        Some(p(speed(2), speed(4)))
    }

    pub fn soil(self, tri: Triangle) -> Soil {
        let values = tri.index.map(|i| {
            let at = HEADER + CELL * i + 2;
            u32::from_le_bytes([self.0[at], self.0[at + 1], self.0[at + 2], 0])
        });
        let scalar = |shift: u32| {
            let [a, b, c] = values.map(|v| ((v >> shift) & 63) as f32);
            let [x, y, z] = tri.weight;
            (a * x + b * y + c * z) / 63.
        };
        Soil {
            moisture: scalar(0),
            fertility: scalar(6),
            flood: scalar(12),
            cover: scalar(18),
        }
    }
}
