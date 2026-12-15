use super::*;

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
