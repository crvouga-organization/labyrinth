//! Market birds observe the previous flock, so alarm travels between neighbours
//! over multiple ticks. Only actual spills add food, and only settled birds eat.
//! See [the field notes](flock/README.md) for units, assumptions and checks.
use serde::{Deserialize, Serialize};
use wire::*;

mod food;
mod legacy;
use food::{Appetite, Grain};
pub use legacy::LegacyFlock;

const DT: f32 = 1. / HZ as f32;
const HOP: u16 = 8;
const HOP_SPEED: f32 = 1.18;
const CRUISE: f32 = 3.65;
const FOOTPRINT: f32 = 0.14;
const HOME_PULL: f32 = 0.19;
// Protect the next tick even if both birds are hopping towards one another.
const ROOM: f32 = FOOTPRINT + 2. * HOP_SPEED * DT;

// The market lane is familiar ground even after the last kernel is gone.
// The stall itself is solid, so birds start on the road beside it.
fn market_lane(seed: u64) -> P {
    lanes::streets(seed).destination(lanes::MARKET)
}

// Loose grain and toes share the supporting surface. The river bed under a
// bridge is not a landing strip, and the open channel cannot hold a spill.
fn footing(seed: u64, at: P) -> Option<f32> {
    let y = port::floor(seed, at);
    (y > harbor::SEA + 0.04 && inlet::water(seed, at).is_none_or(|level| y > level + 0.04))
        .then_some(y)
}

fn surface(seed: u64, at: P) -> f32 {
    port::floor(seed, at).max(inlet::water(seed, at).unwrap_or(harbor::SEA))
}

// Footsteps and voices impose the same clearance while choosing a landing
// as they do after touchdown. A wall hides an actor from both decisions.
struct Street<'a> {
    map: &'a Layout,
    view: &'a View,
    people: &'a [Resident; RESIDENTS],
    callers: [bool; MAX],
}

impl Street<'_> {
    fn disturbances(&self) -> impl Iterator<Item = (P, f32, bool)> {
        let players = self
            .view
            .players
            .iter()
            .zip(self.callers)
            .filter(|(p, _)| p.online && p.life == Life::Awake)
            .map(|(p, call)| (p.body, call || p.voice >= 65));
        let passers = self
            .people
            .iter()
            .filter(|r| r.body.alive)
            .map(|r| (r.body, false));
        players.chain(passers).map(|(body, loud)| {
            let radius = if loud {
                7.
            } else if body.moving {
                1.32
            } else {
                0.48
            };
            (body.pos, radius, loud)
        })
    }

    fn avoid(&self, bird: &Bird, clearance: f32) -> P {
        let mut risk = 0.;
        let mut danger = P::default();
        for (pos, radius, loud) in self.disturbances() {
            if !loud && clearance > 1.6 {
                continue;
            }
            let away = bird.pos - pos;
            let distance = away.len();
            let threat = 1. - distance / radius;
            // Opposing threats must not cancel each other.
            if threat > risk && self.map.clear_at(bird.pos, pos, self.view.gate, 0.5) {
                risk = threat;
                danger = if distance > 0.001 {
                    away.unit()
                } else {
                    forward(bird.yaw)
                };
            }
        }
        danger
    }

    fn accessible(&self, here: P, at: P) -> bool {
        let seed = self.map.seed;
        let Some(level) = footing(seed, at) else {
            return false;
        };
        let eye = port::floor(seed, here) + 0.15;
        let samples = (here.dist(at) / 0.25).ceil() as usize;
        !self.map.blocks.iter().any(|b| b.contains(at, 0.))
            && self.map.clear_at(here, at, self.view.gate, 0.15)
            // A ground bird also loses sight of grain behind a raised
            // curb or crest. Sample halfway between the terrain vertices.
            && (1..samples).all(|i| {
                let u = i as f32 / samples as f32;
                surface(seed, here + (at - here) * u) <= eye + (level + 0.03 - eye) * u
            })
            && !self.disturbances().any(|(pos, radius, loud)| {
                pos.dist(at) < radius
                    && (!loud || pos.dist(here) < radius)
                    && self.map.clear_at(here, pos, self.view.gate, 0.5)
            })
    }
}

#[derive(Clone, Serialize, Deserialize)]
pub struct Flock {
    birds: [Bird; BIRDS],
    habits: [Habit; BIRDS],
    grain: Grain,
}

#[derive(Clone, Serialize, Deserialize)]
struct Habit {
    random: u64,
    wait: u16,
    flight: u16,
    height: f32,
    aim: P,
    appetite: Appetite,
    // Number of unsuccessful ground searches before trying a wider sweep.
    searches: u16,
    alarm: u16,
    fled_from: P,
}

impl Habit {
    fn new(random: u64) -> Self {
        Self {
            random,
            wait: 0,
            flight: 0,
            height: 0.,
            aim: P::default(),
            appetite: Appetite::new(random),
            searches: 4 + (stream(random, 93) % 12) as u16,
            alarm: 0,
            fled_from: P::default(),
        }
    }

    fn draw(&mut self, choices: u16) -> u16 {
        self.random = stream(self.random, 91);
        (self.random % choices as u64) as u16
    }

    fn launch(&mut self, bird: &mut Bird) {
        // Leave the last two metres for flaring and descent. A time limit
        // also lets a bird settle if a corner prevents reaching the aim.
        self.flight = ((self.aim.dist(bird.pos) - 2.) / (CRUISE * DT)).clamp(10., 55.) as u16;
        self.height = 1.65 + self.draw(112) as f32 * 0.01;
        self.appetite.feeding = false;
        self.searches = 8 + self.draw(12);
        bird.airborne = true;
        bird.climb = 3.25;
    }

    fn choose(&mut self, bird: &mut Bird, food: Option<P>, flock: P, daylight: bool, familiar: P) {
        if let Some(at) = food {
            self.aim = at;
            if self.appetite.feeding && bird.pos.dist(at) > 0.01 {
                bird.yaw = (at - bird.pos).yaw();
            }
            if bird.pos.dist(at) > 2.3 {
                self.launch(bird);
                return;
            }
        } else {
            // Follow the current heading and nearby birds. Revisit familiar
            // ground as a search ranges farther from home.
            let turn = (self.draw(201) as f32 - 100.) * 0.012;
            let course = forward(bird.yaw + turn) + flock + (familiar - bird.pos) * HOME_PULL;
            self.aim = bird.pos + course.unit() * 4.;
            if self.appetite.hungry() {
                self.searches = self.searches.saturating_sub(1);
                if self.searches == 0 {
                    self.launch(bird);
                    return;
                }
            }
        }
        self.wait = if self.appetite.feeding {
            HOP + 8 + self.draw(18)
        } else {
            bird.sing = daylight && stream(self.random, 94).is_multiple_of(5);
            HOP + 11 + self.draw(43)
        };
    }
}

impl Flock {
    pub fn new(seed: u64) -> Self {
        let mut habits = std::array::from_fn(|i| Habit::new(stream(seed, 831 + i as u64)));
        let paths = lanes::streets(seed);
        let birds = std::array::from_fn(|i| {
            let h = &mut habits[i];
            h.wait = HOP + h.draw(48);
            let yaw = h.draw(628) as f32 * 0.01;
            let pos = paths.perch(i);
            h.aim = pos + forward(yaw);
            Bird {
                pos,
                y: port::floor(seed, pos),
                yaw,
                ..Bird::default()
            }
        });
        Self {
            birds,
            habits,
            grain: Grain::default(),
        }
    }

    pub fn birds(&self) -> [Bird; BIRDS] {
        self.birds
    }

    #[cfg(test)]
    pub(crate) fn feeding(&self) -> impl Iterator<Item = &Bird> {
        self.birds
            .iter()
            .zip(&self.habits)
            .filter_map(|(b, h)| (!b.airborne && h.appetite.feeding).then_some(b))
    }

    pub fn step(
        &mut self,
        map: &Layout,
        v: &View,
        people: &[Resident; RESIDENTS],
        callers: [bool; MAX],
    ) {
        let street = Street {
            map,
            view: v,
            people,
            callers,
        };
        let old = self.birds;
        let alarmed = self.habits.each_ref().map(|h| h.alarm > 0);
        let feeders =
            std::array::from_fn(|i| self.habits[i].appetite.feeding.then_some(old[i].pos));
        for (i, (bird, h)) in self.birds.iter_mut().zip(&mut self.habits).enumerate() {
            bird.sing = false;
            h.appetite.tick(bird.airborne);
            h.alarm = h.alarm.saturating_sub(1);
            let clearance = bird.y - surface(map.seed, bird.pos);
            let mut danger = street.avoid(bird, clearance);
            let direct = danger.len() > 0.;

            let mut separation = P::default();
            let mut cohesion = P::default();
            let mut alignment = P::default();
            let mut count = 0.;
            let mut landing_busy = false;
            for (j, b) in old.iter().enumerate() {
                let delta = b.pos - bird.pos;
                let d = delta.len();
                if i == j || d > 4.8 || (bird.y - b.y).abs() > 1.35 {
                    continue;
                }
                let spacing = if bird.airborne { 0.86 } else { 0.5 };
                if d < ROOM && (bird.y - b.y).abs() < 0.45 {
                    landing_busy = true;
                }
                if d < spacing {
                    separation = separation - delta.unit() * (1. - d / spacing);
                }
                if alarmed[j]
                    && b.airborne
                    && b.climb > 2.
                    && d < 0.96
                    && !bird.airborne
                    && !direct
                    && map.clear_at(bird.pos, b.pos, v.gate, 0.5)
                {
                    danger = danger - delta.unit();
                }
                if b.airborne == bird.airborne
                    && (bird.airborne || h.wait == 0)
                    && map.clear_at(bird.pos, b.pos, v.gate, 0.5)
                {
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
            if scared {
                if !bird.airborne || h.alarm == 0 {
                    h.fled_from = bird.pos;
                    // A bird flushed by someone walking down the road can
                    // peel off to the side instead of landing in front of
                    // the same feet again. Familiar ground only affects the
                    // crossing direction, never the need to move away.
                    let away = danger.unit();
                    let home = market_lane(map.seed) - bird.pos;
                    let across = home - away * home.dot(away);
                    h.aim = bird.pos + (away + across * HOME_PULL).unit() * 4.5;
                    if !bird.airborne {
                        h.launch(bird);
                    }
                }
                h.alarm = (5 * HZ) as u16;
                h.flight = h.flight.max(18);
            } else if bird.airborne && h.flight == 0 && footing(map.seed, bird.pos).is_none() {
                // Birds may cross the open channel but need dry ground for
                // touchdown. Head back towards the familiar working yard.
                h.aim = market_lane(map.seed);
                h.flight = (HZ / 2) as u16;
            } else if bird.airborne && h.flight == 0 && clearance < 0.35 && landing_busy {
                // A bird can arrive below a descending neighbour. Carry on
                // past the occupied footprint before trying to settle again.
                h.aim = bird.pos + (forward(bird.yaw) + separation).unit() * 2.5;
                h.flight = (HZ / 3) as u16;
            } else if !bird.airborne && h.wait == 0 {
                let food = self.grain.forage(h, bird.pos, &street, &feeders);
                h.choose(bird, food, flock, v.clock < DUSK, market_lane(map.seed));
            }
            let delta = h.aim - bird.pos;
            let mut steer = delta.unit() + separation * 2.6;
            if bird.airborne {
                if scared {
                    steer = steer + danger.unit() * 3.1;
                } else {
                    steer = steer + flock * 0.45;
                }
                h.flight = h.flight.saturating_sub(1);
                let speed = if h.flight > 0 {
                    CRUISE
                } else {
                    (clearance * 2.).clamp(0.45, 3.).min(delta.len() * 3.)
                };
                let desired = steer.unit() * speed;
                let velocity = forward(bird.yaw) * bird.speed;
                move_bird(
                    bird,
                    map,
                    velocity + (desired - velocity) * (7.5 * DT),
                    &old,
                    i,
                );
                let floor = surface(map.seed, bird.pos);
                let height = if h.flight > 0 { h.height } else { 0. };
                let climb = ((floor + height - bird.y) * 4.).clamp(-2.65, 3.6);
                bird.climb += (climb - bird.climb) * (11. * DT);
                bird.y = (bird.y + bird.climb * DT).max(floor);
                if h.flight == 0 && bird.y < floor + 0.045 && footing(map.seed, bird.pos).is_some()
                {
                    bird.airborne = false;
                    bird.y = floor;
                    bird.climb = 0.;
                    bird.speed = 0.;
                    h.wait = HOP + 12 + h.draw(35);
                }
            } else {
                if h.wait <= HOP && !h.appetite.feeding {
                    if h.wait == HOP {
                        bird.yaw = steer.yaw();
                    }
                    move_bird(bird, map, forward(bird.yaw) * HOP_SPEED, &old, i);
                } else {
                    bird.speed = 0.;
                }
                h.wait -= 1;
                let u = if h.appetite.feeding {
                    0.
                } else {
                    h.wait.min(HOP) as f32 / HOP as f32
                };
                let y = port::floor(map.seed, bird.pos) + 0.36 * u * (1. - u);
                bird.climb = (y - bird.y) / DT;
                bird.y = y;
            }
        }
    }
}

fn move_bird(bird: &mut Bird, map: &Layout, velocity: P, old: &[Bird; BIRDS], i: usize) {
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
    // A committed hop cannot steer once in the air. Leave a body length plus
    // the other bird's next step, while always permitting separation.
    let crowded = old.iter().enumerate().any(|(j, b)| {
        i != j
            && (bird.y - b.y).abs() < 0.45
            && to.dist(b.pos) < ROOM
            && to.dist(b.pos) < bird.pos.dist(b.pos)
    });
    // A ledge or a raised bridge deck cannot lift a bird vertically in
    // a single step. Ground hops also need continuous, dry support.
    let blocked = if bird.airborne {
        surface(map.seed, to) > bird.y + 3.6 * DT
    } else {
        footing(map.seed, to).is_none_or(|y| (y - port::floor(map.seed, bird.pos)).abs() > 0.055)
    };
    if crowded
        || blocked
        || lanes::streets(map.seed).wooded(to)
        || map.blocks.iter().any(|b| b.contains(to, FOOTPRINT))
    {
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
mod trials;

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_call_and_passing_feet_displace_birds_but_a_quiet_observer_does_not() {
        let map = crate::layout(7, crate::Rules::load());
        let mut v = View::default();
        let mut people = [Resident::default(); RESIDENTS];
        v.players[0].online = true;
        let yard = market_lane(map.seed);
        v.players[0].body.pos = yard + (yard - inlet::site(map.seed).market).unit() * 2.8;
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
        let mut village = crate::village::Village::new(map.seed);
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
                    let clearance = b.y - surface(map.seed, b.pos);
                    assert!(
                        (0. ..4.5).contains(&clearance),
                        "bird {i} at tick {}: {b:?}",
                        v.tick
                    );
                    assert!(b.yaw.is_finite() && b.climb.is_finite() && b.speed < 4.);
                    assert!(b.pos.dist(previous[i].pos) <= 4. * DT);
                    assert!(!map.blocks.iter().any(|wall| wall.contains(b.pos, 0.13)));
                    let h = &flock.habits[i];
                    assert!(
                        b.pos.dist(market_lane(map.seed)) < 20.,
                        "bird {i} tick {} at {b:?}, aim {:?}, alarm {}, flight {}, market {:?}",
                        v.tick,
                        h.aim,
                        h.alarm,
                        h.flight,
                        market_lane(map.seed)
                    );
                    assert!(b.airborne || footing(map.seed, b.pos).is_some());
                    if !b.airborne && previous[i].airborne {
                        assert_eq!(clearance, 0.);
                        assert_eq!((b.speed, b.climb), (0., 0.));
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
