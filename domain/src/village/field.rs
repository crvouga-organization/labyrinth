//! A grain household looks after the crop and the fold. Only a visitor
//! can see whether the ears are ripe. Grass and grain occupy different
//! loads. Delivering the grass is a two-sided contact with the rack.
use super::{
    haul::{Trip, street_walk},
    provisions::Goods::Grain,
    *,
};
use wire::husbandry::{self, Farm};

#[derive(Debug, Clone, Copy, Serialize, Deserialize, PartialEq, Eq)]
enum Work {
    Drill,
    Reap,
    Fodder,
    Fold,
    Water,
    Return,
}
use Work::*;

impl Work {
    fn at(self, f: &Farm) -> P {
        match self {
            Drill => f.rows[0],
            Reap => f.rows[1],
            Fodder => f.pasture,
            Fold => f.shelter,
            Water => f.drink,
            Return => f.town,
        }
    }
    fn bit(self) -> u8 {
        1 << self as u8
    }
}

#[derive(Debug, Clone, Copy, Serialize, Deserialize, PartialEq, Eq)]
pub(super) struct Shift {
    task: Work,
    done: u8,
    effort: u16,
    bundle: bool,
    cutting: bool,
}

impl Shift {
    #[cfg(test)]
    pub(super) fn activity(self) -> &'static str {
        match self.task {
            Drill => "sow",
            Reap => "harvest",
            Fodder => "cut hay",
            Fold => "feed sheep",
            Water => "check water",
            Return => "return",
        }
    }

    // Choose a useful job within the remaining light. Avoid hauling a
    // full sack around the pasture when it can go straight to the mill.
    fn choose(&mut self, at: P, f: &Farm, seconds: f32, pace: f32) {
        let back = f.metres(at, f.town);
        let mut best = f32::NEG_INFINITY;
        self.task = Return;
        self.effort = 0;
        for task in [Fodder, Fold, Water, Drill, Reap] {
            if self.done & task.bit() != 0 || task == Fold && !self.bundle {
                continue;
            }
            let to = f.metres(at, task.at(f));
            let after = f.metres(task.at(f), f.town);
            if (to + after) / pace + 10. > seconds {
                continue;
            }
            // Loose grass should be put down before the carrier starts
            // cutting a full basket. A stop directly on the way costs little.
            let cost = to + 0.6 * (to + after - back);
            let priority = match task {
                Fold => 12.,
                Reap if self.done & Drill.bit() == 0 => -400.,
                Reap if self.done & (Fold.bit() | Water.bit()) != (Fold.bit() | Water.bit()) => {
                    -250.
                }
                _ => 0.,
            };
            if priority - cost > best {
                best = priority - cost;
                self.task = task;
            }
        }
    }

    fn next(&mut self, scene: &Scene<'_>, r: &Resident, m: &Mind, f: &Farm) {
        self.done |= self.task.bit();
        let pace = Trade::at(scene.streets, r.id as usize).pace * m.tempo;
        let left = DUSK.saturating_sub(scene.view.clock) as f32 / HZ as f32;
        let allowance = haul::street_walk(scene.streets, f.town, MILL) / pace;
        self.choose(r.body.pos, f, left - allowance, pace);
    }

    #[cfg(test)]
    pub(super) fn heading_home(self) -> bool {
        self.task == Return
    }
    pub(super) fn reaping(self) -> bool {
        self.task == Reap && self.cutting
    }
}

impl Village {
    /// Called once after the sheep have observed this tick of work.
    pub fn rack_received(&mut self, seed: u64, kilograms: u8) {
        if kilograms == 0 {
            return;
        }
        let id = husbandry::site(seed).farmer;
        let Some(Trip::Field(ref mut shift)) = self.minds[id].trip else {
            return;
        };
        if shift.task == Fold && shift.bundle {
            self.people[id].load_kg = self.people[id].load_kg.saturating_sub(kilograms);
            shift.bundle = false;
        }
    }

    pub fn cutting(&self) -> bool {
        self.people.iter().zip(&self.minds).any(|(r, m)| {
            r.body.alive
                && r.job == Job::Tend
                && match m.trip {
                    Some(Trip::Field(s)) => s.reaping(),
                    Some(Trip::Reaping) => true,
                    _ => false,
                }
        })
    }
}

impl Stores {
    pub(super) fn send_farmer(&mut self, mind: &mut Mind, r: &Resident, scene: &Scene<'_>) -> bool {
        let v = scene.view;
        if self.basket_away
            || self.check_after > v.tick
            || mind.load.is_some()
            || v.clock >= DUSK
            || mind.trip.is_some()
        {
            return false;
        }
        let f = husbandry::site(scene.map.seed);
        if r.id as usize != f.farmer {
            return false;
        }
        let pace = Trade::at(scene.streets, f.farmer).pace * mind.tempo;
        let out = street_walk(scene.streets, r.body.pos, SILL);
        let back = street_walk(scene.streets, f.town, MILL);
        if (DUSK - v.clock) as f32 / (HZ as f32)
            < (out + back + 2. * f.metres(f.town, f.rows[1])) / pace + 15.
        {
            return false;
        }
        self.basket_away = true;
        // Remember the day's visit even after the basket comes home.
        self.check_after = v.tick + u64::from(DAY - v.clock);
        mind.trip = Some(Trip::ToField);
        mind.goal = SILL as u8;
        true
    }
}

impl Mind {
    pub(super) fn field(
        &mut self,
        r: &mut Resident,
        others: &[Resident; RESIDENTS],
        scene: &Scene<'_>,
    ) -> bool {
        let f = husbandry::site(scene.map.seed);
        let at = r.body.pos;
        let mut s = match self.trip {
            Some(Trip::ToField) => {
                let distance = at.dist(f.town);
                if distance > 0.18 || self.speed > 0.10 {
                    let lead = walking::street_aim(scene, at, SILL);
                    self.stride(r, others, scene, lead, (distance - 0.11).max(0.));
                    return true;
                }
                let mut s = Shift {
                    task: Return,
                    done: 0,
                    effort: 0,
                    bundle: false,
                    cutting: false,
                };
                s.next(scene, r, self, f);
                s
            }
            Some(Trip::Field(s)) => s,
            _ => return false,
        };
        r.load_kg = self.load.map_or(0, |b| b.kg) + u8::from(s.bundle);
        let target = s.task.at(f);
        let distance = at.dist(target);
        let reach = if s.task == Return { 0.18 } else { 0.40 };
        if distance > reach || self.speed > 0.105 {
            self.trip = Some(Trip::Field(s));
            let obstacle = scene
                .view
                .players
                .iter()
                .filter(|p| p.online && p.body.alive)
                .map(|p| p.body.pos)
                .filter(|&q| q.dist(at) < 4. && q.dist(target) > 0.6)
                .min_by(|a, b| a.dist(at).total_cmp(&b.dist(at)));
            if let Some(lead) = f.lead(at, target, obstacle) {
                self.stride(r, others, scene, lead, (distance - reach * 0.75).max(0.));
            } else {
                self.pause(r, Job::Rest, target);
            }
            return true;
        }
        let view = scene.view;
        let mut worked = true;
        let mut face = target;
        let finished = match s.task {
            Return => {
                self.trip = Some(Trip::Unloading);
                self.goal = MILL as u8;
                r.load_kg = self.load.map_or(0, |b| b.kg);
                self.work = 2 * HZ as u16;
                return false;
            }
            Reap => {
                face = f.rows[1] + p(f.crop_side * 0.55, 0.);
                s.cutting |= u32::from(view.crop) >= DAY * 9 / 10;
                worked = s.cutting && view.crop > 0;
                if s.cutting && view.crop == 0 {
                    let kg = Trade::at(scene.streets, f.farmer).capacity;
                    self.load = Some(Load {
                        goods: Grain,
                        kg,
                        destination: MILL as u8,
                    });
                    r.load_kg = kg;
                }
                !worked
            }
            Fodder => {
                if s.effort >= 4 * HZ as u16 {
                    s.bundle = true;
                    r.load_kg = 1;
                }
                s.bundle
            }
            Drill => {
                face = f.rows[0] + p(f.crop_side * 0.55, 0.);
                s.effort >= 5 * HZ as u16
            }
            Water => {
                face = f.water;
                s.effort >= 4 * HZ as u16
            }
            Fold => {
                face = stock::manger(f.shelter, f.outward);
                s.effort >= 4 * HZ as u16
            }
        };
        self.pause(r, if worked { Job::Tend } else { Job::Rest }, face);
        s.effort = s.effort.saturating_add(1);
        if finished {
            if s.task == Fold && s.bundle {
                // A full rack leaves a bale in storage at the shelter.
                s.bundle = false;
                r.load_kg = 0;
            }
            s.next(scene, r, self, f);
        }
        self.trip = Some(Trip::Field(s));
        true
    }
}
