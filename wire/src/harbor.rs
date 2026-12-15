//! The road, waterline, quay and arriving vessel share one survey in metres.
//! The boat's origin is the middle of its deck, forward is positive z.
use super::{Actor, Block, HZ, P, inlet, p};
use serde::{Deserialize, Serialize};

pub const DECK: f32 = -5.44;
pub const SEA: f32 = DECK - 0.74;
/// Lantern height above the measured base of the headland.
pub const LIGHT: f32 = 16.8;
pub const HALF: P = p(2.04, 4.5);
pub const PIER_HALF: P = p(1.55, 7.25);

pub fn pier(seed: u64) -> Block {
    Block {
        center: inlet::site(seed).landing - p(0., PIER_HALF.z),
        half: PIER_HALF,
        top: DECK,
    }
}
pub fn berth(seed: u64) -> P {
    pier(seed).center - p(0., PIER_HALF.z + HALF.z)
}
pub fn beacon(seed: u64) -> P {
    inlet::site(seed).beacon
}
pub fn light_height(seed: u64) -> f32 {
    let q = beacon(seed);
    super::region::height(seed, q.x, q.z) + LIGHT
}
pub const ARRIVAL: u64 = 9 * HZ as u64;
/// Mast on the launch, offset from the central cargo passage.
pub const MAST: P = p(-1.12, -3.15);
pub const MAST_RADIUS: f32 = 0.172;
pub const LAUNCH_RUN: f32 = 27.;
pub const LIP: f32 = 0.115;
pub const RADIUS: f32 = 0.30;
pub const HALF_HEIGHT: f32 = 0.33;
pub const MASS: f32 = 16.;
pub const REACH: f32 = 1.9;
pub const HANDS: f32 = 0.89;
pub const LOCAL_HANDS: f32 = 0.66;
pub const GRIP_BASE: f32 = 0.71;

pub fn boat(seed: u64, tick: u64) -> P {
    // Ease off both ends with zero relative speed across either gangway.
    let t = tick.min(ARRIVAL) as f32 / ARRIVAL as f32;
    berth(seed) - p(0., LAUNCH_RUN * (1. - t * t * (3. - 2. * t)))
}
pub fn aboard(at: P, origin: P) -> bool {
    let q = at - origin;
    q.x.abs() <= HALF.x && q.z.abs() <= HALF.z
}
pub fn seat(seed: u64, slot: usize, tick: u64) -> P {
    let x = if slot.is_multiple_of(2) { -0.47 } else { 0.79 };
    boat(seed, tick) + p(x, -0.90 - 1.55 * (slot / 2) as f32)
}
/// Only the home ship can bank a prize. The old time argument is
/// accepted here for stored voyage fixtures.
pub fn cradle(seed: u64, _tick: u64) -> P {
    crate::flagship::cradle(seed)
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
        for &seed in crate::worlds::installed() {
            let pier = pier(seed);
            let berth = berth(seed);
            assert_eq!(pier.center.z - pier.half.z, berth.z + HALF.z);
            assert_eq!(pier.center + p(0., pier.half.z), inlet::site(seed).landing);
            assert!(crate::flagship::SOCKET.x > RADIUS + 0.31);
            for i in 0..4 {
                assert!(aboard(seat(seed, i, 0), boat(seed, 0)));
            }
            assert_eq!(boat(seed, ARRIVAL), berth);
            assert_eq!(boat(seed, u64::MAX), berth);
        }
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Handling {
    Unseal,
    Opening,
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
        && map.visible(who.pos, object.pos, view, 0.70)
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
        let visible = |p: P, q: P| m.visible(p, q, self, 0.70);
        let facing = |q: P| (q - a.pos).unit().dot(forward(a.yaw));
        let reachable = |who: Actor| reachable(m, self, who, object, REACH);
        if g.held_by(i) {
            if matches!(g, Grip::Stowing(_)) {
                return Some(Handling::Lowering);
            }
            let seat = cradle(m.seed, self.tick);
            if crate::flagship::aboard(m.seed, a.pos)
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
            Grip::Free if !self.crossing.open() && !self.found && object.pos.dist(m.prize) < 1. => {
                Some(if self.crossing.lid == 0 {
                    Handling::Unseal
                } else {
                    Handling::Opening
                })
            }
            Grip::Free => Some(Handling::Lift),
            Grip::Resident(_) => Some(Handling::Reclaim),
            _ => None,
        }
    }
}
