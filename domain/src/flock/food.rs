use super::*;

// Model a 40 mg kernel and loose grain scattered within a step of the sack.
const KERNELS_PER_GRAM: u32 = 25;
pub(super) const REACH: f32 = 0.42;
pub(super) const SITES: usize = 16;
const MEAL: u16 = (7 * HZ) as u16; // ticks of hunger relieved by one kernel
const EMPTY: u16 = 8 * MEAL;

fn in_reach(seed: u64, here: P, patch: P) -> bool {
    let rise = port::floor(seed, patch) - port::floor(seed, here);
    rise.abs() < 0.17 && here.dist(patch).hypot(rise) <= REACH
}

#[derive(Clone, Serialize, Deserialize)]
pub(super) struct Appetite {
    pub(super) feeding: bool,
    hunger: u16,
}

impl Appetite {
    pub(super) fn new(random: u64) -> Self {
        Self {
            feeding: false,
            hunger: (stream(random, 92) % u64::from(EMPTY)) as u16,
        }
    }

    pub(super) fn tick(&mut self, flying: bool) {
        self.hunger = self.hunger.saturating_add(1 + u16::from(flying)).min(EMPTY);
    }

    pub(super) fn hungry(&self) -> bool {
        // Once settled at a spill, finish the meal before leaving.
        self.hunger >= if self.feeding { MEAL } else { 3 * MEAL }
    }
}

#[derive(Clone, Copy, Default, Serialize, Deserialize)]
struct Patch {
    at: P,
    kernels: u32,
}

#[derive(Clone, Default, Serialize, Deserialize)]
pub(super) struct Grain {
    patches: [Patch; SITES],
}

impl Flock {
    /// Loose grain at a carrier's actual unloading position, in metres.
    /// A spill does not notify birds or change their destinations.
    pub fn spill(&mut self, at: P, grams: u16) {
        if grams == 0 || !at.x.is_finite() || !at.z.is_finite() {
            return;
        }
        let sites = &mut self.grain.patches;
        let kernels = u32::from(grams) * KERNELS_PER_GRAM;
        if let Some(patch) = sites
            .iter_mut()
            .find(|p| p.kernels > 0 && p.at.dist(at) < REACH * 0.5)
        {
            patch.kernels = patch.kernels.saturating_add(kernels);
        } else {
            // Reuse exhausted sites first. At capacity discard the smallest
            // remnant instead of moving old grain to a distant new address.
            let slot = sites.iter_mut().min_by_key(|p| p.kernels).unwrap();
            *slot = Patch { at, kernels };
        }
    }

    /// Total grams, rounded up so zero always means no kernels remain.
    pub fn grain_grams(&self) -> u32 {
        let kernels: u64 = self
            .grain
            .patches
            .iter()
            .map(|p| u64::from(p.kernels))
            .sum();
        kernels.div_ceil(u64::from(KERNELS_PER_GRAM)) as u32
    }
}

impl Grain {
    pub(super) fn translate(&mut self, delta: P) {
        for patch in self.patches.iter_mut().filter(|p| p.kernels > 0) {
            patch.at = patch.at + delta;
        }
    }

    pub(super) fn within_reach(&self, seed: u64, at: P) -> bool {
        self.patches
            .iter()
            .any(|p| p.kernels > 0 && in_reach(seed, at, p.at))
    }

    pub(super) fn resurvey(&mut self, district: lanes::Streets<'_>, shift: P) {
        for patch in self.patches.iter_mut().filter(|p| p.kernels > 0) {
            patch.at = crate::village::resettle(district, patch.at + shift, &[], 0.)
                .unwrap_or_else(|| district.destination(lanes::MARKET));
        }
    }

    /// Called only between ground hops. A visible cluster is easier to find,
    /// but interference makes a less crowded spill worth travelling to.
    pub(super) fn forage(
        &mut self,
        habit: &mut Habit,
        here: P,
        street: &Street<'_>,
        feeders: &[Option<P>; BIRDS],
    ) -> Option<P> {
        let hungry = habit.appetite.hungry();
        habit.appetite.feeding = false;
        if !hungry {
            return None;
        }
        let sight = 3. + 4. * f32::from(habit.appetite.hunger) / f32::from(EMPTY);
        let mut best = f32::INFINITY;
        let mut choice = None;
        for patch in &mut self.patches {
            if patch.kernels == 0 || habit.alarm > 0 && habit.fled_from.dist(patch.at) < 2. {
                continue;
            }
            let distance = here.dist(patch.at);
            if distance > sight + 2. {
                continue;
            }
            let crowd = feeders
                .iter()
                .flatten()
                .filter(|q| {
                    **q != here
                        && q.dist(patch.at) <= REACH
                        && street.map.clear_at(here, **q, street.view.gate, 0.15)
                })
                .count();
            if distance > sight && crowd == 0 {
                continue;
            }
            let cost = distance + 0.9 * crowd as f32
                - patch.kernels.min(KERNELS_PER_GRAM) as f32 / KERNELS_PER_GRAM as f32;
            if cost < best && street.accessible(here, patch.at) {
                best = cost;
                choice = Some(patch);
            }
        }
        let patch = choice?;
        if in_reach(street.map.seed, here, patch.at) {
            patch.kernels -= 1;
            habit.appetite.hunger -= MEAL;
            habit.appetite.feeding = true;
        }
        Some(patch.at)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_walkable_crest_can_hide_a_meal_from_a_ground_bird() {
        let mut hidden = 0;
        let mut visible = 0;
        for &seed in wire::worlds::installed() {
            let map = crate::layout(seed, crate::Rules::load());
            let street = Street {
                map: &map,
                view: &View::default(),
                people: &[Resident::default(); RESIDENTS],
                callers: [false; MAX],
            };
            let paths = lanes::streets(seed);
            let here = market_lane(seed);
            for dir in [p(1., 0.), p(-1., 0.), p(0., 1.), p(0., -1.)] {
                let at = here + dir * 4.;
                if !map.clear_at(here, at, 0., 0.15)
                    || !(1..=8).all(|j| paths.clear(here + dir * (j as f32 * 0.5)))
                {
                    continue;
                }
                // Measure the height of the crest at the terrain vertices.
                // The hungry bird is four metres away with no other diners.
                let eye = port::floor(seed, here) + 0.15;
                let tip = port::floor(seed, at) + 0.03;
                let crest = (1..8)
                    .map(|i| {
                        let t = i as f32 / 8.;
                        port::floor(seed, here + dir * (t * 4.)) - (eye + (tip - eye) * t)
                    })
                    .fold(f32::NEG_INFINITY, f32::max);
                if crest.abs() < 0.01 {
                    continue;
                }
                let mut flock = Flock::new(seed);
                flock.spill(at, 1);
                let h = &mut flock.habits[0];
                h.appetite.hunger = EMPTY;
                let seen = flock.grain.forage(h, here, &street, &[None; BIRDS]);
                if crest > 0. {
                    assert_eq!(seen, None, "page {seed} over crest {crest}");
                    hidden += 1;
                } else {
                    assert_eq!(seen, Some(at), "page {seed} clear slope {crest}");
                    visible += 1;
                }
                assert!(!h.appetite.feeding);
            }
        }
        assert!(
            hidden > 0 && visible > 0,
            "hidden {hidden}, visible {visible}"
        );
    }

    #[test]
    fn nearby_deposits_merge_and_the_last_kernel_has_one_owner() {
        let map = crate::layout(7, crate::Rules::load());
        let mut flock = Flock::new(7);
        let at = market_lane(7);
        flock.spill(at, 1);
        flock.spill(at + p(0.1, 0.), 1);
        assert_eq!(flock.grain_grams(), 2);
        let [first, rest @ ..] = &flock.grain.patches;
        assert_eq!(first.kernels, 2 * KERNELS_PER_GRAM);
        assert!(rest.iter().all(|q| q.kernels == 0));
        let mut pecks = 0;
        for _ in 0..90 * HZ {
            let before = flock.grain.patches[0].kernels;
            let ready = flock.habits.each_ref().map(|h| h.wait == 0);
            flock.step(
                &map,
                &View::default(),
                &[Resident::default(); RESIDENTS],
                [false; MAX],
            );
            let bites = flock
                .habits
                .iter()
                .zip(ready)
                .filter(|(h, ready)| *ready && h.appetite.feeding)
                .count() as u32;
            assert_eq!(before - flock.grain.patches[0].kernels, bites);
            pecks += bites;
        }
        assert_eq!(pecks, 2 * KERNELS_PER_GRAM);
        assert_eq!(flock.grain_grams(), 0);
    }

    #[test]
    fn capacity_is_bounded_without_relocating_remnants() {
        let mut flock = Flock::new(7);
        let at = market_lane(7);
        for n in 0..SITES {
            flock.spill(at + p(n as f32, 0.), n as u16 + 1);
        }
        let before = flock.grain_grams();
        flock.spill(at, 0);
        flock.spill(p(f32::NAN, 0.), 1);
        assert_eq!(flock.grain_grams(), before);
        flock.spill(at + p(0., 2.), u16::MAX);
        flock.spill(at + p(0., 2.), u16::MAX);
        assert_eq!(flock.grain_grams(), before - 1 + 2 * u32::from(u16::MAX));
        assert_eq!(flock.grain.patches[0].at, at + p(0., 2.));
        assert_eq!(
            flock.grain.patches[0].kernels,
            2 * u32::from(u16::MAX) * KERNELS_PER_GRAM
        );
    }
}
