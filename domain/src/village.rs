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
    // Retain the v2 memory slot for save compatibility.
    _legacy_notice: bool,
    previous_slot: Option<u8>,
}
#[derive(Serialize, Deserialize)]
pub struct Village {
    people: [Resident; RESIDENTS],
    memory: [Memory; RESIDENTS],
}
struct Circuit {
    home: P,
    stops: [P; 3],
    face: [f32; 3],
    speed: f32,
    pace: f32,
    work: u16,
}
// From the upper gardens to the stalls, the well, and the grist delivery crossing.
const ROUTES: [Circuit; RESIDENTS] = [
    Circuit {
        home: p(-5.0, -67.7),
        stops: [p(-3.48, -66.9), p(-3.63, -60.35), p(-2.05, -55.6)],
        face: [-1.25, -1.7, -1.15],
        speed: 0.93,
        pace: 1.1,
        work: 212,
    },
    Circuit {
        home: p(4.62, -57.4),
        stops: [p(1.33, -55.68), p(-1.72, -54.55), p(0.85, -49.21)],
        face: [0.63, -1.41, 0.1],
        speed: 1.39,
        pace: 1.3,
        work: 74,
    },
    Circuit {
        home: p(-2.32, -45.8),
        stops: [p(-1.88, -53.63), p(1.02, -53.63), p(-1.41, -48.56)],
        face: [-1.75, 1.85, -1.66],
        speed: 0.78,
        pace: 0.96,
        work: 258,
    },
    Circuit {
        home: p(-3.07, -34.0),
        stops: [p(-3.01, -36.89), p(-0.44, -37.96), p(-0.34, -42.33)],
        face: [-1.27, 2.69, 1.78],
        speed: 1.08,
        pace: 1.15,
        work: 186,
    },
];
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
            work: [198, 24, 106, 96][i],
            ..Memory::default()
        });
        Self { people, memory }
    }
}
impl Village {
    pub fn people(&self) -> [Resident; RESIDENTS] {
        self.people
    }
    pub fn step(&mut self, map: &Layout, v: &View, callers: [bool; MAX]) {
        let previous = self.people;
        for (i, person) in self.people.iter_mut().enumerate() {
            if !person.body.alive {
                continue;
            }
            let r = &ROUTES[i];
            let mem = &mut self.memory[i];
            let a = &mut person.body;
            let here = a.pos;
            let mut nearest = None;
            let mut distance = if v.won { 4.4 } else { 2.75 };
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
            if let Some((who, where_to, loud)) = nearest {
                if (loud || mem.previous_slot != Some(who as u8)) && v.tick >= mem.next_greeting {
                    mem.attention = where_to;
                    mem.glance = if loud { 28 } else { 41 };
                    mem.previous_slot = Some(who as u8);
                    mem.next_greeting = v.tick + HZ as u64 * 6;
                    person.job = if loud { Job::Startled } else { Job::Greet };
                    person.phase = 0.;
                } else if mem.previous_slot == Some(who as u8) && mem.glance > 0 {
                    mem.attention = where_to;
                }
            } else {
                mem.previous_slot = None
            }
            if i == 2
                && mem.glance == 0
                && v.tick >= mem.next_greeting
                && here.dist(previous[1].body.pos) < 1.6
            {
                mem.attention = previous[1].body.pos;
                mem.glance = 34;
                mem.next_greeting = v.tick + 180;
                person.job = Job::Greet;
                person.phase = 0.;
            }
            let sleeping = v.clock >= DUSK;
            let mut stop = mem.stop as usize;
            if !sleeping && mem.work == 0 && here.dist(r.stops[stop]) < 0.08 {
                stop = (stop + 1) % 3;
                mem.stop = stop as u8;
            }
            let target = if sleeping { r.home } else { r.stops[stop] };
            // Keep both directions on the bridge until clear of its stone shoulders.
            let crossing = i == 3 && here.z.min(target.z) < -39.0 && here.z.max(target.z) > -38.0;
            let waypoint = p(-0.44, -37.96);
            let mut delta =
                if crossing && here.dist(waypoint) > 0.10 && (here.z < -38. || here.x < -0.68) {
                    waypoint - here
                } else {
                    target - here
                };
            let mut yaw = r.face[stop];
            let mut cadence = 0.51 + i as f32 * 0.057;
            a.moving = false;
            if mem.glance > 0 && !sleeping {
                mem.glance -= 1;
                yaw = (mem.attention - here).yaw();
                cadence = 0.98;
            } else if delta.len() > 0.08 {
                person.job = Job::Walk;
                let max_step = r.speed / HZ as f32;
                // Give way without imparting impulses to the player or a supported mass.
                for other in previous
                    .iter()
                    .filter(|n| n.id != person.id && n.body.alive)
                    .map(|n| n.body.pos)
                    .chain(v.players.iter().filter(|p| p.online).map(|p| p.body.pos))
                {
                    let away = here - other;
                    if away.len() < 0.68 && away.dot(delta) < 0. {
                        delta = delta.unit() + away.unit() * 1.46;
                    }
                }
                let to = here + delta.unit() * max_step.min(delta.len());
                if !map.blocks.iter().any(|b| b.contains(to, 0.23)) {
                    a.pos = to;
                    a.y = ground(to.x, to.z);
                    a.moving = true;
                }
                yaw = delta.yaw();
                cadence = r.speed / r.pace;
                if a.pos.dist(target) <= 0.08 {
                    mem.work = r.work
                }
            } else if sleeping {
                mem.glance = 0;
                person.job = Job::Rest;
                cadence = 0.16;
            } else {
                person.job = Job::Tend;
                mem.work = mem.work.saturating_sub(1);
            }
            let turn = (yaw - a.yaw + std::f32::consts::PI).rem_euclid(std::f32::consts::TAU)
                - std::f32::consts::PI;
            a.yaw += turn.clamp(-0.146, 0.146);
            person.phase = (person.phase + cadence / HZ as f32).fract();
        }
    }
}
#[cfg(test)]
mod tests {
    use super::*;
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
                assert!(q.z <= -32. && (person.body.y - ground(q.x, q.z)).abs() < 1e-4);
                assert!(
                    !map.blocks.iter().any(|b| b.contains(q, 0.2)),
                    "worker {i} entered a wall at {q:?}"
                );
                if (-40.9..-38.2).contains(&q.z) {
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
