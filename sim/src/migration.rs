//! Replace the old survey once, before publishing the first restored view.
//! Replay from a current checkpoint never rebuilds the Rapier scene.
use super::*;

impl Expedition {
    pub(super) fn rebuild_sites(&mut self) -> Result<()> {
        let voyage = self.version >= 8;
        if self.version < 6 {
            self.crop = DAY as u16; // Older revisions used this slot as a timer.
        }
        let revised = layout(self.map.seed, self.rules);
        let refuge = self.map.refuge;
        // The saved frame stays intact until physics can test the original
        // hull, pier and hand positions. Only unsupported yard positions use
        // this older survey convention, once, relative to their own landing.
        let modern = self.version >= 11;
        let delta = revised.refuge - refuge;
        let yard_shift = |q: P| {
            let local = q - refuge;
            let in_yard = if modern {
                local.x.abs() <= inlet::HALF.x + 8.
                    && (-harbor::HALF.z * 2. - 15. ..=inlet::HALF.z * 2.).contains(&local.z)
            } else if refuge.z > -1. {
                q.z < 8.
            } else if refuge.z > -100. {
                q.z < -28.
            } else {
                local.x.abs() < 33. && (-0.01..42.).contains(&local.z)
            };
            if in_yard { delta } else { P::default() }
        };
        self.map = revised;
        let mut next = World::new(
            &self.map,
            self.rules.grazer.mass_kg,
            self.rules.scale.weight_kg,
        );
        next.dock_at(self.view.tick);
        next.set_daylight(self.view.clock < NIGHT);
        if self.version < 4 || self.bodies.legacy_gate() {
            next.migrate_gate(self.view.gate, self.view.latched);
        } else {
            // The mill guide survived the change of survey. Only the island
            // voyage had the single daylight door used by today's works.
            next.transplant_guides(&self.bodies, voyage);
        }
        let v = &mut self.view;
        let carrier = |v: &View, village: &domain::village::Village| match v.cargo.grip {
            harbor::Grip::Player(i) | harbor::Grip::Stowing(i) => Some(v.players[i as usize].body),
            harbor::Grip::Resident(i) => Some(village.people()[i as usize].body),
            _ => None,
        };
        let prior = carrier(v, &self.village);
        if modern {
            // Changes to the catalogue can leave the same town in place.
            // Never apply the old inland-market translation a second time.
            self.village.resurvey_at(&self.map, delta)?;
            self.flock.resurvey_at(&self.map, delta);
        } else {
            if self.version >= 9 {
                self.village.resurvey_v9(&self.map)?;
            }
            if self.version >= 4 {
                self.flock.resurvey(&self.map);
            }
        }
        let mut sites = next.sites(&self.bodies, &self.map, voyage);
        sites.set_yard_shift(&yard_shift);
        let actors = v
            .players
            .iter_mut()
            .enumerate()
            .filter(|(i, _)| self.occupied[*i])
            .map(|(i, pl)| (i, pl.online && pl.life != Life::Dead, &mut pl.body))
            .chain([
                (WEIGHT, v.barrel.alive, &mut v.barrel),
                (GRAZER, v.goat.alive, &mut v.goat),
                (STALKER, v.hunter.alive, &mut v.hunter),
            ]);
        sites.actors(actors)?;
        if let Some(apple) = &mut v.apple {
            *apple = sites.fruit(*apple, voyage)?;
        }
        if voyage {
            let poses = prior.zip(carrier(v, &self.village));
            v.cargo.item = sites.cargo(v.cargo.item, poses)?;
            if v.cargo.grip == harbor::Grip::Secured {
                next.secure();
            }
        } else {
            // The old boolean seal had no physical body, owner or new claim.
            // Leave existing trophies, run and participant records alone.
            v.won = false;
            v.found = false;
            v.cargo = harbor::Cargo {
                item: next.cargo(),
                grip: harbor::Grip::Free,
            };
        }
        self.bodies = next;
        Ok(())
    }
}

#[cfg(test)]
mod tests;
