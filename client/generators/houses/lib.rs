//! Offline island architecture. One small bank of complete, reversible
//! shells. Neither the resident count nor the survey page count adds bytes.
#[cfg(test)]
mod fixture;
mod front;
pub mod kit;
mod mesh;
mod quaternius;
mod roof;
mod trade;
mod walls;

use kit::{STYLES, TRADES, Trade};
use mesh::{Mesh, draw};

const CHAR: u32 = 0x302727;
const PITCH: u32 = 0x453331;
const OAK: u32 = 0x734938;
const CUT: u32 = 0xa46943;
const IRON: u32 = 0x2c3438;
const HEMP: u32 = 0xc39a62;
const GLASS: u32 = 0x29424b;
const BRASS: u32 = 0xd28a3b;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
enum Roof {
    /// Ridge normal to the approach.
    Gable,
    /// Later side room with its own plate and lower eave.
    Shed,
    /// Ridge parallel to the approach.
    Eaves,
    /// Windward gables truncated by two small roof planes.
    HalfHip,
}
#[derive(Clone, Copy, Debug)]
struct House {
    trade: Trade,
    seed: u64,
    roof: Roof,
    ridge: f32,
    rise: f32,
    slate: u32,
    plaster: u32,
    paint: u32,
    damp: bool,
}
impl House {
    /// Position along a wall in metres where a repaired section of roof
    /// concentrates runoff. End gables stay sheltered.
    fn drip(self, turn: u8) -> Option<f32> {
        let ends = if self.roof == Roof::Eaves { 1 } else { 0 };
        if turn % 2 == ends {
            return None;
        }
        Some((draw(self.seed, 0x760 + u64::from(turn)) - 0.5) * 3.91)
    }

    fn dampness(self, turn: u8, x: f32) -> f32 {
        let runoff = self
            .drip(turn)
            .map_or(0., |wet| (1. - (x - wet).abs() / 0.89).max(0.));
        (0.11 + if self.damp { 0.22 } else { 0. } + 0.67 * runoff).min(1.)
    }

    fn design(trade: Trade, style: usize, bank: u64) -> Self {
        use Roof::*;
        use Trade::*;
        let seed = wire::stream(bank, 0x4170 + (trade as u64) * 16 + style as u64);
        let roof = match trade {
            Mill => [Eaves, Gable],
            Inn => [HalfHip, Eaves],
            NetLoft => [Gable, Shed],
            Fish => [Eaves, Shed],
            Cooper => [Shed, HalfHip],
            Sail => [Gable, Eaves],
            Smoke => [HalfHip, Shed],
            Home => [Eaves, HalfHip],
            Cottage => [Gable, Shed],
            Store => [Shed, Eaves],
        }[style];
        // Two generations of repairs. Damp salt-side timber gets a tarred
        // lower course. Lime survives longest up under the verge.
        let damp = matches!(trade, NetLoft | Fish | Smoke | Store) || style == 1;
        let ridge = if roof == Shed {
            -0.69
        } else {
            -0.56 + draw(seed, 1) * 0.95
        };
        let rise = if trade == Cottage {
            1.29 + draw(seed, 2) * 0.28
        } else if roof == Shed {
            1.42
        } else {
            1.6 + draw(seed, 2) * 0.60
        };
        let slate = match trade {
            Mill | Inn => [0x476269, 0x53586a],
            NetLoft | Sail => [0x465560, 0x59686a],
            Fish | Home => [0x596362, 0x805446],
            Smoke | Cooper => [0x655457, 0x42525c],
            Cottage => [0x695651, 0x565d65],
            Store => [0x46555c, 0x755449],
        }[style];
        let plaster = match trade {
            Mill | Cooper => [0xd9b783, 0xd1b997],
            Inn | Home => [0xf2d6a6, 0xe1c099],
            Fish | Sail => [0xebcb96, 0xd3c7ac],
            Smoke | NetLoft => [0xd4bb97, 0xc7b99e],
            Cottage => [0xead6b8, 0xd8ad83],
            Store => [0xbfae98, 0xd9c7aa],
        }[style];
        let paint = match trade {
            Mill | Inn => [0x2e6965, 0x913a2c],
            NetLoft | Home => [0x436260, 0x8c4131],
            Sail | Fish => [0x31546b, 0x347166],
            Cooper | Smoke => [0x8f5035, 0x46565a],
            Cottage => [0x416565, 0x7d422d],
            Store => [0x604a37, 0x553f32],
        }[style];
        Self {
            trade,
            seed,
            roof,
            ridge,
            rise,
            slate,
            plaster,
            paint,
            damp,
        }
    }
}

pub const RELEASE: u64 = 0x706f_7274;

fn build(house: House, distant: bool) -> Mesh {
    let mut b = Mesh {
        distant,
        ..Default::default()
    };
    walls::build(&mut b, house);
    roof::build(&mut b, house);
    let limit = if distant {
        kit::DISTANT_LIMIT
    } else {
        kit::TRIANGLE_LIMIT
    };
    assert!(
        b.triangles() <= limit,
        "house {house:?} distant={distant} has {} triangles",
        b.triangles()
    );
    b
}

pub fn bake(seed: u64) -> Vec<u8> {
    let mut bytes = kit::MAGIC.to_vec();
    for trade in TRADES {
        for style in 0..STYLES {
            let house = House::design(trade, style, seed);
            for distant in [false, true] {
                let b = build(house, distant);
                let start = bytes.len();
                bytes.extend_from_slice(&[0; 4]);
                for f in b.faces {
                    bytes.push(f.control);
                    for i in 0..f.len() {
                        let mm = f.points[i].map(|v| (v * 1000.).round() as i16);
                        bincode::serialize_into(&mut bytes, &mm).expect("fixed millimetre triplet");
                        bytes.extend_from_slice(&f.colors[i].to_be_bytes()[1..]);
                    }
                }
                let size = (bytes.len() - start - 4) as u32;
                bytes[start..start + 4].copy_from_slice(&size.to_le_bytes());
            }
        }
    }
    bytes.extend_from_slice(blake3::hash(&bytes).as_bytes());
    assert!(bytes.len() <= kit::BYTE_LIMIT);
    bytes
}
