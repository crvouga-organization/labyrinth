//! Compact public observation. All decisions and checkpoint poses stay
//! full precision. Local politics and memories never cross this boundary.
use super::*;
use serde::{Deserializer, Serializer};

// Metres in the shared island frame. Two centimetres keep a full
// island in range of the observation while preserving planted feet.
// Use the 15 bits of heading, seven of step phase, five of job/motion
// and five of carried kg. The full angle precision survives a round trip.
type Pose = ([i16; 3], u32);

fn compact(r: Resident) -> Pose {
    let job = match r.job {
        Job::Walk => 0,
        Job::Rest => 1,
        Job::Tend => 2,
        Job::Greet => 3,
        Job::Startled => 4,
        Job::Sleep => 5,
    };
    let b = r.body;
    let flags = job | (u8::from(b.moving) << 3) | (u8::from(b.alive) << 4);
    let yaw = (b.yaw.rem_euclid(std::f32::consts::TAU) * 5000.).round() as u32;
    let phase = (r.phase.clamp(0., 1.) * 127.).round() as u32;
    debug_assert!(r.load_kg < 32);
    (
        [
            (b.pos.x * 50.).round() as i16,
            (b.y * 100.).round() as i16,
            (b.pos.z * 50.).round() as i16,
        ],
        yaw | (phase << 15) | (u32::from(flags) << 22) | (u32::from(r.load_kg) << 27),
    )
}

fn expand(i: usize, ([x, y, z], data): Pose) -> Resident {
    let yaw = data & 0x7fff;
    let phase = (data >> 15) & 127;
    let flags = (data >> 22) & 31;
    let load_kg = (data >> 27) as u8;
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
            5 => Job::Sleep,
            _ => Job::Rest,
        },
        phase: phase as f32 / 127.,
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

#[test]
fn every_job_and_supported_load_survive_the_crew_snapshot() {
    for job in [
        Job::Walk,
        Job::Rest,
        Job::Tend,
        Job::Greet,
        Job::Startled,
        Job::Sleep,
    ] {
        for load_kg in 0..32 {
            let mut r = Resident {
                job,
                load_kg,
                phase: f32::from(load_kg) / 31.,
                ..Default::default()
            };
            r.body.alive = true;
            r.body.yaw = -r.phase;
            let copy = expand(3, compact(r));
            assert_eq!((copy.job, copy.load_kg), (job, load_kg));
            assert!((copy.phase - r.phase).abs() < 0.004);
            assert_eq!(compact(copy), compact(r));
        }
    }
}
