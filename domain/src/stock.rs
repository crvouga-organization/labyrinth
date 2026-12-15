//! Livestock and their forage. A shepherd can replenish the rack, but only an
//! animal at the rack can eat from it. The dry bank is shared by the flock.
//! The authority retains exact positions, routes, needs and memories.
use serde::{Deserialize, Serialize};
use wire::{
    DUSK, HZ, Job, P, Resident, View, basin, forward, gust,
    husbandry::{self, Farm},
    p,
    stock::{self, COUNT, Pose, Sheep},
    stream,
};

mod steer;
#[cfg(test)]
mod tests;

const DT: f32 = 1. / HZ as f32;
const SECOND: u16 = HZ as u16;
const BITE: u16 = 8;
const UNLOAD: u16 = 2 * SECOND;

#[derive(Clone, Copy, Serialize, Deserialize, PartialEq, Debug)]
enum Goal {
    Patch(usize),
    Rack,
    Bank,
    Bed,
    Away(P),
    /// Return to the grazing group after drinking, before peeling off for
    /// the rack, shelter, or another bite.
    Rejoin,
}

#[derive(Clone, Copy, Serialize, Deserialize, PartialEq, Debug)]
struct Ewe {
    pos: P,
    yaw: f32,
    pose: Pose,
    goal: Goal,
    next: P,
    rethink: u16,
    speed: f32,
    hunger: f32,
    thirst: f32,
    fatigue: f32,
    chew: u16,
    browse: u16,
    knows_hay: u16,
    worry: u16,
    calling: u16,
    quiet: u16,
    random: u64,
}

#[derive(Clone, Serialize, Deserialize, PartialEq, Debug)]
pub struct Flock {
    sheep: [Ewe; COUNT],
    patches: [Patch; 6],
    unloading: u16,
    fodder: u16,
    eaten: u32,
    watered: u32,
}

/// Grams of fresh grass. The local soil feeds growth in daylight. Keep the
/// fractional part between updates so even a dry patch eventually recovers.
#[derive(Clone, Copy, Serialize, Deserialize, PartialEq, Debug)]
struct Patch {
    capacity: u16,
    grams: u16,
    growth: f32,
}

impl Patch {
    fn new(seed: u64, q: P) -> Self {
        let damp = basin::island_soil(seed, q.x, q.z)
            .map_or_else(|| wire::country::moisture(seed, q.x, q.z), |s| s.damp);
        let fertility = wire::biome::island(seed).fertility;
        let capacity = (90. + 140. * damp.clamp(0., 1.) + 40. * fertility) as u16;
        Self {
            capacity,
            grams: capacity,
            growth: 0.,
        }
    }

    fn grow(&mut self) {
        if self.grams < self.capacity {
            self.growth += self.capacity as f32 / 180.;
            self.grams = (self.grams + self.growth as u16).min(self.capacity);
            self.growth = self.growth.fract();
        }
    }
}

fn rack(f: &Farm) -> P {
    stock::manger(f.shelter, f.outward)
}

fn destination(f: &Farm, goal: Goal, i: usize) -> P {
    match goal {
        Goal::Patch(k) => f.graze[k],
        Goal::Rack => stock::feeding_place(f.shelter, f.outward),
        Goal::Bank => f.drink,
        Goal::Rejoin => f.pasture,
        Goal::Bed => stock::bed(f.shelter, f.outward, i),
        Goal::Away(q) => q,
    }
}

impl Flock {
    pub fn new(seed: u64) -> Self {
        let f = husbandry::site(seed);
        let rotation = (stream(seed, 0x5348454550) % f.graze.len() as u64) as usize;
        let sheep = std::array::from_fn(|i| {
            let random = stream(seed, 0x45574500 + i as u64);
            let k = (2 * i + rotation) % f.graze.len();
            let pos = f.graze[k];
            Ewe {
                pos,
                yaw: (pos - f.pasture).yaw(),
                pose: Pose::Stand,
                goal: Goal::Patch(k),
                next: pos,
                rethink: 0,
                speed: 0.,
                hunger: 0.3 + (random % 31) as f32 * 0.01,
                thirst: 0.15 + (stream(random, 1) % 48) as f32 * 0.01,
                fatigue: (stream(random, 2) % 38) as f32 * 0.01,
                chew: (stream(random, 3) % HZ as u64) as u16,
                browse: (18 + (random % 21) as u16) * SECOND,
                knows_hay: 0,
                worry: 0,
                calling: 0,
                quiet: 0,
                random,
            }
        });
        Self {
            sheep,
            patches: f.graze.map(|q| Patch::new(seed, q)),
            unloading: 0,
            fodder: 0,
            eaten: 0,
            watered: 0,
        }
    }

    pub fn sheep(&self) -> stock::Flock {
        self.sheep.map(|e| Sheep {
            pos: e.pos,
            yaw: e.yaw,
            pose: e.pose,
        })
    }

    pub fn fodder_grams(&self) -> u16 {
        self.fodder
    }

    pub fn eaten_grams(&self) -> u32 {
        self.eaten
    }

    pub fn watered(&self) -> u32 {
        self.watered
    }

    /// Return the actual kilograms removed from the farmer's carried load.
    /// Interrupting the lift leaves the whole bunch on the carrier.
    fn unload(&mut self, f: &Farm, farmer: Option<Resident>) -> u8 {
        let tending = farmer.is_some_and(|r| {
            r.body.alive
                && !r.body.moving
                && r.job == Job::Tend
                && r.body.pos.dist(rack(f)) <= 1.55
                && r.body.pos.dist(f.shelter) <= 1.1
        });
        if !tending {
            self.unloading = 0;
        } else if self.unloading < UNLOAD {
            if farmer.is_none_or(|r| r.load_kg == 0) || self.fodder > stock::MANGER_GRAMS - 1000 {
                self.unloading = 0;
            } else {
                self.unloading += 1;
                if self.unloading == UNLOAD {
                    self.fodder += 1000;
                    return 1;
                }
            }
        }
        0
    }

    /// One authority tick. A slow decision cadence is independent of the
    /// continuous travel, call, swallowing and unloading clocks.
    pub fn step(&mut self, seed: u64, view: &View, farmer: Option<Resident>) -> u8 {
        let f = husbandry::site(seed);
        let delivered = self.unload(f, farmer);
        if view.clock < DUSK && view.tick.is_multiple_of(HZ as u64) {
            for patch in &mut self.patches {
                patch.grow();
            }
        }
        let old = self.sheep;
        let mut here = old.map(|e| e.pos);
        let mut claims = old.map(|e| e.goal);
        for (i, e) in self.sheep.iter_mut().enumerate() {
            e.tick_needs(view);
            if delivered > 0 && e.pos.dist(rack(f)) < 18. {
                // The rustle of an armful being tipped into the rack.
                e.knows_hay = 36 * SECOND;
            }
            if view.tick.wrapping_add(i as u64).is_multiple_of(6) || delivered > 0 {
                if e.pos.dist(rack(f)) < 2.5 {
                    e.knows_hay = if self.fodder > 0 { 36 * SECOND } else { 0 };
                }
                e.sense(f, view, &old, i);
                let splash = farmer.is_some_and(|r| {
                    r.body.alive
                        && r.job == Job::Tend
                        && r.body.pos.dist(f.drink) < 1.2
                        && e.pos.dist(r.body.pos) < 14.
                });
                e.choose(
                    i,
                    f,
                    view.clock >= DUSK,
                    &here,
                    &claims,
                    &self.patches,
                    splash,
                );
                claims[i] = e.goal;
            }
            let goal = destination(f, e.goal, i);
            let reached = e.travel(i, f, goal, &here, view, farmer);
            if reached && e.calling == 0 {
                e.speed = 0.;
                e.pose = Pose::Stand;
                match e.goal {
                    Goal::Patch(k) => {
                        e.browse = e.browse.saturating_sub(1);
                        if e.hunger > 0.08 {
                            e.bite(&mut self.patches[k].grams);
                        }
                    }
                    Goal::Rack => {
                        if e.face(rack(f)) && e.pos.dist(rack(f)) <= stock::FEED_REACH {
                            let eaten = e.bite(&mut self.fodder);
                            self.eaten = self.eaten.saturating_add(u32::from(eaten));
                        }
                    }
                    Goal::Bank => {
                        if e.face(f.water) && e.thirst > 0.05 {
                            e.pose = Pose::Drink;
                            e.thirst -= 0.18 * DT;
                            if e.thirst <= 0.05 {
                                e.thirst = 0.;
                                e.turn_to(Goal::Rejoin);
                                self.watered = self.watered.saturating_add(1);
                            }
                        }
                    }
                    Goal::Bed => {
                        e.face(e.pos - p(f.outward.z, -f.outward.x));
                        e.pose = Pose::Rest;
                        e.fatigue = (e.fatigue - 0.065 * DT).max(0.);
                    }
                    Goal::Away(_) | Goal::Rejoin => e.pose = Pose::Alert,
                }
            }
            if e.calling > 0 {
                e.pose = Pose::Bleat;
            }
            here[i] = e.pos;
        }
        delivered
    }
}

impl Ewe {
    fn tick_needs(&mut self, view: &View) {
        self.knows_hay = self.knows_hay.saturating_sub(1);
        self.worry = self.worry.saturating_sub(1);
        self.calling = self.calling.saturating_sub(1);
        self.quiet = self.quiet.saturating_sub(1);
        let awake = if self.pose == Pose::Rest { 0.12 } else { 1. };
        self.hunger = (self.hunger + DT * (0.005 * awake + 0.001 * self.speed)).min(1.);
        self.thirst = (self.thirst + DT * (0.004 * awake + 0.001 * self.speed)).min(1.);
        // The same gust bending the field increases exposure in open ground.
        if self.pose != Pose::Rest && view.tick.is_multiple_of(6) {
            let wind = gust(self.pos, view.tick as f32 * DT);
            let effort = 0.003 + self.speed * 0.002 + 0.004 * wind * wind;
            self.fatigue = (self.fatigue + 6. * DT * effort).min(1.);
        }
    }

    fn bite(&mut self, grams: &mut u16) -> u16 {
        if *grams == 0 {
            return 0;
        }
        if self.chew == 0 {
            self.random = stream(self.random, 2);
            self.chew = 34 + (self.random % 18) as u16;
        }
        self.chew -= 1;
        if self.chew >= 12 {
            self.pose = Pose::Graze;
        }
        if self.chew != 15 {
            return 0;
        }
        let amount = (*grams).min(BITE);
        self.hunger = (self.hunger - amount as f32 * 0.006).max(0.);
        *grams -= amount;
        amount
    }
}
