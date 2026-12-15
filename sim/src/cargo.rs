//! A grip is an exclusive claim on a single moving body. Only the post-solve
//! contact with the home ship can end a voyage, after survival has run.
use super::*;
use harbor::{Grip, Handling};

impl Expedition {
    pub(super) fn handle_cargo(&mut self, i: usize, action: Action) -> bool {
        let v = &mut self.view;
        let carrying = v.cargo.grip.held_by(i);
        if carrying && action == Action::Drop {
            v.cargo.grip = Grip::Free;
            return true;
        }
        if action != Action::Use {
            return carrying;
        }
        match v.handling(&self.map, i) {
            Some(Handling::Unseal) => v.crossing.lid = 1,
            Some(Handling::Opening) => (),
            Some(Handling::Lift | Handling::Reclaim) => {
                v.cargo.grip = Grip::Player(i as u8);
                v.found = true;
            }
            Some(Handling::Pass(j)) => v.cargo.grip = Grip::Player(j as u8),
            Some(Handling::Land) => v.cargo.grip = Grip::Stowing(i as u8),
            Some(Handling::Occupied | Handling::Lowering) => (),
            None => return carrying,
        }
        true
    }

    pub(super) fn release_hands(&mut self, i: usize) {
        let v = &mut self.view;
        if v.cargo.grip.held_by(i) {
            v.cargo.grip = Grip::Free;
        }
        if v.holder == Some(i as u8) {
            v.holder = None;
        }
    }

    pub(super) fn carry(&mut self) {
        let v = &mut self.view;
        let grip = v.cargo.grip;
        let item = v.cargo.item;
        let carrier = match grip {
            Grip::Player(id) | Grip::Stowing(id) => {
                let pl = v.players[id as usize];
                (pl.online && pl.life == Life::Awake).then_some(pl.body)
            }
            Grip::Resident(id) => self
                .village
                .people()
                .get(id as usize)
                .map(|person| person.body),
            _ => None,
        };
        let target = carrier.and_then(|a| {
            if item.pos.dist(a.pos) > harbor::REACH + 0.16
                || (item.y - a.y).abs() > 1.95
                || !self.map.visible(a.pos, item.pos, v, 0.75)
            {
                return None;
            }
            if matches!(grip, Grip::Stowing(_)) {
                let seat = harbor::cradle(self.map.seed, v.tick);
                return (flagship::aboard(self.map.seed, a.pos) && a.pos.dist(seat) < 1.78)
                    .then_some((seat, harbor::DECK + harbor::LIP - 0.05));
            }
            let face = forward(a.yaw);
            let hands = if matches!(grip, Grip::Resident(_)) {
                face * harbor::LOCAL_HANDS
            } else {
                face * harbor::HANDS + p(face.z, -face.x) * 0.19
            };
            // Pull around the holder's own body. A straight line from the
            // old to the new grip can intersect the capsule on a fast turn.
            let radial = item.pos - a.pos;
            let arc = (hands.yaw() - radial.yaw() + std::f32::consts::PI)
                .rem_euclid(std::f32::consts::TAU)
                - std::f32::consts::PI;
            let target = if radial.len() > harbor::RADIUS && arc.abs() > 0.68 {
                forward(radial.yaw() + arc.signum() * 0.68) * hands.len()
            } else {
                hands
            };
            Some((a.pos + target, a.y + harbor::GRIP_BASE))
        });
        if target.is_none() && grip != Grip::Secured {
            v.cargo.grip = Grip::Free;
        }
        self.bodies.guide_cargo(target);
    }

    pub(super) fn resolve_cargo(&mut self) {
        for i in 0..MAX {
            if self.view.players[i].life != Life::Awake || !self.view.players[i].online {
                self.release_hands(i);
            }
        }
        let v = &mut self.view;
        let item = self.bodies.cargo();
        v.cargo.item = item;
        if v.won || v.wipe {
            return;
        }
        // A submerged or simply misplaced relic remains where it fell. Only
        // a numerical escape through the terrain can require reinstatement.
        if !item.pos.x.is_finite()
            || !item.pos.z.is_finite()
            || !item.y.is_finite()
            || item.y < region::height(self.map.seed, item.pos.x, item.pos.z) - 1.5
        {
            self.bodies.recover_cargo(self.map.prize);
            v.cargo = harbor::Cargo {
                item: self.bodies.cargo(),
                grip: Grip::Free,
            };
            return;
        }
        if matches!(v.cargo.grip, Grip::Stowing(_)) && self.bodies.seated() {
            self.bodies.secure();
            v.cargo.grip = Grip::Secured;
            v.cargo.item = self.bodies.cargo();
            v.hold.bank(self.map.seed);
            v.won = true;
            for (pl, eligible) in v.players.iter_mut().zip(self.occupied) {
                pl.trophy |= eligible;
            }
        }
    }
    /// Occupancy belongs to this run. A trophy might predate the run.
    pub fn participated(&self, i: usize) -> bool {
        self.occupied[i]
    }
}

#[cfg(test)]
mod tests;
