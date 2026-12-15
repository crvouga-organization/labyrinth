//! People notice nearby work, keep track of who carried what, and follow the
//! shared street survey. No itinerary knows about the player or review camera.
use harbor::Grip;
use serde::{Deserialize, Serialize};
use wire::{lanes::*, *};

mod field;
mod haul;
mod home;
mod intent;
mod legacy;
mod provisions;
mod trading;
mod walking;

use intent::Scene;
pub use legacy::{InlandVillage, LegacyVillage, VillageV9, market_shift as legacy_offset};
pub(crate) use legacy::{market_shift, resettle};
pub use provisions::Delivery;
use provisions::{Load, Stores, Trade};

// Horizontal reach from a worker's feet to the shared working frontage.
const REACH: f32 = 0.82;

#[derive(Clone, Default, Serialize, Deserialize)]
pub struct Village {
    people: [Resident; RESIDENTS],
    minds: [Mind; RESIDENTS],
    stores: Stores,
}

#[derive(Clone, Default, Serialize, Deserialize)]
struct Mind {
    trip: Option<haul::Trip>,
    goal: u8,
    load: Option<Load>,
    speed: f32,
    cycle: f32,
    tempo: f32,
    blocked: u16,
    work: u16,
    glance: u16,
    cooldown: u64,
    attention: P,
    alarmed: bool,
    interrupted: Option<P>,
    last_alarm: u64,
    random: u64,
    trips: u32,
    hunger: u16,
    fatigue: u16,
    interest: [f32; HOMES],
    observed: [u8; HOMES],
    since: [u16; HOMES],
    caution: u64,
    last_object: Option<(P, u64)>,
}

impl Village {
    /// At landfall the last trading years have passed. Keep the surveyed
    /// addresses even on a deserted island. A returning crew may still see
    /// the tenants' old workshops and paths, but nobody works them.
    pub fn settled(seed: u64) -> Self {
        let mut village = Self::new(seed);
        if wire::commerce::site(seed).abandoned {
            for resident in &mut village.people {
                resident.body.alive = false;
            }
        }
        village
    }
    /// The occupied census, also used for historic saves and comparisons
    /// against a port with the same addresses and no loss of trade.
    pub fn new(seed: u64) -> Self {
        let paths = streets(seed);
        let people = std::array::from_fn(|i| {
            let home = dwelling(seed, i);
            let pos = home.bed;
            Resident {
                id: i as u8,
                body: Actor {
                    pos,
                    y: home.floor,
                    yaw: p(home.outward.z, -home.outward.x).yaw(),
                    alive: true,
                    moving: false,
                },
                job: Job::Sleep,
                phase: (stream(seed, 72 + i as u64) % 500) as f32 / 500.,
                load_kg: 0,
            }
        });
        let minds = std::array::from_fn(|i| {
            let random = stream(seed, 117 + i as u64);
            let mut mind = Mind {
                random,
                goal: (HOMES + i) as u8,
                tempo: 0.9 + (stream(random, 39) % 200) as f32 * 0.001,
                hunger: (stream(random, 41) % (HZ as u64 * 64)) as u16,
                interest: std::array::from_fn(|j| {
                    0.7 + (stream(random, 90 + j as u64) % 660) as f32 * 0.001
                }),
                observed: [u8::MAX; HOMES],
                since: std::array::from_fn(|j| {
                    (stream(random, 150 + j as u64) % (HZ as u64 * 42)) as u16
                }),
                ..Default::default()
            };
            if let Some(home) = paths.household(i) {
                let workplaces = Trade::at(paths, i).workplaces;
                let goal = *workplaces
                    .iter()
                    .min_by(|&&a, &&b| {
                        let distance = |goal| paths.destination(goal).dist(home.workplace);
                        distance(a).total_cmp(&distance(b))
                    })
                    .unwrap();
                mind.start_day(home, goal);
            }
            mind
        });
        Self {
            people,
            minds,
            stores: Stores::open(seed),
        }
    }

    /// Historical saves and street fixtures predate private interiors.
    #[doc(hidden)]
    pub fn on_street(seed: u64) -> Self {
        let mut village = Self::new(seed);
        for r in &mut village.people {
            let q = dwelling(seed, r.id as usize).approach;
            r.body.pos = q;
            r.body.y = port::floor(seed, q);
            r.job = Job::Rest;
        }
        village
    }

    pub fn people(&self) -> [Resident; RESIDENTS] {
        self.people
    }

    /// Resolve contested claims after every worker has perceived and moved.
    /// Only the authority may actually assign the grip, once per tick.
    pub fn claimant(&self, map: &Layout, v: &View) -> Option<u8> {
        if v.cargo.grip != Grip::Free || !v.cargo.item.alive || v.won || v.wipe || v.clock >= DUSK {
            return None;
        }
        let scene = Scene {
            map,
            view: v,
            streets: streets(map.seed),
            calls: [false; MAX],
        };
        let item = v.cargo.item;
        self.people
            .iter()
            .zip(&self.minds)
            .filter_map(|(r, m)| {
                let (_, seen) = m.last_object?;
                if v.tick.saturating_sub(seen) > 7
                    || m.glance > 0
                    || m.load.is_some()
                    || !r.body.alive
                    || m.caution > v.tick
                    || !scene.reach(r.body, item)
                    || forward(r.body.yaw).dot(item.pos - r.body.pos) < -0.1
                {
                    return None;
                }
                Some((r.body.pos.dist(item.pos), r.id))
            })
            .min_by(|l, r| l.0.total_cmp(&r.0).then(l.1.cmp(&r.1)))
            .map(|(_, id)| id)
    }

    pub fn step(&mut self, map: &Layout, v: &View, calls: [bool; MAX]) -> [Delivery; RESIDENTS] {
        self.stores.grind(port::current::drive(map.seed), v.tick);
        let previous = self.people;
        let scene = Scene {
            streets: streets(map.seed),
            map,
            view: v,
            calls,
        };
        let mut events = [Delivery::default(); RESIDENTS];
        for (i, (r, m)) in self.people.iter_mut().zip(&mut self.minds).enumerate() {
            if !r.body.alive {
                continue;
            }
            m.advance_needs(*r);
            if m.threshold(r, &previous, &scene) {
                continue;
            }
            m.perceive(*r, &previous, &scene);
            if m.observe(r, &previous, &scene) {
                continue;
            }
            if m.pursue(r, &previous, &scene) {
                continue;
            }
            if m.haul(r, &previous, &scene) {
                continue;
            }
            // Reassess the remaining walk while waiting in a queue. The
            // original estimate was made before meeting the other workers.
            // Never abandon a paid load, even if that means getting home late.
            if m.load.is_none()
                && m.trip.is_none()
                && (m.goal as usize) < HOMES
                && (v.clock >= DUSK
                    || (v.clock + 270 * HZ >= DUSK
                        && (v.tick + i as u64).is_multiple_of(u64::from(HZ))
                        && !m.fits_day(*r, &scene, m.goal as usize)))
            {
                m.goal = (HOMES + i) as u8;
                m.trip = Some(haul::Trip::Returning);
            }
            let goal = m.goal as usize;
            let at = scene.streets.destination(goal);
            let dist = at.dist(r.body.pos);
            // A worker can unload within arm's reach of the surveyed
            // frontage. Stop on the near side, leaving room for a neighbour.
            let close = if goal >= HOMES { 0.27 } else { REACH };
            if dist > close || m.speed > 0.12 {
                let lead = walking::street_aim(&scene, r.body.pos, goal);
                let remaining = if dist <= close {
                    0.
                } else {
                    dist - close * 0.72
                };
                m.stride(r, &previous, &scene, lead, remaining);
                continue;
            }
            let off_duty = goal >= HOMES;
            if !off_duty && !scene.counter_clear(r.body.pos, at) {
                // Keep the load and the unfinished work until the frontage
                // is accessible again. An obstructed shelf reveals no stock.
                m.pause(r, Job::Rest, at);
                continue;
            }
            let trade = Trade::at(scene.streets, i);
            if v.clock < DUSK
                && self.stores.awaiting_food(goal, trade, m)
                && let Some(carrier) = scene.incoming(*r, at, &previous)
            {
                // At an empty stall it pays to wait and watch the basket.
                // Once the carrier leaves or unloads, try the counter again.
                m.pause(r, Job::Rest, carrier);
                continue;
            }
            if off_duty && (v.clock >= DUSK || m.trip == Some(haul::Trip::Returning)) {
                m.trip = Some(haul::Trip::Threshold);
                m.threshold(r, &previous, &scene);
                continue;
            }
            let watch = match goal {
                WELL => inlet::site(map.seed).well,
                MARKET => inlet::site(map.seed).market,
                MILL => terrain::plots(map.seed)[terrain::MILL].center,
                INN => terrain::plots(map.seed)[terrain::INN].center,
                LIGHT => harbor::beacon(map.seed),
                SHORE | QUAY => harbor::berth(map.seed),
                SILL => scene.streets.trail(1),
                _ => at,
            };
            m.pause(r, if off_duty { Job::Rest } else { Job::Tend }, watch);
            if m.work > 0 {
                m.work -= 1;
                continue;
            }
            if !off_duty {
                let dispatch = v.clock < DUSK
                    && m.trip != Some(haul::Trip::Unloading)
                    && self.stores.can_dispatch(goal, trade, m, *r, &scene);
                let mut event = self.stores.visit(goal, trade, m, dispatch);
                if goal == MILL {
                    self.stores.basket_at_mill(m);
                }
                event.at = r.body.pos;
                events[i] = event;
                m.since[goal] = 0;
                m.trips = m.trips.saturating_add(1);
                r.load_kg = m.load.map_or(0, |q| q.kg);
            }
            if self.stores.send_farmer(m, r, &scene) {
                continue;
            }
            let next = m.next_goal(*r, &scene);
            if m.load.is_none() && m.trip.is_none() && !m.fits_day(*r, &scene, next) {
                m.goal = (HOMES + i) as u8;
                m.trip = Some(haul::Trip::Returning);
            } else {
                m.goal = next as u8;
            }
            // Time spent handling a load is related to its weight. Fishermen
            // wait on the sea, porters set down a parcel and leave sooner.
            let patience = if matches!(m.goal as usize, SHORE | QUAY) {
                6
            } else {
                2
            };
            m.work = HZ as u16 * patience + (m.random % 101) as u16 + u16::from(r.load_kg) * 5;
        }
        self.stores.grow(v.clock < DUSK);
        events
    }
}

impl Mind {
    fn start_day(&mut self, home: &Household, goal: usize) {
        // Unmet needs increase immediate food demand. Last season's
        // work traffic gives the familiar counter a head start in memory.
        // Actual meetings and observed supplies take over once walking.
        let mouths = u16::from(home.residents).max(1);
        let missing = u16::from(home.shortfall).min(mouths);
        self.hunger = self
            .hunger
            .saturating_add((24 * HZ * u32::from(missing) / u32::from(mouths)) as u16);
        let work = home.trips.saturating_sub(mouths.div_ceil(2));
        let per_worker = f32::from(work) / f32::from(home.adults().max(1));
        self.since[goal] =
            self.since[goal].saturating_add((per_worker.min(15.) * HZ as f32) as u16);
    }

    fn advance_needs(&mut self, r: Resident) {
        self.hunger = self.hunger.saturating_add(1);
        self.fatigue = if r.body.moving {
            self.fatigue.saturating_add(1 + u16::from(r.load_kg / 5))
        } else {
            self.fatigue.saturating_sub(3)
        };
        for value in &mut self.since {
            *value = value.saturating_add(1);
        }
    }

    fn pause(&mut self, r: &mut Resident, job: Job, aim: P) {
        if r.job != job {
            r.phase = 0.;
        }
        r.body.moving = false;
        self.speed = 0.;
        self.blocked = 0;
        walking::face(r, aim, 3.6);
        r.job = job;
        let cadence = if job == Job::Rest { 0.21 } else { 0.58 };
        r.phase = (r.phase + cadence * self.tempo / HZ as f32).fract();
    }

    fn observe(
        &mut self,
        r: &mut Resident,
        others: &[Resident; RESIDENTS],
        scene: &Scene<'_>,
    ) -> bool {
        if self.glance == 0 {
            if let Some(spot) = self.interrupted {
                let distance = r.body.pos.dist(spot);
                if distance > 0.045 && self.blocked < HZ as u16 {
                    self.stride(r, others, scene, spot, distance);
                    return true;
                }
                self.interrupted = None;
                self.speed = 0.;
            }
            return false;
        }
        if self.speed > 0.115 {
            // Momentum carries a startled pedestrian another step or two.
            self.stride(r, others, scene, r.body.pos + forward(r.body.yaw), 0.);
        } else {
            self.pause(
                r,
                if self.alarmed {
                    Job::Startled
                } else {
                    Job::Greet
                },
                self.attention,
            );
            if let Some(spot) = self.interrupted {
                let away = (spot - self.attention).unit();
                // The interrupted worker takes a short step back if the
                // actual floor behind them admits it, staying face to face.
                let seconds = 1. / HZ as f32;
                let comfort = (2.9 - spot.dist(self.attention)).clamp(0., 0.56);
                let space = (comfort - r.body.pos.dist(spot)).max(0.);
                let back = walking::room(*r, others, scene, away * space.min(0.82 * seconds));
                let at = r.body.pos + back;
                if self.glance > 6
                    && back.len() > 0.001
                    && if let Some(track) = self.trip.filter(|trip| trip.on_track()) {
                        track.clear(scene, r.body.pos, at)
                    } else {
                        walking::traverse(scene.streets, scene.map, r.body.pos, at)
                    }
                {
                    r.body.pos = at;
                    r.body.y = port::floor(scene.map.seed, at);
                    r.body.moving = true;
                }
            }
            self.glance -= 1;
        }
        true
    }

    fn pursue(
        &mut self,
        r: &mut Resident,
        others: &[Resident; RESIDENTS],
        scene: &Scene<'_>,
    ) -> bool {
        let v = scene.view;
        let carrying = v.cargo.grip == Grip::Resident(r.id);
        if carrying {
            self.last_object = None;
            self.caution = v.tick + u64::from(45 * HZ);
            self.goal = HOMES as u8 + r.id;
            r.load_kg = harbor::MASS as u8;
            let home = scene.streets.destination(self.goal as usize);
            let distance = r.body.pos.dist(home);
            if distance > 0.42 || self.speed > 0.12 {
                let lead = scene
                    .streets
                    .lead(r.body.pos, self.goal as usize)
                    .unwrap_or(r.body.pos);
                self.stride(r, others, scene, lead, (distance - 0.32).max(0.));
            } else {
                self.pause(r, Job::Rest, v.cargo.item.pos);
            }
            return true;
        }
        r.load_kg = self.load.map_or(0, |load| load.kg);
        let Some((at, seen)) = self.last_object else {
            return false;
        };
        let d = r.body.pos.dist(at);
        // The cargo can sit below a worker's feet on a downhill street.
        // A horizontal arm's length alone cannot establish hand contact.
        // Keep closing the gap until the carrying stance is reached.
        const STANCE: f32 = 0.53;
        if v.tick.saturating_sub(seen) > u64::from(4 * HZ)
            || v.clock >= DUSK
            || !scene.map.visible(r.body.pos, at, v, 0.75)
            || (d < REACH && v.cargo.grip != Grip::Free)
            || (d < STANCE + 0.03 && !scene.reach(r.body, v.cargo.item))
        {
            self.last_object = None;
            return false;
        }
        self.stride(r, others, scene, at, (d - STANCE).max(0.));
        true
    }
}

#[cfg(test)]
mod day;
#[cfg(test)]
mod tests;
