//! Local work circuits. The view is an observation, never a control channel.
use serde::{Deserialize, Serialize};
use wire::*;

#[derive(Clone, Copy, Default, Serialize, Deserialize)]
struct Memory {
    stop: u8,
    work: u16,
    glance: u16,
    next_greeting: u64,
    attention: P,
    // A call can interrupt a greeting, but sustained noise is a single event.
    #[serde(rename = "_legacy_notice")]
    heard_call: bool,
    previous_slot: Option<u8>,
}
#[derive(Serialize, Deserialize)]
pub struct Village {
    people: [Resident; RESIDENTS],
    memory: [Memory; RESIDENTS],
    rounds: [Round; RESIDENTS],
}

/// Versions 2–4 stored only the current assignment and attention.
#[derive(Serialize, Deserialize)]
pub struct LegacyVillage {
    people: [Resident; RESIDENTS],
    memory: [Memory; RESIDENTS],
}
impl From<&Village> for LegacyVillage {
    fn from(v: &Village) -> Self {
        Self {
            people: v.people,
            memory: v.memory,
        }
    }
}
impl From<LegacyVillage> for Village {
    fn from(v: LegacyVillage) -> Self {
        Self {
            people: v.people,
            memory: v.memory,
            rounds: Default::default(),
        }
    }
}

#[derive(Default, Serialize, Deserialize)]
struct Round {
    speed: f32,
    // Ticks of outstanding work. A newly serviced patch can go a while
    // without attention, whereas foot traffic creates fresh demand.
    due: [i32; 3],
}
impl Round {
    fn next(
        &mut self,
        r: &Circuit,
        here: P,
        stop: usize,
        visitors: impl Iterator<Item = P> + Clone,
        draw: u64,
    ) -> usize {
        self.due[stop] = -((draw % (4 * u64::from(r.work))) as i32);
        (0..r.stops.len())
            .filter(|&j| j != stop)
            .max_by_key(|&j| {
                let site = r.stops[j];
                let travel = (site.dist(here) / r.speed * HZ as f32) as i32;
                let occupied = visitors.clone().any(|q| q.dist(site) < 0.81);
                self.due[j] - travel - if occupied { (6 * HZ) as i32 } else { 0 }
            })
            .expect("each round has multiple work sites")
    }

    fn stride(&mut self, desired: f32) -> f32 {
        let dt = 1. / HZ as f32;
        self.speed += (desired - self.speed).clamp(-3.6 * dt, 2.5 * dt);
        self.speed * dt
    }
}
struct Circuit {
    home: P,
    stops: [P; 3],
    face: [f32; 3],
    speed: f32,
    pace: f32,
    work: u16,
}
const fn town(x: f32, z: f32) -> P {
    p(x, z - COUNTRY)
}

// From the upper gardens to the stalls, the well, and the grist delivery crossing.
const ROUTES: [Circuit; RESIDENTS] = [
    Circuit {
        home: town(-5.0, -67.7),
        stops: [town(-3.93, -66.9), town(-3.63, -60.35), town(-2.05, -55.6)],
        face: [-1.25, -1.7, -1.15],
        speed: 0.93,
        pace: 1.1,
        work: 212,
    },
    Circuit {
        home: town(4.62, -57.4),
        stops: [town(1.33, -55.68), town(-1.72, -54.55), town(0.85, -49.21)],
        face: [0.63, -1.41, 0.1],
        speed: 1.39,
        pace: 1.3,
        work: 74,
    },
    Circuit {
        home: town(-2.32, -45.8),
        stops: [town(-1.88, -53.63), town(1.02, -53.63), town(-1.41, -48.56)],
        face: [-1.75, 1.85, -1.66],
        speed: 0.78,
        pace: 0.96,
        work: 258,
    },
    Circuit {
        home: town(-3.07, -34.0),
        stops: [
            town(-3.01, -36.89),
            town(-0.44, -37.96),
            town(-0.34, -42.33),
        ],
        face: [-1.27, 2.69, 1.78],
        speed: 1.08,
        pace: 1.15,
        work: 186,
    },
];

// The miller's intake can be supplied by a ripe field. Keep the assignment
// in the saved stop slot so a reload mid-haul preserves the return journey.
const COURIER: usize = 1;
const POTTER: usize = 2;
const MILLER: usize = 3;
const INTAKE: usize = 0;
const FIELD: usize = 3;
const CARTWAY: f32 = -300.;
const MILL_TURN: P = town(0., -35.);

fn can_collect(v: &View, farm: P, r: &Circuit, demand: i32) -> bool {
    if demand <= 0 || u32::from(v.crop) * 10 < DAY * 9 {
        return false;
    }
    let metres = (CARTWAY - MILL_TURN.z) + farm.x.abs() + (CARTWAY - farm.z);
    let travel = (metres / r.speed * HZ as f32).ceil() as u32;
    // The mill opens with one trip's worth of grist. Keep time for unloading,
    // work in the field and a return through the village before dusk.
    v.clock >= travel && DUSK.saturating_sub(v.clock) > travel * 2 + 40 * HZ
}

// Both directions use the same three clear stretches. Recover the next
// corner from position so an interruption can reverse the trip at any point.
fn cartway(here: P, farm: P, outbound: bool) -> P {
    let (from, to) = if outbound { (0., farm.x) } else { (farm.x, 0.) };
    if outbound && here.x.abs() < 5. && here.z < MILL_TURN.z {
        return towards(here, MILL_TURN + p(0., 1.));
    }
    let aim = if (here.x - from).abs() < 5. && here.z < CARTWAY - 1. {
        p(from, CARTWAY)
    } else if (here.x - to).abs() > 1. {
        p(to, CARTWAY)
    } else if outbound {
        farm
    } else {
        MILL_TURN - p(0., 1.)
    };
    aim - here
}

// The bridge approach is a shared choke point. The return lane from the
// square bends uphill before the well, even if dusk interrupts a delivery.
fn towards(here: P, goal: P) -> P {
    let bridge = town(-0.44, -37.96);
    if here.z < bridge.z && goal.z > bridge.z
        || goal.z < bridge.z && here.z > bridge.z && here.x < -0.68
    {
        // Round the end of the rail without stopping at the waypoint.
        let approach = bridge - here;
        let weight = (approach.len() / 0.58).min(1.);
        approach.unit() * weight + (goal - here).unit() * (1. - weight)
    } else if goal.x > terrain::WELL.x && here.z > terrain::WELL.z - 1.44 {
        town(1.02, -55.65) - here
    } else {
        goal - here
    }
}

fn advance(map: &Layout, a: &mut Actor, shift: P) -> f32 {
    let to = a.pos + shift;
    let d = a.pos.dist(to);
    if d < 0.0001 || map.blocks.iter().any(|b| b.contains(to, 0.23)) {
        return 0.;
    }
    a.pos = to;
    a.y = region::height(map.seed, to.x, to.z);
    a.moving = true;
    d
}

fn face(body: &mut Actor, yaw: f32) -> f32 {
    use std::f32::consts::{PI, TAU};
    let turn = (yaw - body.yaw + PI).rem_euclid(TAU) - PI;
    body.yaw += (turn * 0.21).clamp(-0.107, 0.107);
    turn
}

// Use the previous snapshot so the order of residents cannot determine
// who notices a wave first. A passing worker needs time to notice and reply.
fn passing_greeting(
    me: &Resident,
    people: &[Resident; RESIDENTS],
    memory: &[Memory; RESIDENTS],
    map: &Layout,
    gate: f32,
) -> Option<(P, u16)> {
    let here = me.body.pos;
    for (other, attention) in people.iter().zip(memory) {
        let delta = other.body.pos - here;
        if other.id == me.id || !other.body.alive || delta.len() > 2.15 {
            continue;
        }
        let passing = other.body.moving
            && forward(other.body.yaw).dot(delta.unit()) < -0.18
            && forward(me.body.yaw).dot(delta.unit()) > -0.25;
        let addressed = other.job == Job::Greet
            && other.phase > 0.21
            && attention.previous_slot.is_none()
            && here.dist(attention.attention) < 0.72;
        if (passing || addressed) && map.clear(here, other.body.pos, gate) {
            return Some((other.body.pos, if addressed { 27 } else { 34 }));
        }
    }
    None
}

impl Default for Village {
    fn default() -> Self {
        let people = std::array::from_fn(|i| {
            let r = &ROUTES[i];
            let pos = r.stops[0];
            Resident {
                id: i as u8,
                body: Actor {
                    pos,
                    y: ground(pos.x, pos.z),
                    yaw: r.face[0],
                    alive: true,
                    moving: false,
                },
                job: Job::Tend,
                phase: i as f32 * 0.23,
            }
        });
        let memory = std::array::from_fn(|i| Memory {
            work: [198, 15, 106, 96][i],
            ..Memory::default()
        });
        Self {
            people,
            memory,
            rounds: Default::default(),
        }
    }
}
impl Village {
    pub fn people(&self) -> [Resident; RESIDENTS] {
        self.people
    }
    pub fn step(&mut self, map: &Layout, v: &View, callers: [bool; MAX]) {
        let previous = self.people;
        let prior = self.memory;
        let farm = haven::site(map.seed).farm;
        for (i, person) in self.people.iter_mut().enumerate() {
            if !person.body.alive {
                continue;
            }
            let r = &ROUTES[i];
            let mem = &mut self.memory[i];
            let round = &mut self.rounds[i];
            let a = &mut person.body;
            let here = a.pos;
            let mut nearest = None;
            let mut distance = 2.75;
            for (slot, pl) in v.players.iter().enumerate() {
                if !pl.online || pl.life != Life::Awake {
                    continue;
                }
                let d = pl.body.pos.dist(here);
                let surprise = callers[slot] || pl.voice >= 65;
                if (d < distance || surprise && d < 6.) && map.clear(here, pl.body.pos, v.gate) {
                    distance = d;
                    nearest = Some((slot, pl.body.pos, surprise));
                    if surprise {
                        break;
                    }
                }
            }
            let fresh_call = !mem.heard_call;
            mem.heard_call = nearest.is_some_and(|(_, _, loud)| loud);
            if let Some((who, where_to, loud)) = nearest {
                if (loud && fresh_call && person.job != Job::Startled)
                    || (mem.previous_slot != Some(who as u8) && v.tick >= mem.next_greeting)
                {
                    mem.attention = where_to;
                    // From the square they can see an arrival from the gate
                    // road, never where the traveler has actually been. The
                    // potter backs away. The courier lingers for news.
                    let traveler = v.players[who].body;
                    let inbound = traveler.moving
                        && where_to.z > here.z + 0.25
                        && forward(traveler.yaw).dot((here - where_to).unit()) > 0.6;
                    let recoil = loud || inbound && i == POTTER;
                    mem.glance = if recoil {
                        28
                    } else if inbound && i == COURIER {
                        72
                    } else {
                        41
                    };
                    mem.previous_slot = Some(who as u8);
                    mem.next_greeting = v.tick + HZ as u64 * 6;
                    person.job = if recoil { Job::Startled } else { Job::Greet };
                    person.phase = 0.;
                } else if mem.previous_slot == Some(who as u8) && mem.glance > 0 {
                    mem.attention = where_to;
                }
            } else {
                mem.previous_slot = None
            }
            let sleeping = v.clock >= DUSK;
            let visitors = previous
                .iter()
                .filter(|n| n.id as usize != i && n.body.alive)
                .map(|n| n.body.pos)
                .chain(
                    v.players
                        .iter()
                        .filter(|p| p.online && p.life == Life::Awake)
                        .map(|p| p.body.pos),
                );
            if !sleeping
                && mem.glance == 0
                && v.tick >= mem.next_greeting
                && nearest.is_none()
                && let Some((toward, duration)) =
                    passing_greeting(&previous[i], &previous, &prior, map, v.gate)
            {
                mem.attention = toward;
                mem.glance = duration;
                mem.next_greeting = v.tick + u64::from(8 * HZ);
                person.job = Job::Greet;
                person.phase = 0.;
            }
            let mut stop = mem.stop as usize;
            if stop == FIELD && (sleeping || v.crop == 0) {
                stop = INTAKE;
                mem.stop = stop as u8;
                mem.work = 0;
            }
            if !sleeping {
                for (site, due) in r.stops.iter().zip(&mut round.due) {
                    let busy = visitors.clone().any(|p| p.dist(*site) < 1.7);
                    *due = due.saturating_add(1 + i32::from(busy));
                }
                if stop != FIELD && mem.work == 0 && here.dist(r.stops[stop]) < 0.08 {
                    let draw = stream(map.seed, v.tick * RESIDENTS as u64 + i as u64);
                    stop = round.next(r, here, stop, visitors.clone(), draw);
                    if i == MILLER && stop == INTAKE && can_collect(v, farm, r, round.due[INTAKE]) {
                        stop = FIELD;
                    }
                    mem.stop = stop as u8;
                }
            }
            let target = if sleeping {
                r.home
            } else if stop == FIELD {
                farm
            } else {
                r.stops[stop]
            };
            a.moving = false;
            if mem.glance > 0 && !sleeping {
                if person.job == Job::Greet && round.speed > 0. {
                    let coast = forward(a.yaw) * round.stride(0.);
                    advance(map, a, coast);
                } else {
                    round.speed = 0.;
                }
                let look = mem.attention - a.pos;
                face(a, look.yaw());
                // A short recoil makes room for the source. Work is suspended,
                // then resumed at its actual address, with the time left intact.
                if person.job == Job::Startled && look.len() < 4. {
                    let recoil = (person.phase * std::f32::consts::TAU).sin().max(0.);
                    advance(map, a, look.unit() * (-1.13 * recoil / HZ as f32));
                }
                person.phase += (1. - person.phase) / mem.glance as f32;
                mem.glance -= 1;
            } else if here.dist(target) > 0.08 {
                let hauling = i == MILLER
                    && (stop == FIELD || here.z > MILL_TURN.z + 2. || here.x.abs() > 5.);
                let delta = if hauling {
                    cartway(here, farm, stop == FIELD)
                } else {
                    towards(here, target)
                };
                let dir = delta.unit();
                let side = p(dir.z, -dir.x);
                // Ease back onto the direct line at the destination. On the
                // bridge the railing determines the course instead.
                let span = (-41.9..-37.9).contains(&(here.z + COUNTRY));
                let mut drift = if span || hauling {
                    0.
                } else {
                    0.19 * (delta.len() * 0.55).min(1.)
                };
                for other in visitors {
                    let offset = other - here;
                    if offset.dot(dir) > 0. && offset.len() < 1.05 {
                        let clearance = (1.05 - offset.len()) * 2.8;
                        drift += if offset.dot(side) > 0. {
                            -clearance
                        } else {
                            clearance
                        };
                    }
                }
                let aim = (dir + side * drift).unit();
                let turn = face(a, aim.yaw());
                if person.job != Job::Walk {
                    person.phase = 0.;
                }
                person.job = Job::Walk;
                // Plant and pivot before setting off, shortening the last
                // steps. Sound and animation advance by actual travel.
                let braking = (3.3 * (here.dist(target) - 0.08)).sqrt();
                let desired = r.speed.min(braking.max(0.10)) * turn.cos().max(0.);
                let step = round.stride(desired).min(here.dist(target));
                let mut walked = advance(map, a, aim * step);
                if walked == 0. && step > 0. {
                    // A wide turn or another walker can crowd the edge of a
                    // building. Follow the unobstructed side past the corner.
                    for along in [dir, p(dir.x, 0.), p(0., dir.z)] {
                        walked = advance(map, a, along.unit() * step);
                        if walked > 0. {
                            break;
                        }
                    }
                }
                round.speed = walked * HZ as f32;
                person.phase = (person.phase + walked / r.pace).fract();
                if stop != FIELD && a.pos.dist(target) <= 0.08 && mem.work == 0 {
                    let draw = stream(map.seed, v.tick * RESIDENTS as u64 + i as u64);
                    mem.work = (r.work as u32 * (82 + (draw % 37) as u32) / 100) as u16;
                }
            } else if sleeping {
                round.speed = 0.;
                mem.glance = 0;
                person.job = Job::Rest;
            } else {
                round.speed = 0.;
                let heading = if stop == FIELD {
                    std::f32::consts::FRAC_PI_2 * farm.x.signum()
                } else {
                    r.face[stop]
                };
                let turn = face(a, heading);
                if person.job != Job::Tend {
                    person.phase = 0.;
                }
                person.job = Job::Tend;
                if turn.abs() < 0.72 {
                    mem.work = mem.work.saturating_sub(1);
                    let rhythm = (v.tick as f32 * 0.023 + i as f32 * 1.71).sin();
                    let cadence = (0.51 + i as f32 * 0.057) * (1. + 0.13 * rhythm);
                    person.phase = (person.phase + cadence / HZ as f32).fract();
                }
            }
        }
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn five_minutes_of_work_show_returned_greetings_and_different_departures() {
        let mut village = Village::default();
        let map = crate::layout(7, crate::Rules::load());
        // Observe the local rounds while the field is still green.
        let mut v = View {
            crop: 0,
            ..View::default()
        };
        let mut visits: [Vec<usize>; RESIDENTS] = Default::default();
        let mut waves = [0; RESIDENTS];
        let mut replies = 0;
        let mut speeds = [0.; RESIDENTS];
        for _ in 0..300 * HZ {
            let previous = village.people();
            v.tick += 1;
            v.clock += 1;
            village.step(&map, &v, [false; MAX]);
            for (i, person) in village.people().iter().enumerate() {
                let here = person.body.pos;
                // Measure actual strides, including pivots and bridge turns.
                // Allow for rounding large world coordinates in f32.
                let speed = here.dist(previous[i].body.pos) * HZ as f32;
                let acceleration = (speed - speeds[i]) * HZ as f32;
                assert!(
                    (-3.67..2.57).contains(&acceleration),
                    "worker {i} accelerated at {acceleration} m/s² at tick {}",
                    v.tick
                );
                speeds[i] = speed;
                if person.job == Job::Greet && previous[i].job != Job::Greet {
                    waves[i] += 1;
                    if previous
                        .iter()
                        .any(|other| other.job == Job::Greet && other.body.pos.dist(here) < 2.3)
                    {
                        replies += 1;
                    }
                }
                if person.job == Job::Tend {
                    let site = ROUTES[i]
                        .stops
                        .iter()
                        .position(|p| p.dist(here) < 0.09)
                        .unwrap();
                    if visits[i].last() != Some(&site) {
                        visits[i].push(site);
                    }
                }
            }
        }
        println!(
            "Five minutes, seed 7. Work stops {:?}, greetings {waves:?}, replies {replies}",
            visits.each_ref().map(Vec::len)
        );
        assert!(replies > 0 && waves.iter().filter(|n| **n > 0).count() >= 2);
        for round in visits {
            assert!(round.len() >= 8);
            assert!(
                round.windows(2).any(|trip| {
                    round
                        .windows(2)
                        .any(|other| trip[0] == other[0] && trip[1] != other[1])
                }),
                "each stop always led to the same next stop in {round:?}"
            );
        }
    }

    #[test]
    fn miller_walks_to_ripe_grain_and_back_to_the_intake() {
        let map = crate::layout(7, crate::Rules::load());
        let farm = haven::site(map.seed).farm;
        let r = &ROUTES[MILLER];
        let mut village = Village::default();
        let mut v = View {
            crop: DAY as u16,
            ..View::default()
        };
        let mut tending = 0;
        for clock in 0..DUSK {
            v.clock = clock;
            v.tick = clock.into();
            let before = village.people[MILLER].body.pos;
            village.step(&map, &v, [false; MAX]);
            let worker = village.people[MILLER];
            let q = worker.body.pos;
            assert!(q.dist(before) <= r.speed / HZ as f32 + 0.0001);
            assert!((worker.body.y - region::height(map.seed, q.x, q.z)).abs() < 1e-4);
            assert!(!map.blocks.iter().any(|b| b.contains(q, 0.2)));
            if clock < 60 * HZ {
                assert!(q.z < -320. && q.x.abs() < 5.);
            }
            if worker.job == Job::Tend && q.dist(farm) < 1. {
                tending += 1;
                // The simulation owns harvest. Supply its observation here.
                if tending == 7 * HZ {
                    v.crop = 0;
                }
            }
            if v.crop == 0 && worker.job == Job::Tend && q.dist(r.stops[INTAKE]) < 0.09 {
                assert_eq!(tending, 7 * HZ);
                return;
            }
        }
        panic!(
            "mill intake still waiting at dusk, miller at {:?}",
            village.people[MILLER].body.pos
        );
    }

    #[test]
    fn a_traveler_approaching_from_the_gate_road_draws_different_responses() {
        let map = crate::layout(7, crate::Rules::load());
        let meet = |i: usize, inbound: bool| {
            let mut village = Village::default();
            let mut v = View::default();
            v.players[0].online = true;
            v.players[0].body.pos = ROUTES[i].stops[0] + p(0., 0.5);
            v.players[0].body.moving = true;
            v.players[0].body.yaw = if inbound { std::f32::consts::PI } else { 0. };
            village.step(&map, &v, [false; MAX]);
            (village.people[i].job, village.memory[i].glance)
        };
        assert_eq!(meet(POTTER, false).0, Job::Greet);
        assert_eq!(meet(POTTER, true).0, Job::Startled);
        assert_eq!(meet(COURIER, true).0, Job::Greet);
        assert!(meet(COURIER, true).1 > meet(COURIER, false).1);
        assert_eq!(meet(MILLER, true), meet(MILLER, false));
    }

    #[test]
    fn shared_workplaces_and_outstanding_needs_change_the_choice() {
        let route = &ROUTES[1];
        let [start, stall, _] = route.stops;
        let mut round = Round::default();
        assert_eq!(round.next(route, start, 0, std::iter::empty(), 0), 1);
        assert_eq!(round.next(route, start, 0, [stall].into_iter(), 0), 2);
        // A long enough wait outweighs the cost of sharing the site.
        round.due[1] = (10 * HZ) as i32;
        assert_eq!(round.next(route, start, 0, [stall].into_iter(), 0), 1);
    }
    #[test]
    fn a_call_interrupts_work_and_changes_spacing_until_the_worker_returns() {
        let map = crate::layout(7, crate::Rules::load());
        let mut watching = Village::default();
        let mut calling = Village::default();
        let mut v = View::default();
        v.players[0].online = true;
        v.players[0].body.pos = START;
        // Wait for the initial greeting to finish in both cases.
        for tick in 0..75 {
            v.tick = tick;
            for village in [&mut watching, &mut calling] {
                village.step(&map, &v, [false; MAX]);
            }
        }
        assert_eq!(calling.people[0].job, Job::Tend);
        let remaining = calling.memory[0].work;
        for tick in 75..96 {
            v.tick = tick;
            watching.step(&map, &v, [false; MAX]);
            let mut calls = [false; MAX];
            calls[0] = tick == 75;
            calling.step(&map, &v, calls);
        }
        assert_eq!(watching.people[0].job, Job::Tend);
        assert_eq!(calling.people[0].job, Job::Startled);
        let distance = |village: &Village| village.people[0].body.pos.dist(START);
        assert!(distance(&calling) > distance(&watching) + 0.25);
        assert_eq!(calling.memory[0].work, remaining);
        assert!(watching.memory[0].work < remaining);
        for tick in 96..190 {
            v.tick = tick;
            calling.step(&map, &v, [false; MAX]);
        }
        assert_eq!(calling.people[0].job, Job::Tend);
        assert!(calling.people[0].body.pos.dist(ROUTES[0].stops[0]) < 0.09);
        assert!(calling.memory[0].work < remaining);
    }
    #[test]
    fn daily_work_reaches_each_address_and_stays_outside() {
        let mut village = Village::default();
        let map = crate::layout(7, crate::Rules::load());
        let mut v = View::default();
        let mut visits = [[false; 3]; RESIDENTS];
        for tick in 0..3600 {
            v.tick = tick;
            village.step(&map, &v, [false; MAX]);
            for (i, person) in village.people.iter().enumerate() {
                let q = person.body.pos;
                assert!(q.z <= town(0., -32.).z && (person.body.y - ground(q.x, q.z)).abs() < 1e-4);
                assert!(
                    !map.blocks.iter().any(|b| b.contains(q, 0.2)),
                    "worker {i} entered a wall at {q:?}"
                );
                if (-40.9..-38.2).contains(&(q.z + COUNTRY)) {
                    assert!(q.x.abs() < 1.1, "worker {i} missed the bridge");
                }
                for (seen, stop) in visits[i].iter_mut().zip(ROUTES[i].stops) {
                    *seen |= person.job == Job::Tend && q.dist(stop) < 0.09;
                }
            }
        }
        assert_eq!(visits, [[true; 3]; RESIDENTS]);
    }
    #[test]
    fn one_greets_one_crosses_then_both_retire() {
        let mut village = Village::default();
        let map = crate::layout(7, crate::Rules::load());
        let mut v = View::default();
        v.players[0].online = true;
        v.players[0].body.pos = START;
        village.step(&map, &v, [false; MAX]);
        assert_eq!(village.people[0].job, Job::Greet);
        for t in 2..90 {
            v.tick = t;
            village.step(&map, &v, [false; MAX]);
        }
        assert!(village.people[1].body.pos.x < 0.);
        v.clock = NIGHT;
        v.players[0].online = false;
        for t in 90..1200 {
            v.tick = t;
            village.step(&map, &v, [false; MAX]);
        }
        for (n, person) in village.people.iter().enumerate() {
            assert_eq!(person.job, Job::Rest, "worker {n}");
            assert!(person.body.pos.dist(ROUTES[n].home) < 0.09);
        }
    }
}
