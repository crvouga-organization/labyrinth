//! The road, waterline, quay and arriving vessel share one survey in metres.
//! The boat's origin is the middle of its deck, forward is positive z.
use super::{Actor, Block, COUNTRY, HZ, P, p};
use serde::{Deserialize, Serialize};

pub const DECK: f32 = -5.44;
pub const SEA: f32 = DECK - 0.74;
pub const BERTH: P = p(-4., -91. - COUNTRY);
pub const BEACON: P = p(7.4, -75. - COUNTRY);
pub const LIGHT: f32 = 16.8;
pub const HALF: P = p(2.04, 4.5);
pub const PIER: Block = Block {
    center: p(BERTH.x, BERTH.z + HALF.z + 7.25),
    half: p(1.55, 7.25),
    top: DECK,
};
pub const ARRIVAL: u64 = 9 * HZ as u64;
pub const SOCKET: P = p(0.84, 2.05);
pub const LIP: f32 = 0.115;
pub const RADIUS: f32 = 0.30;
pub const HALF_HEIGHT: f32 = 0.33;
pub const MASS: f32 = 16.;
pub const REACH: f32 = 1.9;
pub const HANDS: f32 = 0.89;
pub const LOCAL_HANDS: f32 = 0.66;
pub const GRIP_BASE: f32 = 0.71;

pub fn boat(tick: u64) -> P {
    // Quadratic deceleration to a dead stop alongside the landing.
    let remaining = 1. - tick.min(ARRIVAL) as f32 / ARRIVAL as f32;
    BERTH - p(0., 27. * remaining * remaining)
}
pub fn aboard(at: P, origin: P) -> bool {
    let q = at - origin;
    q.x.abs() <= HALF.x && q.z.abs() <= HALF.z
}
pub fn seat(slot: usize, tick: u64) -> P {
    let x = if slot.is_multiple_of(2) { -0.47 } else { 0.79 };
    boat(tick) + p(x, -0.90 - 1.55 * (slot / 2) as f32)
}
/// Relative displacement matters on a moving deck, from balance to footfalls.
pub fn deck_motion(a: Actor, from: u64, to: u64) -> P {
    if from < ARRIVAL && (a.y - DECK).abs() < 0.2 && aboard(a.pos, boat(from)) {
        boat(to) - boat(from)
    } else {
        P::default()
    }
}
pub fn cradle(tick: u64) -> P {
    boat(tick) + SOCKET
}
pub fn water(q: P) -> bool {
    q.z < -71. - COUNTRY
}

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Serialize, Deserialize)]
pub enum Grip {
    #[default]
    Free,
    Player(u8),
    Resident(u8),
    /// The sailor still has to guide the object into its seat.
    Stowing(u8),
    Secured,
}
impl Grip {
    pub fn held_by(self, i: usize) -> bool {
        matches!(self, Self::Player(id) | Self::Stowing(id) if id as usize == i)
    }
}

#[derive(Clone, Copy, Debug, Default, Serialize, Deserialize)]
pub struct Cargo {
    /// Actor.y denotes the bottom, as for other physical bodies.
    pub item: Actor,
    pub grip: Grip,
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn deck_meets_the_pier_with_room_to_pass_the_cradle() {
        assert_eq!(PIER.center.z - PIER.half.z, BERTH.z + HALF.z);
        assert!(SOCKET.x > RADIUS + 0.31);
        for i in 0..4 {
            assert!(aboard(seat(i, 0), boat(0)));
        }
        assert_eq!(boat(ARRIVAL), BERTH);
        assert_eq!(boat(u64::MAX), BERTH);
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Handling {
    Lift,
    Reclaim,
    Pass(usize),
    Land,
    Lowering,
    Occupied,
}
/// One physical reach test for residents and travelers. Actor.y is the
/// foot of its body. Match the grip and object's centre across a slope.
pub fn reachable(
    map: &super::Layout,
    view: &super::View,
    who: Actor,
    object: Actor,
    limit: f32,
) -> bool {
    object.alive
        && who
            .pos
            .dist(object.pos)
            .hypot(who.y + 0.8 - (object.y + HALF_HEIGHT))
            < limit
        && map.unobstructed(who.pos, object.pos, view.gate, view.doors, 0.70)
}

impl super::View {
    /// One answer for the hand prompt and the server. The object and both
    /// hands must be accessible. A distant teammate cannot summon the cargo.
    pub fn handling(&self, m: &super::Layout, i: usize) -> Option<Handling> {
        use super::{Life, forward};
        let g = self.cargo.grip;
        let pl = &self.players[i];
        if !pl.online
            || pl.life != Life::Awake
            || self.holder == Some(i as u8)
            || self.won
            || self.wipe
        {
            return None;
        }
        let a = pl.body;
        let object = self.cargo.item;
        let visible = |p: P, q: P| m.unobstructed(p, q, self.gate, self.doors, 0.70);
        let facing = |q: P| (q - a.pos).unit().dot(forward(a.yaw));
        let reachable = |who: Actor| reachable(m, self, who, object, REACH);
        if g.held_by(i) {
            if matches!(g, Grip::Stowing(_)) {
                return Some(Handling::Lowering);
            }
            let seat = cradle(self.tick);
            if aboard(a.pos, boat(self.tick))
                && (a.y - DECK).abs() < 0.34
                && a.pos.dist(seat) < 1.65
                && object.pos.dist(seat) < 1.45
                && facing(seat) > 0.15
            {
                return Some(Handling::Land);
            }
            return Some(
                self.players
                    .iter()
                    .enumerate()
                    .filter(|(j, b)| {
                        *j != i
                            && b.online
                            && b.life == Life::Awake
                            && self.holder != Some(*j as u8)
                            && a.pos.dist(b.body.pos) < REACH
                            && facing(b.body.pos) > 0.72
                            && reachable(b.body)
                            && visible(a.pos, b.body.pos)
                    })
                    .max_by(|(_, l), (_, r)| facing(l.body.pos).total_cmp(&facing(r.body.pos)))
                    .map_or(Handling::Occupied, |(j, _)| Handling::Pass(j)),
            );
        }
        if !reachable(a) || facing(object.pos) < -0.12 {
            return None;
        }
        match g {
            Grip::Free => Some(Handling::Lift),
            Grip::Resident(_) => Some(Handling::Reclaim),
            _ => None,
        }
    }
}
