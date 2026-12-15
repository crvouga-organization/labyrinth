//! Flight positions use survey centimetres on either side of the island.
//! Store the two signs beside the bird's flags, retaining the twelve-byte
//! sample and centimetre accuracy over ±655.35 m. Checkpoints stay exact.
use super::*;
use serde::{Deserializer, Serializer};
type Sample = (u16, i16, u16, i16, u8, i8, u16);

fn compact(b: Bird) -> Sample {
    let cm = |q: f32| (q.abs() * 100.).round() as u16;
    let flags = u16::from(b.airborne)
        | u16::from(b.sing) << 1
        | u16::from(b.pos.x < 0.) << 2
        | u16::from(b.pos.z < 0.) << 3;
    (
        cm(b.pos.x),
        (b.y * 100.).round() as i16,
        cm(b.pos.z),
        (b.yaw.rem_euclid(std::f32::consts::TAU) * 5000.).round() as i16,
        (b.speed * 16.).round() as u8,
        (b.climb * 12.).round() as i8,
        flags,
    )
}

fn expand((x, y, z, yaw, speed, climb, flags): Sample) -> Bird {
    let metres = |v: u16, sign: u16| f32::from(v) * if flags & sign == 0 { 0.01 } else { -0.01 };
    Bird {
        pos: p(metres(x, 4), metres(z, 8)),
        y: f32::from(y) * 0.01,
        yaw: f32::from(yaw) / 5000.,
        speed: f32::from(speed) / 16.,
        climb: f32::from(climb) / 12.,
        airborne: flags & 1 != 0,
        sing: flags & 2 != 0,
    }
}

pub(super) fn serialize<S: Serializer>(
    birds: &[Bird; BIRDS],
    s: S,
) -> std::result::Result<S::Ok, S::Error> {
    birds.map(compact).serialize(s)
}

pub(super) fn deserialize<'de, D: Deserializer<'de>>(
    d: D,
) -> std::result::Result<[Bird; BIRDS], D::Error> {
    Ok(<[Sample; BIRDS]>::deserialize(d)?.map(expand))
}

#[test]
fn flight_is_precise_across_the_survey_in_all_quadrants() {
    for x in [-575.994, 0., 575.994] {
        for z in [-575.994, 0., 575.994] {
            for flags in 0..4 {
                let bird = Bird {
                    pos: p(x, z),
                    y: -4.733,
                    airborne: flags & 1 != 0,
                    sing: flags & 2 != 0,
                    ..Bird::default()
                };
                let b = expand(compact(bird));
                assert!(b.pos.dist(bird.pos) < 0.0072 && (b.y - bird.y).abs() < 0.0051);
                assert_eq!((b.sing, b.airborne), (bird.sing, bird.airborne));
            }
        }
    }
}
