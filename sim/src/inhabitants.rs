use super::*;

// Survival runs after physics has already populated this tick's view.
fn place_actor(bodies: &mut World, id: usize, actor: &mut Actor, enabled: bool) {
    bodies.place(id, actor.pos, enabled);
    *actor = bodies.read(id, actor.yaw);
}

fn seek(b: &mut World, id: usize, a: &mut Actor, target: P, speed: f32) {
    let d = target - a.pos;
    if d.len() > 0.16 {
        a.yaw = d.yaw();
        b.drive(id, d.unit() * speed.min(d.len() * 5.))
    } else {
        b.drive(id, P::default())
    }
}
impl Expedition {
    pub(super) fn decide(&mut self, noise: u8) {
        let m = &self.map;
        let v = &mut self.view;
        if v.goat.alive {
            let g = self.rules.grazer;
            self.fear = if noise >= g.flees_db {
                HZ as u16 * 5
            } else {
                self.fear.saturating_sub(1)
            };
            v.scared = self.fear > 0;
            let fruit = v
                .apple
                .filter(|q| m.clear_at(v.goat.pos, *q, v.gate, 0.42))
                .map(|q| (q, self.rules.food.scent_m));
            let home = if v.clock < DUSK && !v.scared && (v.tick / 300) % 2 == 1 {
                m.pen + p(-m.side * 1.25, -2.)
            } else {
                m.pen
            };
            let goal = domain::forage(
                g,
                v.goat.pos,
                home,
                fruit,
                if v.scared { 100 } else { 0 },
                v.clock >= DUSK,
            );
            // Leave space for the muzzle to reach the fruit.
            v.feeding = fruit.is_some_and(|(q, _)| q == goal && q.dist(v.goat.pos) < 0.54);
            let target = if v.feeding { v.goat.pos } else { goal };
            seek(
                &mut self.bodies,
                GRAZER,
                &mut v.goat,
                target,
                g.speed_mps * if v.scared { 1.6 } else { 1. },
            );
        }
        if v.hunter.alive {
            let mut target = m.den;
            if v.clock >= NIGHT {
                target = p(0., 32.);
                if let Some(pl) = v
                    .players
                    .iter()
                    .filter(|pl| {
                        pl.online
                            && pl.life == Life::Awake
                            && pl.body.pos.z > 24.
                            && m.clear(v.hunter.pos, pl.body.pos, v.gate)
                    })
                    .min_by(|a, b| {
                        a.body
                            .pos
                            .dist(v.hunter.pos)
                            .total_cmp(&b.body.pos.dist(v.hunter.pos))
                    })
                {
                    target = pl.body.pos;
                }
            }
            seek(&mut self.bodies, STALKER, &mut v.hunter, target, 2.6);
        }
    }
    pub(super) fn survival(&mut self) {
        let v = &mut self.view;
        // Only a trapped capsule has its centre under the low gate and its
        // feet driven 30 cm through the slab. Glancing contacts are safe.
        for (id, actor) in [(GRAZER, &mut v.goat), (STALKER, &mut v.hunter)] {
            if actor.alive
                && v.gate < 0.4
                && actor.pos.x.abs() < 1.8
                && (actor.pos.z - GATE).abs() < 0.19
                && actor.y < height(GATE) - 0.3
            {
                place_actor(&mut self.bodies, id, actor, false);
            }
        }
        if !v.goat.alive {
            v.feeding = false;
            v.scared = false;
            self.fear = 0;
        }
        let mut awake = 0;
        let mut sleeping = 0;
        let mut offline_survivor = false;
        for (i, pl) in v.players.iter_mut().enumerate() {
            if !pl.online {
                offline_survivor |= self.occupied[i] && pl.life != Life::Dead;
                continue;
            }
            if pl.life == Life::Awake
                && v.clock >= NIGHT
                && v.hunter.alive
                && pl.body.pos.dist(v.hunter.pos) < 1.05
            {
                pl.life = Life::Down;
                self.bleed[i] = HZ as u16 * 20;
            }
            if pl.life == Life::Down {
                self.bleed[i] = self.bleed[i].saturating_sub(1);
                if self.bleed[i] == 0 {
                    pl.life = Life::Dead;
                    place_actor(&mut self.bodies, i, &mut pl.body, false)
                }
            }
            match pl.life {
                Life::Awake | Life::Down => awake += 1,
                Life::Asleep => sleeping += 1,
                _ => {}
            }
        }
        if awake + sleeping == 0 && !offline_survivor {
            v.wipe = true;
            return;
        }
        if v.clock == 0 || (awake == 0 && sleeping > 0) {
            v.clock = 0;
            for (i, pl) in v.players.iter_mut().enumerate() {
                if pl.life == Life::Dead {
                    pl.body.pos = START + p(i as f32 * 0.8, 0.);
                    place_actor(&mut self.bodies, i, &mut pl.body, pl.online)
                }
                pl.life = Life::Awake;
            }
        }
    }
}

#[cfg(test)]
mod tests;
