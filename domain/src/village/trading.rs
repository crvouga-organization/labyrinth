//! The merchant shares the streets, needs and crowd steering used by the
//! other households. A stocked unattended box accepts payment while they
//! are fetching supplies, at a meal or in bed.
use super::{haul::Trip, *};

impl Mind {
    pub(super) fn serve(
        &mut self,
        person: &mut Resident,
        others: &[Resident; RESIDENTS],
        scene: &Scene<'_>,
        mut next: usize,
    ) -> bool {
        let seed = scene.map.seed;
        let walk = commerce::to_counter(seed);
        let shop = commerce::site(seed);
        let at = person.body.pos;
        let distance = at.dist(shop.point);
        let waiting = scene.view.players.iter().any(|customer| {
            customer.online
                && customer.body.alive
                && customer.body.pos.dist(shop.stand) < REACH
                && (customer.body.y - person.body.y).abs() < 1.
        });
        // After counting out the available parcels, a hungry shopkeeper
        // can go for food. Do not abandon a customer to get a meal.
        let served = next == walk.len();
        let meal = served && self.work == 0 && self.hunger >= (85 * HZ) as u16 && !waiting;
        if scene.view.clock >= DUSK
            || walk.is_empty()
            || scene.view.crossing.stores == 0
            || meal
            || self.blocked > 5 * HZ as u16
        {
            self.work = 0;
            // First step back onto the street on the seller's side.
            // Public directions may cross the counter from this private niche.
            return self.leave_shop(person, others, scene, next.saturating_sub(1));
        }
        if distance < 0.19 {
            if !served {
                // Unpack, weigh and set out the parcels still on hand.
                self.work = u16::from(scene.view.crossing.stores) * (HZ * 2) as u16;
                self.trip = Some(Trip::Trading(walk.len() as u16));
                self.trips = self.trips.saturating_add(1);
            }
            self.pause(person, Job::Tend, shop.stand);
            self.work = self.work.saturating_sub(1);
            self.since[MARKET] = 0;
            return true;
        }
        // Follow the exact surveyed walk. A temporary diversion or a greeting
        // must not jump across an intervening wall when the walk resumes.
        next = next.min(walk.len() - 1);
        while next + 1 < walk.len() && at.dist(walk[next]) < 0.24 {
            next += 1;
        }
        self.trip = Some(Trip::Trading(next as u16));
        self.stride(person, others, scene, walk[next], distance);
        true
    }

    pub(super) fn leave_shop(
        &mut self,
        person: &mut Resident,
        others: &[Resident; RESIDENTS],
        scene: &Scene<'_>,
        mut next: usize,
    ) -> bool {
        let walk = commerce::to_counter(scene.map.seed);
        let at = person.body.pos;
        if let Some(&home) = walk.first() {
            next = next.min(walk.len() - 1);
            while next > 0 && at.dist(walk[next]) < 0.24 {
                next -= 1;
            }
            if next > 0 || at.dist(home) > 0.24 {
                self.trip = Some(Trip::CloseShop(next as u16));
                self.stride(person, others, scene, walk[next], at.dist(home));
                return true;
            }
        }
        let next_job = if self.hunger > 20 * HZ as u16 {
            INN
        } else {
            MARKET
        };
        if self.fits_day(*person, scene, next_job) {
            self.trip = None;
            self.goal = next_job as u8;
        } else {
            self.trip = Some(Trip::Returning);
            self.goal = (HOMES + person.id as usize) as u8;
        }
        false
    }
}
