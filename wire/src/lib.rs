//! Data crossing the authority boundary. Positive z goes toward the mill.
pub mod basin;
pub mod content;
pub mod country;
pub mod grove;
pub mod harbor;
pub mod haven;
pub mod lanes;
pub mod port;
pub mod region;
pub mod regrowth;
pub mod terrain;
pub mod valley;
use serde::{Deserialize, Serialize};
use std::ops::{Add, Mul, Sub};
pub use terrain::{ground, lane, meadow_height, path_x};
pub const VERSION: u32 = 10;
pub const COUNTRY: f32 = 288.;
pub const VILLAGE_Z: f32 = -46. - COUNTRY;
pub const START: P = p(-4., -69. - COUNTRY);
pub const WHEEL: P = p(-5.6, VILLAGE_Z + 9.5);
pub const fn village(x: f32, z: f32) -> P {
    p(x, VILLAGE_Z + z)
}
pub const RESIDENTS: usize = lanes::HOUSEHOLDS;
pub const BIRDS: usize = 7;
#[derive(Clone, Copy, Default, Debug, Serialize, Deserialize)]
pub struct Bird {
    pub pos: P,
    pub y: f32,
    pub yaw: f32,
    pub speed: f32,
    pub climb: f32,
    pub airborne: bool,
    pub sing: bool,
}
mod flight;
mod townsfolk;

#[derive(Clone, Copy, Debug, Default, Serialize, Deserialize, PartialEq, Eq)]
pub enum Job {
    Walk,
    Tend,
    Greet,
    Startled,
    #[default]
    Rest,
}

#[derive(Clone, Copy, Debug, Default, Serialize, Deserialize)]
pub struct Resident {
    pub id: u8,
    pub body: Actor,
    pub job: Job,
    pub phase: f32,
    /// The load actually supported by this person's hands in kilograms.
    pub load_kg: u8,
}
/// Advected world-space wind, mirrored in client/assets/wind.wgsl.
pub fn gust(q: P, t: f32) -> f32 {
    let phase = q.x * 0.78 - 3.2 * t - 0.38 * q.z;
    (phase + 0.9 * (-q.z * 0.52 + t * 0.71).sin()).sin()
}
pub const HZ: u32 = 30;
pub const DAY: u32 = HZ * 60 * 16;
pub const DUSK: u32 = DAY * 2 / 3;
pub const NIGHT: u32 = DUSK + 30 * HZ;
pub const GATE: f32 = 40.;
pub const MAX: usize = 4;
#[derive(Default, Debug, Clone, Copy, Serialize, Deserialize, PartialEq)]
pub struct P {
    pub x: f32,
    pub z: f32,
}
pub const fn p(x: f32, z: f32) -> P {
    P { x, z }
}
impl Add for P {
    type Output = P;
    fn add(self, b: P) -> P {
        p(self.x + b.x, self.z + b.z)
    }
}
impl Sub for P {
    type Output = P;
    fn sub(self, b: P) -> P {
        p(self.x - b.x, self.z - b.z)
    }
}
impl Mul<f32> for P {
    type Output = P;
    fn mul(self, k: f32) -> P {
        p(self.x * k, self.z * k)
    }
}
impl P {
    pub fn len(self) -> f32 {
        (self.x * self.x + self.z * self.z).sqrt()
    }
    pub fn unit(self) -> P {
        self * (1. / self.len().max(0.0001))
    }
    pub fn dist(self, b: P) -> f32 {
        (self - b).len()
    }
    pub fn yaw(self) -> f32 {
        self.x.atan2(self.z)
    }
    pub fn dot(self, b: P) -> f32 {
        self.x * b.x + self.z * b.z
    }
}
pub fn forward(yaw: f32) -> P {
    p(yaw.sin(), yaw.cos())
}
/// Elevation of the old impoundment relative to the island survey, metres.
/// The sill, both banks, the gate drive and the cistern share this datum.
pub const WORKS_BED: f32 = 26.;
pub const RAMP_START: f32 = 10.;
pub const RAMP_END: f32 = 24.;
pub fn height(z: f32) -> f32 {
    if z < region::WALL_START {
        return 0.;
    }
    WORKS_BED + (z.clamp(RAMP_START, RAMP_END) - RAMP_START) * 0.2
}
pub fn stream(seed: u64, tag: u64) -> u64 {
    let mut x = seed ^ tag.wrapping_mul(0x9e3779b97f4a7c15);
    x = (x ^ (x >> 30)).wrapping_mul(0xbf58476d1ce4e5b9);
    x = (x ^ (x >> 27)).wrapping_mul(0x94d049bb133111eb);
    x ^ (x >> 31)
}
#[derive(Clone, Copy, Debug, Default, Serialize, Deserialize)]
pub struct Block {
    pub center: P,
    pub half: P,
    pub top: f32,
}
// Stone basin under the wheel. Shared footprint keeps the planting clear of its lip.
pub const MILL_RACE: Block = Block {
    center: village(-5.615, 8.88),
    half: p(2.005, 1.12),
    top: 0.45,
};
impl Block {
    pub fn contains(&self, a: P, pad: f32) -> bool {
        let d = a - self.center;
        d.x.abs() < self.half.x + pad && d.z.abs() < self.half.z + pad
    }
}
#[derive(Clone, Debug, Default, Serialize, Deserialize)]
pub struct Layout {
    pub seed: u64,
    pub bend: f32,
    pub side: f32,
    pub width: f32,
    pub blocks: Vec<Block>,
    pub plate: P,
    pub barrel: P,
    pub food: P,
    pub pen: P,
    pub den: P,
    pub refuge: P,
    pub latch: P,
    pub prize: P,
    pub half_plate: f32,
}
impl Layout {
    pub fn visible(&self, a: P, b: P, view: &View, sight_height: f32) -> bool {
        !valley::lock::blocked(self.seed, a, b, &view.lock, sight_height)
            && !valley::wicket::blocked(self.seed, a, b, view.wickets)
            && self.unobstructed(a, b, view.gate, view.doors, sight_height)
    }
    pub fn clear(&self, a: P, b: P, gate: f32) -> bool {
        self.clear_at(a, b, gate, 1.6)
    }
    pub fn clear_at(&self, a: P, b: P, gate: f32, sight_height: f32) -> bool {
        self.unobstructed(a, b, gate, [valley::LIFT; valley::DRIVES], sight_height)
    }
    pub fn unobstructed(
        &self,
        a: P,
        b: P,
        gate: f32,
        doors: valley::Lifts,
        sight_height: f32,
    ) -> bool {
        if valley::blocked(self.seed, a, b, doors, sight_height) {
            return false;
        }
        let n = (a.dist(b) * 10.).ceil().max(1.) as i32;
        (1..n).all(|i| {
            let q = a + (b - a) * (i as f32 / n as f32);
            !(self.blocks.iter().any(|r| {
                r.contains(q, 0.) && r.top >= region::height(self.seed, q.x, q.z) + sight_height
            }) || (q.x.abs() < 1.88 && (q.z - GATE).abs() < 0.22 && gate * 3.5 < sight_height))
        })
    }
}
#[derive(Clone, Copy, Debug, Default, Serialize, Deserialize, PartialEq, Eq)]
pub enum Life {
    #[default]
    Awake,
    Down,
    Dead,
    Asleep,
}
#[derive(Clone, Copy, Debug, Default, Serialize, Deserialize)]
pub struct Actor {
    pub pos: P,
    pub y: f32,
    pub yaw: f32,
    pub alive: bool,
    pub moving: bool,
}
#[derive(Clone, Copy, Debug, Default, Serialize, Deserialize)]
pub struct Player {
    pub body: Actor,
    pub online: bool,
    pub life: Life,
    pub ack: u64,
    pub slots: [bool; 4],
    pub selected: u8,
    pub trophy: bool,
    pub voice: u8,
    pub pitch: f32,
}
#[derive(Clone, Debug, Default, Serialize, Deserialize)]
pub struct View {
    pub tick: u64,
    pub clock: u32,
    pub players: [Player; MAX],
    pub load: f32,
    pub gate: f32,
    pub latched: bool,
    pub barrel: Actor,
    pub holder: Option<u8>,
    pub apple: Option<P>,
    pub goat: Actor,
    pub hunter: Actor,
    /// Has the relic been lifted on this voyage? Never grants a reward.
    pub found: bool,
    #[serde(skip)]
    pub cargo: harbor::Cargo,
    #[serde(skip)]
    pub won: bool,
    #[serde(skip)]
    pub doors: valley::Lifts,
    /// Radians for the two hinged leaves. Contacts are persisted by Rapier.
    #[serde(skip)]
    pub wickets: valley::wicket::Angles,
    #[serde(skip)]
    pub lock: valley::lock::State,
    /// Standing grain, measured in daylight ticks to maturity.
    #[serde(skip)]
    pub crop: u16,
    pub wipe: bool,
    pub run: u32,
    pub scared: bool,
    pub feeding: bool,
}
#[derive(Clone, Copy, Debug, Default, Serialize, Deserialize, PartialEq, Eq)]
pub enum Action {
    #[default]
    None,
    Use,
    Drop,
    Call,
    ResetWeight,
    Sleep,
    New,
}
#[derive(Clone, Copy, Debug, Default, Serialize, Deserialize)]
pub struct Input {
    pub seq: u64,
    pub walk: P,
    pub yaw: f32,
    pub pitch: f32,
    pub action: Action,
    pub slot: u8,
    pub loud: u8,
}
impl Input {
    pub fn valid(&self) -> bool {
        self.walk.len() <= 1.001
            && self.pitch.abs() <= 1.55
            && self.yaw.abs() <= 10000.
            && self.slot < 4
    }
}
#[derive(Serialize, Deserialize)]
pub struct Hello {
    pub version: u32,
    pub token: u128,
}
#[derive(Serialize, Deserialize)]
pub enum Reply {
    Welcome {
        slot: u8,
        token: u128,
        map: Layout,
        #[serde(with = "snapshot")]
        view: View,
    },
    Denied(String),
}
#[derive(Serialize, Deserialize)]
pub struct Update {
    #[serde(with = "flight")]
    pub birds: [Bird; BIRDS],
    #[serde(with = "townsfolk")]
    pub residents: [Resident; RESIDENTS],
    #[serde(with = "snapshot")]
    pub view: View,
    pub map: Option<Layout>,
}

// Checkpoints own the Rapier door poses. Network peers need just the
// resulting clearances. Keep the old fixed-width checkpoint prefix readable.
mod snapshot {
    use super::*;
    use serde::{Deserializer, Serializer};
    pub fn serialize<S: Serializer>(v: &View, s: S) -> std::result::Result<S::Ok, S::Error> {
        (v, v.won, v.doors, v.crop, v.cargo, v.wickets, v.lock).serialize(s)
    }
    pub fn deserialize<'de, D: Deserializer<'de>>(d: D) -> std::result::Result<View, D::Error> {
        let (mut v, won, doors, crop, cargo, wickets, lock) = <(
            View,
            bool,
            valley::Lifts,
            u16,
            harbor::Cargo,
            valley::wicket::Angles,
            valley::lock::State,
        )>::deserialize(d)?;
        v.cargo = cargo;
        v.won = won;
        v.doors = doors;
        v.wickets = wickets;
        v.lock = lock;
        v.crop = crop;
        Ok(v)
    }
}
pub type Error = Box<dyn std::error::Error + Send + Sync>;
pub type Result<T> = std::result::Result<T, Error>;
