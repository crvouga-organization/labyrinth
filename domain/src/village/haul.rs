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
    Returning,
    Threshold,
    ToField,
    Field(field::Shift),
    Trading(u16),
    CloseShop(u16),
}
impl Trip {
    pub(super) fn on_track(self) -> bool {
        matches!(
            self,
            Self::Field(_) | Self::Out(_) | Self::Back(_) | Self::Reaping
        )
    }

    /// On resurvey the former leg number can be beyond the end of a
    /// shorter track. Otherwise use exactly the live walking corridor.
    pub(super) fn project(self, path: Streets<'_>, at: P) -> Option<P> {
        let last = path.trail_len() - 1;
        let (i, j) = match self {
            Self::Out(i) if i > 0 && usize::from(i) <= last => (i as usize - 1, i as usize),
            Self::Back(i) if usize::from(i) < last => (i as usize + 1, i as usize),
            Self::Reaping => (last - 1, last),
            _ => return None,
        };
        let a = path.trail(i);
        let edge = path.trail(j) - a;
        let u = ((at - a).dot(edge) / edge.dot(edge).max(0.001)).clamp(0., 1.);
        Some(a + edge * u)
    }

    pub(super) fn fits(self, path: Streets<'_>, map: &Layout, at: P) -> bool {
        (if matches!(self, Self::Field(_)) {
            husbandry::site(map.seed).clear(at)
        } else {
            self.project(path, at).is_some_and(|q| q.dist(at) < 0.48)
        }) && !map.blocks.iter().any(|b| b.contains(at, 0.27))
    }

    /// Uphill and downhill travel use the same certified strip, narrower
    /// than the compiler's tree and building clearance. A new obstruction
    /// can still stop a person who would otherwise cut through it.
    pub(super) fn clear(self, scene: &Scene<'_>, from: P, to: P) -> bool {
        self.fits(scene.streets, scene.map, to)
            && (!matches!(self, Self::Field(_))
                || husbandry::site(scene.map.seed).clear_line(from, to))
            && !valley::blocked(scene.map.seed, from, to, scene.view.doors, 1.7)
            && !valley::wicket::blocked(scene.map.seed, from, to, scene.view.wickets)
            && !valley::lock::blocked(scene.map.seed, from, to, &scene.view.lock, 1.7)
    }
}

// The mill can be on the far side of a stream from the country track.
// Estimate daylight from the connected footpath the carrier actually uses.
pub(super) fn street_walk(path: Streets<'_>, from: P, goal: usize) -> f32 {
    let Some(mut i) = path.grid.cell(from) else {
        return f32::INFINITY;
    };
    let mut distance = from.dist(path.grid.position(i));
    for _ in 0..path.grid.cells() {
        let next = path.next(i, goal, 1);
        let at = path.grid.position(i);
        if next == i {
            return if at == path.destination(goal) {
                distance
            } else {
                f32::INFINITY
            };
        }
        distance += at.dist(path.grid.position(next));
        i = next;
    }
    f32::INFINITY
}

impl Stores {
    pub(super) fn basket_at_mill(&mut self, mind: &mut Mind) {
        if mind.trip == Some(Trip::Unloading) {
            self.basket_away = false;
            mind.trip = None;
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
                    let lead = walking::street_aim(scene, at, SILL);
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
                let kg = Trade::at(scene.streets, r.id as usize).capacity;
                self.load = Some(Load {
                    goods: Grain,
                    kg,
                    destination: MILL as u8,
                });
                r.load_kg = kg;
                (last - 1, false)
            }
            Unloading | Returning | Threshold => return false,
            ToField | Field(_) => return self.field(r, others, scene),
            Trading(next) => return self.serve(r, others, scene, next as usize),
            CloseShop(next) => return self.leave_shop(r, others, scene, next as usize),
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
