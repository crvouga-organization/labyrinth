//! Only network observations lose precision. Checkpoints keep complete state.
//! The flock stays local to the village. Centimetres fit a ±327 m district.
use super::*;
use serde::{Deserializer, Serializer};
type Sample = ([i16; 3], i16, u8, i8, bool, bool);
pub(super) fn serialize<S: Serializer>(
    birds: &[Bird; BIRDS],
    serializer: S,
) -> std::result::Result<S::Ok, S::Error> {
    let pack = |m: f32| (m * 100.).round() as i16;
    birds
        .map(|b| {
            (
                [pack(b.pos.x), pack(b.y), pack(b.pos.z - POSE_DATUM)],
                (b.yaw.rem_euclid(std::f32::consts::TAU) * 5000.).round() as i16,
                (b.speed * 16.).round() as u8,
                (b.climb * 12.).round() as i8,
                b.airborne,
                b.sing,
            )
        })
        .serialize(serializer)
}
pub(super) fn deserialize<'de, D: Deserializer<'de>>(
    d: D,
) -> std::result::Result<[Bird; BIRDS], D::Error> {
    Ok(
        <[Sample; BIRDS]>::deserialize(d)?.map(|([x, y, z], yaw, speed, climb, airborne, sing)| {
            Bird {
                pos: p(x as f32 * 0.01, POSE_DATUM + z as f32 * 0.01),
                y: y as f32 * 0.01,
                yaw: yaw as f32 / 5000.,
                speed: speed as f32 / 16.,
                climb: climb as f32 / 12.,
                airborne,
                sing,
            }
        }),
    )
}
