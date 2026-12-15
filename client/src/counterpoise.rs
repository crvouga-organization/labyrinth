//! The ebb scales. Both towers use the same sheave and guide dimensions.
//! Survey coordinates are converted to Bevy -Z once, at the moving pivot.
//! The visible winch has no local clock, command state or puzzle logic.
use super::paint::{
    Paint, Vec3, X, Y, v,
    winch::{self, HEAD, HOOK, Piece, R, SHOE, Tower},
};
use bevy::prelude::{Quat, Transform};
use std::f32::consts::FRAC_PI_2;
use wire::valley::lock::{State, site};
#[cfg(test)]
mod tests;

#[derive(Clone, Copy, Debug)]
pub(super) struct Part(Tower, Piece);

impl Part {
    pub(super) fn pose(self, seed: u64, state: &State) -> Transform {
        let Self(tower, piece) = self;
        let s = site(seed);
        let p = tower.portal(s);
        let lift = if tower.spur {
            state.shortcut_lift
        } else {
            state.lift
        };
        let side = tower.side;
        let wheel = tower.wheel(p);
        let mut turn = 0.;
        let mut scale = Vec3::ONE;
        // Both ends of a taut line travel the same distance. The visible
        // falls change length only between the two eyes and the tangents.
        let q = match piece {
            Piece::Frame => Vec3::ZERO,
            Piece::Shutter => Y * lift,
            Piece::Wheel => {
                turn = -side * lift / R;
                wheel
            }
            Piece::Weight => wheel + X * (side * R) - Y * (HEAD - HOOK + lift),
            Piece::Rope(weight) => {
                let dx = if weight { R } else { -R };
                let end = if weight { HOOK - lift } else { SHOE + lift };
                scale.y = HEAD - end;
                wheel + X * (side * dx)
            }
            Piece::Pawl => {
                let engaged = state.caught != tower.spur;
                turn = if engaged { 0. } else { side * FRAC_PI_2 };
                tower.dog(p)
            }
            Piece::Sled => {
                let a = state.ballast;
                return Transform::from_xyz(a.pos.x, a.y, -a.pos.z);
            }
            Piece::Gauge => {
                turn = winch::deflection(state.load);
                tower.gauge(s)
            }
        };
        let yaw = Quat::from_rotation_y(-p.outward.yaw());
        Transform {
            translation: v(p.center.x, p.base, -p.center.z) + yaw * v(q.x, q.y, -q.z),
            rotation: yaw * Quat::from_rotation_z(turn),
            scale,
        }
    }
}

pub(super) fn build(seed: u64) -> Vec<(Paint, Part)> {
    let body = wire::content::read(
        "winch",
        include_bytes!("../../content/current/winch.pack"),
        winch::MAGIC,
        winch::LIMIT,
    )
    .expect("verify winch.pack");
    winch::read(&body, seed)
        .expect("invalid weighing gear")
        .into_iter()
        .map(|(mesh, t, p)| (mesh, Part(t, p)))
        .collect()
}
