//! Compact public observation. All decisions and checkpoint poses stay
//! full precision. Local politics and memories never cross this boundary.
use super::*;
use serde::{Deserializer, Serializer};

// Metres in the shared island frame. Two centimetres keep a full
// island in range of the observation while preserving planted feet.
type Pose = ([i16; 3], i16, u8, u8, u8);

fn compact(r: Resident) -> Pose {
    let job = match r.job {
        Job::Walk => 0,
        Job::Rest => 1,
        Job::Tend => 2,
        Job::Greet => 3,
        Job::Startled => 4,
    };
    let b = r.body;
    let flags = job | (u8::from(b.moving) << 3) | (u8::from(b.alive) << 4);
    (
        [
            (b.pos.x * 50.).round() as i16,
            (b.y * 100.).round() as i16,
            (b.pos.z * 50.).round() as i16,
        ],
        (b.yaw.rem_euclid(std::f32::consts::TAU) * 5000.).round() as i16,
        (r.phase.clamp(0., 1.) * 255.).round() as u8,
        flags,
        r.load_kg,
    )
}

fn expand(i: usize, ([x, y, z], yaw, phase, flags, load_kg): Pose) -> Resident {
    Resident {
        id: i as u8,
        body: Actor {
            pos: p(x as f32 * 0.02, z as f32 * 0.02),
            y: y as f32 * 0.01,
            yaw: yaw as f32 / 5000.,
            moving: flags & 8 != 0,
            alive: flags & 16 != 0,
        },
        job: match flags & 7 {
            0 => Job::Walk,
            2 => Job::Tend,
            3 => Job::Greet,
            4 => Job::Startled,
            _ => Job::Rest,
        },
        phase: phase as f32 / 255.,
        load_kg,
    }
}

pub(super) fn serialize<S: Serializer>(
    residents: &[Resident; RESIDENTS],
    s: S,
) -> std::result::Result<S::Ok, S::Error> {
    residents.map(compact).serialize(s)
}

pub(super) fn deserialize<'de, D: Deserializer<'de>>(
    d: D,
) -> std::result::Result<[Resident; RESIDENTS], D::Error> {
    let poses = <[Pose; RESIDENTS]>::deserialize(d)?;
    Ok(std::array::from_fn(|i| expand(i, poses[i])))
}

#[test]
fn observation_keeps_both_sides_of_the_island_and_a_basket_load() {
    for (x, z) in [
        (-451.28, -450.8),
        (451.11, 172.05),
        (-2.1, -353.378),
        (-575.48, 575.7),
        (575.2, -575.11),
    ] {
        let mut r = Resident::default();
        r.body.pos = p(x, z);
        r.job = Job::Tend;
        r.body.moving = true;
        r.body.alive = true;
        r.body.yaw = -0.157;
        r.load_kg = 11;
        let copy = expand(5, compact(r));
        assert!(copy.body.pos.dist(r.body.pos) < 0.015);
        assert!(copy.body.moving && copy.body.alive);
        assert!(forward(r.body.yaw).dist(forward(copy.body.yaw)) < 0.0002);
        assert_eq!(copy.job, Job::Tend);
        assert_eq!((copy.load_kg, copy.id), (11, 5));
    }
}
