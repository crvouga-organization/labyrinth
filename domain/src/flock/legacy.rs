use super::*;

impl Flock {
    /// Snapshot for a checkpoint written in an earlier market frame.
    pub fn translated(&self, delta: P) -> Self {
        let mut copy = self.clone();
        for (b, h) in copy.birds.iter_mut().zip(&mut copy.habits) {
            b.pos = b.pos + delta;
            h.aim = h.aim + delta;
            h.fled_from = h.fled_from + delta;
        }
        copy.grain.translate(delta);
        copy
    }

    /// Checkpoints from the fixed port retain each bird's identity, hunger,
    /// reaction and flight. Only local addresses and support have changed.
    pub fn resurvey(&mut self, map: &Layout) {
        self.resurvey_at(map, crate::village::market_shift(map.seed));
    }

    pub fn resurvey_at(&mut self, map: &Layout, shift: P) {
        let district = lanes::streets(map.seed);
        self.grain.resurvey(district, shift);
        let mut occupied = Vec::with_capacity(BIRDS);
        for (b, h) in self.birds.iter_mut().zip(&mut self.habits) {
            let old = b.pos;
            let unchanged = shift == P::default()
                && !district.wooded(old)
                && !map.blocks.iter().any(|wall| wall.contains(old, FOOTPRINT))
                && (b.airborne || footing(map.seed, old).is_some());
            if !unchanged {
                b.pos = crate::village::resettle(district, old + shift, &occupied, ROOM)
                    .expect("no free space in the market court");
            }
            occupied.push(b.pos);
            if h.appetite.feeding && !self.grain.within_reach(map.seed, b.pos) {
                h.appetite.feeding = false;
            }
            // v4..10 did not retain old terrain samples. The old flight
            // target and hop clock give a bounded clearance on the new bed.
            let clearance = if b.airborne {
                h.height.clamp(0.12, 3.)
            } else if !h.appetite.feeding {
                let u = h.wait.min(HOP) as f32 / HOP as f32;
                0.36 * u * (1. - u)
            } else {
                0.
            };
            let floor = surface(map.seed, b.pos);
            let height = if b.airborne { 4.5 } else { 0.1 };
            if !unchanged || !(0.0..=height).contains(&(b.y - floor)) {
                b.y = floor + clearance;
            }
            h.aim = h.aim + shift;
            h.fled_from = h.fled_from + shift;
        }
    }
}

/// Exact pre-spill bincode tail. No food inventory existed in this format.
#[derive(Serialize, Deserialize)]
pub struct LegacyFlock {
    birds: [Bird; BIRDS],
    habits: [LegacyHabit; BIRDS],
}

impl LegacyFlock {
    pub fn translated(mut self, delta: P) -> Self {
        for (b, h) in self.birds.iter_mut().zip(&mut self.habits) {
            b.pos = b.pos + delta;
            h.patch = h.patch + delta;
        }
        self
    }
}

#[derive(Serialize, Deserialize)]
struct LegacyHabit {
    random: u64,
    wait: u16,
    flight: u16,
    height: f32,
    patch: P,
}

impl From<LegacyFlock> for Flock {
    fn from(old: LegacyFlock) -> Self {
        Self {
            birds: old.birds,
            habits: old.habits.map(|h| Habit {
                wait: h.wait,
                flight: h.flight,
                height: h.height,
                // Finish an existing flight without creating food at its aim.
                aim: h.patch,
                ..Habit::new(h.random)
            }),
            grain: Grain::default(),
        }
    }
}

impl From<&Flock> for LegacyFlock {
    fn from(flock: &Flock) -> Self {
        Self {
            birds: flock.birds,
            habits: flock.habits.each_ref().map(|h| LegacyHabit {
                random: h.random,
                wait: h.wait,
                flight: h.flight,
                height: h.height,
                patch: h.aim,
            }),
        }
    }
}

#[test]
fn a_matching_inlet_keeps_flight_height_and_a_real_spill() {
    let map = crate::layout(7, crate::Rules::load());
    let mut flock = Flock::new(map.seed);
    let q = flock.birds[0].pos;
    flock.spill(q, 4);
    let mut v = View::default();
    v.players[0].online = true;
    v.players[0].body.pos = q + p(0., 0.3);
    flock.step(&map, &v, &[Resident::default(); RESIDENTS], [true; MAX]);
    assert!(flock.birds[0].airborne);
    let snapshot = serde_json::to_vec(&flock).unwrap();
    flock.resurvey_at(&map, P::default());
    assert_eq!(serde_json::to_vec(&flock).unwrap(), snapshot);
    let delta = p(6., -3.);
    let mut moved = flock.translated(delta * -1.);
    moved.resurvey_at(&map, delta);
    assert!(moved.grain.within_reach(map.seed, q));
    assert_eq!(moved.grain_grams(), 4);
    assert!(moved.birds[0].pos.dist(flock.birds[0].pos) < 0.0001);
}
