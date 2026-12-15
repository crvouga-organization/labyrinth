//! A shortfall at the mill can send a free carrier into the country.
//! Only the person in the field sees the standing crop. The previous
//! return and available daylight determine when another trip is worthwhile.
use super::{provisions::Goods::Grain, *};

#[derive(Clone, Copy, Debug, PartialEq, Eq, Serialize, Deserialize)]
pub(super) enum Trip {
    Leaving,
    Out(u16),
    Reaping,
    Back(u16),
    Unloading,
}
impl Trip {
    pub(super) fn on_track(self) -> bool {
        matches!(self, Self::Out(_) | Self::Back(_) | Self::Reaping)
    }

    /// Uphill and downhill travel use the same certified strip, narrower
    /// than the compiler's tree and building clearance. A new obstruction
    /// can still stop a person who would otherwise cut through it.
    pub(super) fn clear(self, scene: &Scene<'_>, from: P, to: P) -> bool {
        let path = scene.streets;
        let (i, j) = match self {
            Self::Out(i) => (i as usize - 1, i as usize),
            Self::Back(i) => (i as usize + 1, i as usize),
            Self::Reaping => (path.trail_len() - 2, path.trail_len() - 1),
            _ => return false,
        };
        let a = path.trail(i);
        let edge = path.trail(j) - a;
        let u = ((to - a).dot(edge) / edge.dot(edge).max(0.001)).clamp(0., 1.);
        to.dist(a + edge * u) < 0.48
            && !scene.map.blocks.iter().any(|b| b.contains(to, 0.27))
            && !valley::blocked(scene.map.seed, from, to, scene.view.doors, 1.7)
            && !valley::wicket::blocked(scene.map.seed, from, to, scene.view.wickets)
            && !valley::lock::blocked(scene.map.seed, from, to, &scene.view.lock, 1.7)
    }
}

impl Stores {
    pub(super) fn basket_at_mill(&mut self, mind: &mut Mind, worker: &Resident, scene: &Scene<'_>) {
        if mind.trip == Some(Trip::Unloading) {
            self.basket_away = false;
            mind.trip = None;
            // One day of accumulated growth to maturity. A field visit
            // reveals the condition of the crop only to its visitor.
            self.check_after = scene.view.tick + u64::from(DUSK);
            return;
        }
        let trade = Trade::for_id(worker.id as usize);
        if self.basket_away
            || scene.view.tick < self.check_after
            || mind.load.is_some()
            || mind.observed[MILL] > trade.capacity * 2
            || !trade.workplaces.contains(&GARDEN)
        {
            return;
        }
        let walking_speed = trade.pace * mind.tempo;
        let laden = 1. + 0.026 * f32::from(trade.capacity);
        let journey = scene.streets.trail_metres() * (1. + laden) / walking_speed;
        let remaining = DUSK.saturating_sub(scene.view.clock) as f32 / HZ as f32;
        if remaining > journey + 45. {
            mind.trip = Some(Trip::Leaving);
            self.basket_away = true;
        }
    }
}

impl Mind {
    pub(super) fn haul(
        &mut self,
        r: &mut Resident,
        others: &[Resident; RESIDENTS],
        scene: &Scene<'_>,
    ) -> bool {
        use Trip::*;
        let Some(trip) = self.trip else {
            return false;
        };
        let path = scene.streets;
        let last = (path.trail_len() - 1) as u16;
        let at = r.body.pos;
        let view = scene.view;
        let (i, outbound) = match trip {
            Leaving => {
                if at.dist(path.trail(0)) > 0.25 {
                    let lead = path.lead(at, SILL).unwrap_or(at);
                    self.stride(r, others, scene, lead, at.dist(path.trail(0)));
                    return true;
                }
                (1, true)
            }
            Out(i) => (i, true),
            Back(i) => (i, false),
            Reaping => {
                if view.crop > 0 {
                    self.pause(r, Job::Tend, path.trail(last as usize));
                    return true;
                }
                let kg = Trade::for_id(r.id as usize).capacity;
                self.load = Some(Load {
                    goods: Grain,
                    kg,
                    destination: MILL as u8,
                });
                r.load_kg = kg;
                (last - 1, false)
            }
            Unloading => return false,
        };
        let mut index = i;
        let mut target = path.trail(i as usize);
        if at.dist(target) < 0.27 {
            if outbound && i == last {
                if u32::from(view.crop) >= DAY * 9 / 10 {
                    self.trip = Some(Reaping);
                    self.pause(r, Job::Tend, target);
                } else {
                    self.trip = Some(Back(last - 1));
                    self.pause(r, Job::Rest, target);
                }
                return true;
            }
            if !outbound && i == 0 {
                self.goal = MILL as u8;
                self.trip = Some(Unloading);
                return false;
            }
            index = if outbound { i + 1 } else { i - 1 };
            target = path.trail(index as usize);
        }
        self.trip = Some(if outbound { Out(index) } else { Back(index) });
        let terminal = index == last || index == 0;
        let distance = at.dist(target);
        // Start curving into the next leg before planting a foot at a
        // bend. The lead stays inside the handover radius of the current
        // sample, and the resolved step must still clear the track.
        let (aim, remaining) = if terminal {
            (target, (distance - 0.21).max(0.))
        } else {
            let next = if outbound { index + 1 } else { index - 1 };
            let onward = (path.trail(next as usize) - target).unit();
            (target + onward * 0.20, distance + 1.)
        };
        self.stride(r, others, scene, aim, remaining);
        true
    }
}
