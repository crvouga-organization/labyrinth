use super::*;

impl Flock {
    /// Checkpoints from the fixed port retain each bird's identity, hunger,
    /// reaction and flight. Only local addresses and support have changed.
    pub fn resurvey(&mut self, map: &Layout) {
        let shift = crate::village::market_shift(map.seed);
        let district = lanes::streets(map.seed);
        self.grain.resurvey(district, shift);
        let mut occupied = Vec::with_capacity(BIRDS);
        for (b, h) in self.birds.iter_mut().zip(&mut self.habits) {
            let old = b.pos;
            b.pos = crate::village::resettle(district, old + shift, &occupied, ROOM)
                .expect("no free space in the market court");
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
            b.y = port::floor(map.seed, b.pos) + clearance;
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
