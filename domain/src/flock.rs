//! Market birds feed on scattered grain. Every bird observes the same previous
//! flock, so a disturbance cannot propagate across the group in a single tick.
use serde::{Deserialize, Serialize};
use wire::*;

const DT: f32 = 1. / HZ as f32;
const HOP: u16 = 8;

#[derive(Serialize, Deserialize)]
pub struct Flock {
    birds: [Bird; BIRDS],
    habits: [Habit; BIRDS],
}

#[derive(Serialize, Deserialize)]
struct Habit {
    random: u64,
    wait: u16,
    flight: u16,
    height: f32,
    patch: P,
}

impl Habit {
    fn draw(&mut self, choices: u16) -> u16 {
        self.random = stream(self.random, 91);
        (self.random % choices as u64) as u16
    }

    fn patch(&mut self) {
        // Fallen grain either side of the lane, between the stalls and well.
        self.patch = terrain::WELL
            + p(
                -4.32 + self.draw(300) as f32 * 0.01,
                -4.2 + self.draw(940) as f32 * 0.01,
            );
    }
}

impl Flock {
    pub fn new(seed: u64) -> Self {
        let mut habits = std::array::from_fn(|i| Habit {
            random: stream(seed, 831 + i as u64),
            wait: 0,
            flight: 0,
            height: 0.,
            patch: P::default(),
        });
        let birds = std::array::from_fn(|i| {
            let h = &mut habits[i];
            h.patch();
            h.wait = HOP + h.draw(48);
            let yaw = h.draw(628) as f32 * 0.01;
            let offset = forward(i as f32 * 2.4) * (0.37 + i as f32 * 0.128);
            let pos = terrain::WELL + p(-2.84, 0.1) + offset;
            Bird {
                pos,
                y: ground(pos.x, pos.z),
                yaw,
                ..Bird::default()
            }
        });
        Self { birds, habits }
    }

    pub fn birds(&self) -> [Bird; BIRDS] {
        self.birds
    }

    pub fn step(
        &mut self,
        map: &Layout,
        v: &View,
        people: &[Resident; RESIDENTS],
        callers: [bool; MAX],
    ) {
        let old = self.birds;
        for (i, (bird, h)) in self.birds.iter_mut().zip(&mut self.habits).enumerate() {
            bird.sing = false;
            let mut danger = P::default();
            let clearance = bird.y - ground(bird.pos.x, bird.pos.z);
            let mut avoid = |actor: Actor, loud: bool| {
                if !loud && clearance > 1.6 {
                    return;
                }
                let away = bird.pos - actor.pos;
                let distance = away.len();
                let radius = if loud {
                    7.
                } else if actor.moving {
                    1.32
                } else {
                    0.48
                };
                if distance < radius && map.clear_at(bird.pos, actor.pos, v.gate, 0.5) {
                    let direction = if distance > 0.001 {
                        away.unit()
                    } else {
                        forward(bird.yaw)
                    };
                    danger = danger + direction * (1. - distance / radius);
                }
            };
            for (player, call) in v.players.iter().zip(callers) {
                if player.online && player.life == Life::Awake {
                    avoid(player.body, call || player.voice >= 65);
                }
            }
            for person in people {
                if person.body.alive {
                    avoid(person.body, false);
                }
            }

            let mut separation = P::default();
            let mut cohesion = P::default();
            let mut alignment = P::default();
            let mut count = 0.;
            for (j, b) in old.iter().enumerate() {
                let delta = b.pos - bird.pos;
                let d = delta.len();
                if i == j || d > 4.8 || (bird.y - b.y).abs() > 1.35 {
                    continue;
                }
                if d < 0.86 {
                    separation = separation - delta.unit() * (1. - d / 0.86);
                }
                if b.airborne && b.climb > 2. && d < 0.96 && !bird.airborne {
                    danger = danger - delta.unit() * 0.28;
                }
                if b.airborne == bird.airborne {
                    cohesion = cohesion + delta;
                    alignment = alignment + forward(b.yaw) * b.speed;
                    count += 1.;
                }
            }
            let flock = if count > 0. {
                (cohesion * 0.26 + alignment * 0.24) * (1. / count)
            } else {
                P::default()
            };
            let scared = danger.len() > 0.001;
            if !bird.airborne && (scared || h.wait == 0 && h.draw(17) == 0) {
                h.patch();
                h.flight = 27 + h.draw(40);
                h.height = 1.94 + h.draw(122) as f32 * 0.01;
                bird.airborne = true;
                bird.climb = 3.25;
            }
            if h.flight > 0 && bird.pos.dist(h.patch) < 0.7 {
                h.patch();
            }
            let mut steer = (h.patch - bird.pos).unit() + separation * 2.6 + flock;
            if bird.airborne {
                if scared {
                    h.flight = h.flight.max(22);
                    steer = steer + danger.unit() * 3.1;
                }
                h.flight = h.flight.saturating_sub(1);
                let speed = if h.flight > 0 {
                    3.65
                } else {
                    (clearance * 2.).clamp(0.45, 3.)
                };
                let desired = steer.unit() * speed;
                let velocity = forward(bird.yaw) * bird.speed;
                move_bird(bird, map, velocity + (desired - velocity) * (7.5 * DT));
                let floor = ground(bird.pos.x, bird.pos.z);
                let height = if h.flight > 0 { h.height } else { 0. };
                let climb = ((floor + height - bird.y) * 4.).clamp(-2.65, 3.6);
                bird.climb += (climb - bird.climb) * (11. * DT);
                bird.y = (bird.y + bird.climb * DT).max(floor);
                if h.flight == 0 && bird.y < floor + 0.045 {
                    bird.airborne = false;
                    bird.y = floor;
                    bird.climb = 0.;
                    bird.speed = 0.;
                    h.wait = HOP + 12 + h.draw(35);
                }
            } else {
                if h.wait == 0 {
                    h.wait = HOP + 11 + h.draw(49);
                    bird.sing = v.clock < DUSK && h.draw(5) == 0;
                    if h.patch.dist(bird.pos) < 0.7 || h.draw(7) == 0 {
                        h.patch();
                    }
                }
                if h.wait <= HOP {
                    if h.wait == HOP {
                        bird.yaw = steer.yaw() + (h.draw(101) as f32 - 50.) * 0.014;
                    }
                    move_bird(bird, map, forward(bird.yaw) * 1.18);
                } else {
                    bird.speed = 0.;
                }
                h.wait -= 1;
                let u = h.wait.min(HOP) as f32 / HOP as f32;
                let y = ground(bird.pos.x, bird.pos.z) + 0.36 * u * (1. - u);
                bird.climb = (y - bird.y) / DT;
                bird.y = y;
            }
        }
    }
}

fn move_bird(bird: &mut Bird, map: &Layout, velocity: P) {
    // A short look ahead bends the line around walls. The final footprint
    // check also protects against a panic launch right beside a corner.
    let mut path = velocity;
    let ahead = bird.pos + velocity * 0.31;
    for b in &map.blocks {
        if b.contains(ahead, 0.25) {
            let offset = bird.pos - b.center;
            let normal = if offset.x.abs() - b.half.x > offset.z.abs() - b.half.z {
                p(offset.x.signum(), 0.)
            } else {
                p(0., offset.z.signum())
            };
            path = path - normal * (path.dot(normal).min(0.) * 1.3);
        }
    }
    let to = bird.pos + path * DT;
    if map.blocks.iter().any(|b| b.contains(to, 0.14)) {
        bird.speed = 0.;
    } else {
        bird.pos = to;
        bird.speed = path.len();
        if bird.speed > 0.01 {
            bird.yaw = path.yaw();
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_call_and_passing_feet_displace_birds_but_a_quiet_observer_does_not() {
        let map = crate::layout(7, crate::Rules::load());
        let mut v = View::default();
        let mut people = [Resident::default(); RESIDENTS];
        v.players[0].online = true;
        v.players[0].body.pos = terrain::WELL + p(-2.8, -3.8);
        let mut calls = [false; MAX];
        let mut quiet = Flock::new(map.seed);
        quiet.step(&map, &v, &people, calls);
        assert!(quiet.birds().iter().all(|b| !b.airborne));

        let mut loud = Flock::new(map.seed);
        calls[0] = true;
        loud.step(&map, &v, &people, calls);
        assert!(loud.birds().iter().all(|b| b.airborne && b.climb > 0.));

        let mut passing = Flock::new(map.seed);
        let first = passing.birds()[0];
        people[0].body = Actor {
            alive: true,
            moving: true,
            pos: first.pos + p(0., 1.2),
            ..Actor::default()
        };
        passing.step(&map, &v, &people, [false; MAX]);
        assert!(passing.birds()[0].airborne);
        assert!(passing.birds()[0].pos.z < first.pos.z);
        // A player crossing the same patch is sensed by the same rule.
        let mut walking = Flock::new(map.seed);
        v.players[0].body = people[0].body;
        walking.step(&map, &v, &[Resident::default(); RESIDENTS], [false; MAX]);
        assert_eq!(walking.birds()[0].pos, passing.birds()[0].pos);
        assert!(walking.birds()[0].airborne);
    }

    #[test]
    fn five_minutes_of_market_life_keep_flying_landing_and_foraging_clear_of_walls() {
        let map = crate::layout(7, crate::Rules::load());
        let mut flock = Flock::new(map.seed);
        let mut village = crate::village::Village::default();
        let mut v = View::default();
        let mut landings = [0; BIRDS];
        let mut hops = [0; BIRDS];
        let mut calls = 0;
        for minute in 0..5 {
            let before = landings;
            for _ in 0..60 * HZ {
                v.tick += 1;
                v.clock += 1;
                village.step(&map, &v, [false; MAX]);
                let previous = flock.birds();
                flock.step(&map, &v, &village.people(), [false; MAX]);
                for (i, b) in flock.birds().iter().enumerate() {
                    let clearance = b.y - ground(b.pos.x, b.pos.z);
                    assert!(
                        (0. ..4.5).contains(&clearance),
                        "bird {i} at tick {}: {b:?}",
                        v.tick
                    );
                    assert!(b.yaw.is_finite() && b.climb.is_finite() && b.speed < 4.);
                    assert!(b.pos.dist(previous[i].pos) <= 4. * DT);
                    assert!(!map.blocks.iter().any(|wall| wall.contains(b.pos, 0.13)));
                    assert!(b.pos.dist(terrain::WELL) < 20.);
                    if !b.airborne && previous[i].airborne {
                        landings[i] += 1;
                    }
                    if !b.airborne && b.climb > 0. && previous[i].climb <= 0. {
                        hops[i] += 1;
                    }
                    calls += usize::from(b.sing);
                }
            }
            assert_ne!(landings, before, "no landings in minute {minute}");
        }
        println!("Landings {landings:?}, ground hops {hops:?}, songs {calls}");
        assert!(landings.iter().all(|n| *n >= 3));
        assert!(hops.iter().all(|n| *n >= 5));
        assert!(calls > 0);
    }
}
