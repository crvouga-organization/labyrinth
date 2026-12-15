//! The ebb scales. Both towers use the same sheave and guide dimensions.
//! Survey coordinates are converted to Bevy -Z once, at the moving pivot.
//! The visible winch has no local clock, command state or puzzle logic.
use super::paint::{Paint, Vec3, X, Y, Z, tint, v};
use bevy::prelude::{Quat, Transform};
use std::f32::consts::{FRAC_PI_2, PI, TAU};
use wire::valley::{
    self, Portal,
    lock::{
        DEPTH, HEIGHT, LIFT, PAN, PAN_TOP, PRELOAD_KG, RATE, ROLL, RUN, STOP, Site, State, site,
    },
};

mod bronze;
mod court;
#[cfg(test)]
mod tests;
mod tower;

const INK: u32 = 0x212329;
const IRON: u32 = 0x394646;
const RED: u32 = 0x8f4c2f;
const PENNY: u32 = 0xcf844c;
const LIP: u32 = 0xffcd7e;
const SEA: u32 = 0x2e6964;
const SALT: u32 = 0x75a88c;
const FIBRE: u32 = 0xa6794b;
const R: f32 = 0.65;
const HEAD: f32 = HEIGHT + LIFT + 1.22;
const SHOE: f32 = HEIGHT - 0.12;
const HOOK: f32 = HEAD - 0.66;
const TOOTH: f32 = 0.155;
const DOG_ARM: f32 = 0.54;
const DIAL: f32 = 0.82;

#[derive(Clone, Copy, Debug)]
struct Tower {
    spur: bool,
    side: f32,
    depth: f32,
}

impl Tower {
    fn survey(seed: u64, s: Site, spur: bool) -> Self {
        let p = if spur { s.shortcut } else { s.gate };
        // Seat the trunnions just beyond the actual jambs of each course.
        // No wall search is needed to animate these parts.
        let depth = valley::walls(seed)
            .iter()
            .filter_map(|r| {
                let (along, side) = p.offset(r.center);
                let (u, w) = if p.outward.x == 0. {
                    (r.half.x, r.half.z)
                } else {
                    (r.half.z, r.half.x)
                };
                ((side - p.half_width).abs() <= u + 0.02 && along.abs() <= w + 0.02)
                    .then_some(w + along.abs())
            })
            .fold(0.94_f32, f32::max);
        let side = (s.plate.x - s.gate.center.x).signum() * if spur { -1. } else { 1. };
        Self { spur, side, depth }
    }

    fn portal(self, s: Site) -> Portal {
        if self.spur { s.shortcut } else { s.gate }
    }
    fn wheel(self, p: Portal) -> Vec3 {
        v(self.side * p.half_width, HEAD, -self.depth - 0.35)
    }
    fn dog(self, p: Portal) -> Vec3 {
        let pin = if self.spur {
            HEIGHT + TOOTH * 0.5
        } else {
            LIFT - TOOTH * 0.5
        };
        v(-self.side * (p.half_width + 0.13), pin, -self.depth - 0.17)
    }
    fn gauge(self, s: Site) -> Vec3 {
        // Hang the dial just clear of the winch riser, where someone
        // standing on the scale can see the needle and grille together.
        let x = s.gate.half_width + R + 0.51 + DIAL + 0.12;
        v(x * self.side, 1.74, -self.depth - 0.35)
    }
}

#[derive(Clone, Copy, Debug)]
enum Piece {
    Frame,
    Shutter,
    Wheel,
    Weight,
    Rope(bool),
    Pawl,
    Sled,
    Gauge,
}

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
                turn = bronze::deflection(state.load);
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
    let s = site(seed);
    let mut parts = Vec::with_capacity(16);
    for spur in [false, true] {
        let t = Tower::survey(seed, s, spur);
        let p = t.portal(s);
        let mut b = tower::frame(t, p);
        let mut add = |piece, paint| parts.push((paint, Part(t, piece)));
        if !spur {
            court::build(&mut b, t, s);
            add(Piece::Gauge, bronze::needle());
            add(Piece::Sled, court::ballast());
        }
        add(Piece::Frame, b);
        add(Piece::Shutter, tower::shutter(t, p));
        add(Piece::Wheel, bronze::wheel());
        add(Piece::Pawl, bronze::pawl(t));
        add(Piece::Weight, tower::weight(spur));
        for end in [false, true] {
            let mut line = Paint::default();
            line.spar(Vec3::ZERO, -Y, 0.036, 0.036, FIBRE, 6);
            add(Piece::Rope(end), line);
        }
    }
    parts
}
