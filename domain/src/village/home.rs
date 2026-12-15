//! A private walk begins at the same frontage as the public street.
//! Only the resident with the right address can use this opening.
use super::{
    haul::{Trip, street_walk},
    *,
};

impl Mind {
    pub(super) fn fits_day(&self, person: Resident, scene: &Scene<'_>, next: usize) -> bool {
        let id = person.id as usize;
        let pace = Trade::at(scene.streets, id).pace * self.tempo;
        let left = DUSK.saturating_sub(scene.view.clock) as f32 / HZ as f32;
        if left > 270. {
            return true;
        }
        let burden = 1. + 0.026 * f32::from(person.load_kg);
        let dist = street_walk(scene.streets, person.body.pos, next) * burden
            + street_walk(scene.streets, scene.streets.destination(next), HOMES + id);
        // Slow approaches, handling and room to wait at a busy door.
        dist * 1.20 / pace + 19. < left
    }

    pub(super) fn threshold(
        &mut self,
        r: &mut Resident,
        others: &[Resident; RESIDENTS],
        scene: &Scene<'_>,
    ) -> bool {
        if r.job != Job::Sleep && self.trip != Some(Trip::Threshold) {
            return false;
        }
        let id = r.id as usize;
        let home = dwelling(scene.map.seed, id);
        let at = r.body.pos;
        let clock = scene.view.clock;
        let inside = home.at_home(at);
        if self.trip.is_none() && !inside {
            // A survey upgrade may place a sleeper on the public side.
            r.job = Job::Rest;
            return false;
        }
        self.trip = Some(Trip::Threshold);
        let trade = Trade::at(scene.streets, id);
        let household = scene.streets.household(id);
        // A long walk or a hungry family gets someone up earlier.
        let metres = household.map_or(0., |h| f32::from(h.work_m));
        let wake = ((10.
            - metres / (8. * trade.pace)
            - f32::from(self.hunger.min(80 * HZ as u16)) / (15. * HZ as f32))
            .max(0.5)
            * HZ as f32) as u32;
        let leaving = clock >= wake && clock < DUSK / 2;
        let goal = if leaving { home.approach } else { home.bed };
        let d = goal.dist(at);
        if d < 0.065 && self.speed < 0.08 {
            if leaving {
                self.trip = None;
                self.goal = (HOMES + id) as u8;
                self.pause(r, Job::Rest, at + home.outward);
                self.work = 0;
                if scene.view.crossing.stores > 0 && commerce::attendant(scene.map.seed) == Some(id)
                {
                    self.trip = Some(Trip::Trading(1));
                }
                return false;
            }
            let right = p(home.outward.z, -home.outward.x);
            let asleep = clock >= DUSK || clock < wake;
            self.pause(r, if asleep { Job::Sleep } else { Job::Rest }, at + right);
            return true;
        }
        // A curved public approach should meet the centre of the opening.
        // Walk and turn in place, clipping the displacement to the remaining
        // space. Only the certified strip relaxes collision with this house.
        let turn = walking::face(r, goal, 4.35);
        let dt = 1. / HZ as f32;
        let desired = (d * 4.).min(trade.pace.min(1.02)) * (1. - turn).clamp(0., 1.);
        self.speed += (desired - self.speed).clamp(-3.5 * dt, 2.35 * dt);
        let step = (goal - at).unit() * (self.speed * dt).min(d);
        let mut q = at + walking::room(*r, others, scene, step);
        if home.across(q).abs() > Dwelling::HALF_OPENING - walking::RADIUS && home.depth(q) > -0.35
        {
            q = at;
        }
        let y = home.height(scene.map.seed, q);
        let distance = q.dist(at);
        self.speed = self.speed.min(distance / dt);
        self.cycle = (self.cycle + distance.hypot(y - r.body.y) / trade.stride).fract();
        r.body.moving = distance > 0.003;
        r.body.pos = q;
        r.body.y = y;
        r.job = Job::Walk;
        r.phase = self.cycle;
        true
    }
}
