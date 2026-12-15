//! Three grazing sheep. Positions in the checkpoint stay at full precision.
//! A public observation uses 15 bytes, including calls and head posture.
use crate::{P, p, region};
use serde::{Deserialize, Deserializer, Serialize, Serializer};
use std::f32::consts::TAU;

pub const COUNT: usize = 3;
pub type Flock = [Sheep; COUNT];

pub const BODY_RADIUS: f32 = 0.33;
pub const POST_RADIUS: f32 = 0.11;
pub const MANGER_RADIUS: f32 = 0.38;
pub const MANGER_HEIGHT: f32 = 0.43;
pub const MANGER_GRAMS: u16 = 2000;

/// Body, stride length and voice use the same relative frame size.
pub const SIZE: [f32; COUNT] = [1., 0.94, 0.87];

/// The surveyed outward vector runs along the open aisle. Posts on one
/// gable are paired, starting at the end farthest from the pasture.
pub fn posts(shelter: P, outward: P) -> [P; 4] {
    let right = p(outward.z, -outward.x);
    std::array::from_fn(|i| shelter + right * [-1.4, 1.4][i % 2] + outward * [-2., 2.][i / 2])
}

pub fn manger(shelter: P, outward: P) -> P {
    shelter + p(outward.z, -outward.x) * 1.24
}

/// The tub's near edge is 65 cm from the animal centreline. Keep the
/// shoulders on the unobstructed half-metre cell down the aisle.
pub fn feeding_place(shelter: P, outward: P) -> P {
    shelter + p(outward.z, -outward.x) * 0.21
}

pub const FEED_REACH: f32 = 1.07;

/// The resting strip runs along the side opposite the manger so a late
/// animal can walk the entire centre aisle past occupied bedding.
pub fn bed(shelter: P, outward: P, i: usize) -> P {
    let right = p(outward.z, -outward.x);
    shelter + outward * [-1.05, 0., 1.05][i] - right * 0.86
}

/// Allow headroom above the uphill end of the byre, in survey metres.
pub fn eave(seed: u64, shelter: P, outward: P) -> f32 {
    posts(shelter, outward)
        .into_iter()
        .chain([shelter])
        .map(|q| region::height(seed, q.x, q.z))
        .fold(f32::NEG_INFINITY, f32::max)
        + 2.32
}

#[derive(Clone, Copy, Default, Debug, PartialEq, Eq, Serialize, Deserialize)]
#[repr(u8)]
pub enum Pose {
    /// Before the first observation arrives, hide the animal.
    #[default]
    Absent,
    Stand,
    Walk,
    Graze,
    Drink,
    Rest,
    Alert,
    Bleat,
}

#[derive(Clone, Copy, Default, Debug, PartialEq)]
pub struct Sheep {
    pub pos: P,
    pub yaw: f32,
    pub pose: Pose,
}

// Signed survey metres on a 2 cm grid. Heading is circular, so rounding
// just below north can wrap from bin 31 back to bin zero.
type Sample = (i16, i16, u8);

impl Sheep {
    fn sample(self) -> Sample {
        let yaw = (self.yaw.rem_euclid(TAU) * (32. / TAU)).round() as u8;
        (
            (self.pos.x * 50.).round() as i16,
            (self.pos.z * 50.).round() as i16,
            (yaw << 3) | self.pose as u8,
        )
    }

    fn expand((x, z, bits): Sample) -> Self {
        let pose = match bits & 7 {
            0 => Pose::Absent,
            1 => Pose::Stand,
            2 => Pose::Walk,
            3 => Pose::Graze,
            4 => Pose::Drink,
            5 => Pose::Rest,
            6 => Pose::Alert,
            _ => Pose::Bleat,
        };
        Self {
            pos: p(x as f32 * 0.02, z as f32 * 0.02),
            yaw: (bits >> 3) as f32 * (TAU / 32.),
            pose,
        }
    }
}

impl Serialize for Sheep {
    fn serialize<S: Serializer>(&self, s: S) -> Result<S::Ok, S::Error> {
        self.sample().serialize(s)
    }
}

impl<'de> Deserialize<'de> for Sheep {
    fn deserialize<D: Deserializer<'de>>(d: D) -> Result<Self, D::Error> {
        Sample::deserialize(d).map(Self::expand)
    }
}

#[test]
fn observations_keep_all_postures_and_wrap_past_north() {
    for bits in 0..=u8::MAX {
        let sample = (-28_799, 28_799, bits);
        let mut sheep = Sheep::expand(sample);
        assert_eq!(sheep.sample(), sample);
        sheep.yaw -= TAU + 0.08;
        let copy = Sheep::expand(sheep.sample());
        assert!(crate::forward(copy.yaw).dist(crate::forward(sheep.yaw)) <= 0.099);
        assert_eq!(copy.pose, sheep.pose);
        assert_eq!(copy.pos, sheep.pos);
    }
}
