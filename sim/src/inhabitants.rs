use super::*;

// Survival runs after physics has already populated this tick's view.
fn place_actor(bodies: &mut World, id: usize, actor: &mut Actor, enabled: bool) {
    bodies.place(id, actor.pos, enabled);
    *actor = bodies.read(id, actor.yaw);
}

fn seek(b: &mut World, id: usize, a: &mut Actor, target: P, speed: f32, alarmed: bool) {
    let d = target - a.pos;
    let distance = d.len();
    if distance < 0.01 {
        b.drive(id, P::default());
        return;
    }
    // Turn the shoulders before pushing off. Near the mark, shorten the
    // final step and let the muzzle keep following a sound or scent.
    let arc = (d.yaw() - a.yaw + std::f32::consts::PI).rem_euclid(std::f32::consts::TAU)
        - std::f32::consts::PI;
    let rate = if alarmed {
        7.
    } else if speed == 0. {
        3.2
    } else if speed < 1. {
        1.35
    } else {
        5.2
    };
    let turn = rate / HZ as f32;
    a.yaw = (a.yaw + arc.clamp(-turn, turn)).rem_euclid(std::f32::consts::TAU);
    let facing = forward(a.yaw);
    let aligned = ((facing.dot(d.unit()) - 0.55) / 0.45).clamp(0., 1.);
    let pace = if distance > 0.14 {
        speed.min(distance * 5.)
    } else {
        0.
    };
    // An alarm can start with a backwards bound. The body still takes
    // time to turn and all displacement is resolved by the same contacts.
    let velocity = if alarmed {
        d.unit() * pace
    } else {
        (facing + d.unit()).unit() * (pace * aligned)
    };
    b.drive(id, velocity);
}
impl Expedition {
    pub(super) fn decide(&mut self, noise: u8) {
        let m = &self.map;
        let v = &mut self.view;
        let evening = v.clock >= DUSK;
        let goat = v.goat;
        let hunter = v.hunter;
        // The caller has already measured sound at the pen. It conveys
        // nothing to the hunter across the court. Close footsteps can
        // draw either animal's attention from behind, within clear air.
        let notice = |v: &View, animal: Actor, range: f32, field: f32, height: f32| {
            let facing = forward(animal.yaw);
            v.players
                .iter()
                .filter(|p| p.online && p.life == Life::Awake && p.body.alive)
                .map(|p| p.body)
                .filter(|body| {
                    let d = body.pos - animal.pos;
                    let r = d.len();
                    r < range
                        && (r < 1.8 || body.moving && r < 4. || d.dot(facing) > field * r)
                        && m.visible(animal.pos, body.pos, v, height)
                })
                .min_by(|a, b| a.pos.dist(animal.pos).total_cmp(&b.pos.dist(animal.pos)))
        };
        // Keep the animal's momentum where there is room to plant its
        // feet. At an edge, favour a turn into open ground near shelter.
        // The actual position and heading remember its last choice.
        let range = |v: &View, animal: Actor, centre: P, radius: f32, clearance: f32| {
            let mut best = f32::NEG_INFINITY;
            let mut target = animal.pos;
            let nose = forward(animal.yaw);
            let reach = (radius * 0.5).min(1.45);
            for turn in [
                0.,
                0.55,
                -0.55,
                1.1,
                -1.1,
                1.7,
                -1.7,
                2.4,
                -2.4,
                std::f32::consts::PI,
            ] {
                let dir = forward(animal.yaw + m.side * turn);
                let q = animal.pos + dir * reach;
                let excess = (q.dist(centre) - radius * 0.72).max(0.) / reach;
                let score = nose.dot(dir) - 2.4 * excess;
                if score <= best
                    || m.blocks.iter().any(|b| b.contains(q, clearance))
                    || v.barrel.alive && q.dist(v.barrel.pos) < clearance + 0.52
                    || !m.visible(animal.pos, q, v, 0.8)
                {
                    continue;
                }
                best = score;
                target = q;
            }
            target
        };
        let court = (m.den + m.pen) * 0.5;
        let hunter_sees = notice(v, hunter, if evening { 24. } else { 11. }, -0.12, 1.08);
        let between = hunter.pos.dist(goat.pos);
        let grazer_heading = forward(goat.yaw).dot(hunter.pos - goat.pos);
        let hunter_heading = forward(hunter.yaw).dot(goat.pos - hunter.pos);
        let grazing_toward = goat.moving && grazer_heading > 0.6 * between;
        let closing = hunter.moving && hunter_heading > 0.8 * between;
        let in_sight = goat.alive
            && hunter.alive
            && (between < m.width || grazing_toward || closing)
            && between < 2. * m.width
            && m.visible(hunter.pos, goat.pos, v, 0.8);
        let nearby = in_sight && between < m.width;
        if v.goat.alive {
            let g = self.rules.grazer;
            let ear = if noise > 0 && noise >= g.flees_db.saturating_sub(24) {
                -1.01
            } else {
                -0.85
            };
            let visitor = notice(v, goat, 7., ear, 0.8);
            // A hand taking food from under the muzzle makes the animal
            // give way. Losing sight of fruit behind a wall is different.
            let snatched = v.feeding
                && v.apple.is_none()
                && visitor.is_some_and(|person| person.pos.dist(goat.pos) < 2.5);
            let approaching = nearby
                && evening
                && hunter.moving
                && between < 5.5
                && hunter_heading > 0.45 * between;
            self.fear = if noise >= g.flees_db || approaching {
                HZ as u16 * 5
            } else if snatched {
                HZ as u16 * 2
            } else {
                self.fear.saturating_sub(1)
            };
            v.scared = self.fear > 0;
            let fruit = v
                .apple
                .filter(|q| v.goat.pos.dist(*q) <= self.rules.food.scent_m)
                .filter(|q| m.visible(v.goat.pos, *q, v, 0.42))
                .map(|q| (q, self.rules.food.scent_m));
            let goal = domain::forage(
                g,
                goat.pos,
                m.pen,
                fruit,
                if v.scared { g.flees_db } else { noise },
                evening,
            );
            let eating = !v.scared && !evening && fruit.is_some_and(|(q, _)| q == goal);
            let watch = visitor
                .map(|body| body.pos)
                .or_else(|| nearby.then_some(hunter.pos));
            let feeding = eating && goal.dist(goat.pos) < 0.54;
            let (target, pace) = if eating {
                (goal, if feeding { 0. } else { g.speed_mps })
            } else if v.scared || evening || watch.is_some() {
                if goat.pos.dist(m.pen) < 0.18 {
                    (watch.unwrap_or(court), 0.)
                } else {
                    (m.pen, g.speed_mps * if v.scared { 1.6 } else { 1. })
                }
            } else if in_sight && closing && !grazing_toward && grazer_heading > -0.85 * between {
                // A distant approach interrupts browsing. Only a close,
                // active threat is enough to send the grazer running.
                (hunter.pos, 0.)
            } else {
                let pasture = m.pen + p(-m.side * 0.45, -0.85);
                (
                    range(v, goat, pasture, m.width * 0.19, 0.42),
                    g.speed_mps * 0.30,
                )
            };
            v.feeding = feeding;
            seek(
                &mut self.bodies,
                GRAZER,
                &mut v.goat,
                target,
                pace,
                v.scared,
            );
        }
        if v.hunter.alive {
            let (target, pace) = if evening {
                if let Some(prey) = hunter_sees {
                    (prey.pos, 2.6)
                } else if nearby && goat.moving && between > 3.5 {
                    (goat.pos, 1.45)
                } else if hunter.pos.z + 0.4 + 0.38 > GATE && m.visible(hunter.pos, court, v, 1.08)
                {
                    // Bound through the exposed opening until the whole
                    // body clears it (40 cm half depth, 38 cm radius).
                    (court, 3.6)
                } else {
                    let grounds = m.den + (court - m.den) * 0.78;
                    // Leave a faster gait in reserve for pursuit.
                    (range(v, hunter, grounds, m.width * 0.35, 0.52), 2.05)
                }
            } else if hunter.pos.dist(m.den) > m.width * 0.24 || hunter_sees.is_some() {
                if hunter.pos.dist(m.den) < 0.18 {
                    (hunter_sees.map_or(court, |body| body.pos), 0.)
                } else {
                    (m.den, 2.6)
                }
            } else if in_sight && grazing_toward && hunter_heading > -0.12 * between {
                (goat.pos, 0.)
            } else {
                let shelter = m.den + (court - m.den) * 0.10;
                (range(v, hunter, shelter, m.width * 0.16, 0.52), 0.52)
            };
            seek(
                &mut self.bodies,
                STALKER,
                &mut v.hunter,
                target,
                pace,
                false,
            );
        }
    }
    pub(super) fn survival(&mut self) {
        let v = &mut self.view;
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
        if !v.won && awake + sleeping == 0 && !offline_survivor {
            v.wipe = true;
            return;
        }
        if v.clock == 0 || (awake == 0 && sleeping > 0) {
            v.clock = 0;
            for (i, pl) in v.players.iter_mut().enumerate() {
                if pl.life == Life::Dead {
                    // Wake at the berth side of the landing. Alternating
                    // banks leave the pier edges clear even for four people.
                    let side = [0., -0.8, 0.8, 0.][i];
                    pl.body.pos = self.map.refuge + p(side, if i == 3 { -0.9 } else { 0. });
                    place_actor(&mut self.bodies, i, &mut pl.body, pl.online)
                }
                pl.life = Life::Awake;
            }
        }
    }
}

#[cfg(test)]
mod movement;
#[cfg(test)]
mod tests;
