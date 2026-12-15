//! The village is a checkpoint tail. The old count, array order and numeric
//! types are deliberately frozen here. New households exist only in v9+.
use super::*;
mod v9;
pub use v9::VillageV9;

/// Translation from the fixed pre-inlet market into this surveyed town.
/// For a synthetic old checkpoint use the opposite displacement.
pub fn market_shift(seed: u64) -> P {
    inlet::site(seed).market - p(-3.8, -342.)
}

/// Keep all the precision of the old position when the same local spot
/// remains usable. Otherwise use the nearest connected street sample.
pub(crate) fn resettle(district: Streets<'_>, at: P, taken: &[P], spacing: f32) -> Option<P> {
    let fits = |q: P| district.clear(q) && taken.iter().all(|&p| q.dist(p) >= spacing);
    if fits(at) {
        return Some(at);
    }
    let mut nearest = None;
    let mut distance = f32::INFINITY;
    for i in 0..district.grid.cells() {
        let q = district.grid.position(i);
        let d = at.dist(q);
        if d < distance && fits(q) {
            nearest = Some(q);
            distance = d;
        }
    }
    nearest
}

#[derive(Clone, Copy, Default, Serialize, Deserialize)]
struct Former {
    id: u8,
    body: Actor,
    job: Job,
    phase: f32,
}

#[derive(Clone, Copy, Default, Serialize, Deserialize)]
struct Memory {
    stop: u8,
    work: u16,
    glance: u16,
    next_greeting: u64,
    attention: P,
    heard_call: bool,
    previous_slot: Option<u8>,
}

#[derive(Default, Serialize, Deserialize)]
pub struct LegacyVillage {
    people: [Former; 4],
    memory: [Memory; 4],
}

#[derive(Default, Serialize, Deserialize)]
struct Round {
    speed: f32,
    due: [i32; 3],
}

#[derive(Serialize, Deserialize)]
pub struct InlandVillage {
    village: LegacyVillage,
    rounds: [Round; 4],
}

impl From<&Village> for LegacyVillage {
    fn from(v: &Village) -> Self {
        Self {
            people: std::array::from_fn(|i| {
                let r = v.people[i];
                Former {
                    id: i as u8,
                    body: r.body,
                    job: r.job,
                    phase: r.phase,
                }
            }),
            memory: std::array::from_fn(|i| {
                let m = &v.minds[i];
                Memory {
                    work: m.work,
                    glance: m.glance,
                    next_greeting: m.cooldown,
                    attention: m.attention,
                    ..Default::default()
                }
            }),
        }
    }
}

impl From<&Village> for InlandVillage {
    fn from(v: &Village) -> Self {
        Self {
            village: v.into(),
            rounds: std::array::from_fn(|i| Round {
                speed: v.minds[i].speed,
                ..Default::default()
            }),
        }
    }
}

impl LegacyVillage {
    pub fn translated(mut self, delta: P) -> Self {
        for (r, m) in self.people.iter_mut().zip(&mut self.memory) {
            r.body.pos = r.body.pos + delta;
            m.attention = m.attention + delta;
        }
        self
    }

    pub fn settle(self, seed: u64) -> Village {
        let mut v = Village::new(seed);
        let district = streets(seed);
        let shift = market_shift(seed);
        let mut taken: Vec<_> = v.people[4..].iter().map(|r| r.body.pos).collect();
        for (i, former) in self.people.into_iter().enumerate() {
            if let Some(at) = resettle(district, former.body.pos + shift, &taken, 0.59) {
                let r = &mut v.people[i];
                r.body = former.body;
                r.body.pos = at;
                taken.push(at);
                r.body.y = port::floor(seed, r.body.pos);
                r.job = former.job;
                r.phase = former.phase;
                let m = &mut v.minds[i];
                m.work = self.memory[i].work;
                m.cooldown = self.memory[i].next_greeting;
                m.attention = self.memory[i].attention + shift;
                m.glance = self.memory[i].glance;
            }
        }
        v
    }
}
impl InlandVillage {
    pub fn translated(mut self, delta: P) -> Self {
        self.village = self.village.translated(delta);
        self
    }

    pub fn settle(self, seed: u64) -> Village {
        let mut v = self.village.settle(seed);
        for (i, round) in self.rounds.into_iter().enumerate() {
            v.minds[i].speed = round.speed;
        }
        v
    }
}
