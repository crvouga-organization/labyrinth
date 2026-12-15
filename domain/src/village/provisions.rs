//! A shortage makes an errand useful. A worker knows their own job and
//! the last stock they saw. Nobody can see through a wall into the mill.
use super::*;

#[derive(Clone, Copy, Debug, Serialize, Deserialize, PartialEq, Eq)]
pub(super) enum Goods {
    Water,
    Grain,
    Meal,
    Fish,
}
use Goods::*;

#[derive(Clone, Copy, Debug, Serialize, Deserialize)]
pub(super) struct Load {
    pub goods: Goods,
    pub kg: u8,
    pub destination: u8,
}

// Physical traits and wardrobe identity persist. A household's occupation
// determines which errands this person knows how to undertake.
#[derive(Clone, Copy)]
pub(super) struct Trade {
    pub pace: f32,
    pub stride: f32,
    pub capacity: u8,
    pub workplaces: &'static [usize],
    pub curiosity: u8,
    pub appetite: u8,
}
impl Trade {
    pub fn at(streets: Streets<'_>, id: usize) -> Self {
        let mut worker = Self::for_id(id);
        if let Some(home) = streets.household(id) {
            worker.workplaces = Self::workplaces(home.work);
            // Farm work includes long rural journeys. Use the person's
            // stride at a sustained 70 cycles/minute when walking a round.
            if home.work == terrain::town::Trade::Grain {
                worker.pace = worker.pace.max(worker.stride * 70. / 60.);
            }
        }
        worker
    }

    fn workplaces(work: terrain::town::Trade) -> &'static [usize] {
        use terrain::town::Trade as Work;
        match work {
            Work::Mill => &[MILL, GARDEN, MARKET],
            Work::Inn => &[INN, MARKET, WELL],
            Work::Fish => &[SHORE, QUAY, MARKET],
            Work::Market => &[MARKET, INN, MILL, QUAY, WELL],
            Work::Garden => &[GARDEN, WELL, MILL, MARKET],
            Work::Grain => &[MILL, SILL, GARDEN, MARKET],
        }
    }
    fn for_id(id: usize) -> Self {
        let (pace, stride, capacity, workplaces, curiosity, appetite): (
            f32,
            f32,
            u8,
            &'static [usize],
            u8,
            u8,
        ) = match id {
            0 => (0.96, 1.10, 6, &[GARDEN, WELL, MARKET], 3, 0),
            1 => (1.39, 1.30, 4, &[MARKET, MILL, QUAY, INN], 6, 1),
            2 => (0.78, 0.96, 4, &[WELL, MARKET, INN], 4, 0),
            3 => (1.08, 1.15, 10, &[MILL, GARDEN, MARKET], 3, 0),
            4 | 9 => (1.19, 1.23, 7, &[SHORE, QUAY, MARKET], 4, 0),
            5 => (1.42, 1.31, 0, &[SILL, MARKET, LIGHT, QUAY, INN], 12, 10),
            6 => (0.86, 1.05, 0, &[SILL, LIGHT, INN, WELL], 8, 2),
            7 => (1.04, 1.16, 0, &[INN, MARKET, QUAY, WELL], 4, 0),
            8 => (1.11, 1.19, 6, &[MARKET, INN, QUAY, MILL], 8, 5),
            10 => (1.16, 1.21, 12, &[QUAY, MILL, GARDEN, MARKET], 4, 1),
            _ => (1.07, 1.14, 5, &[INN, MARKET, WELL], 5, 0),
        };
        Self {
            pace,
            stride,
            capacity,
            workplaces,
            curiosity,
            appetite,
        }
    }
}

#[derive(Clone, Default, Serialize, Deserialize)]
pub(super) struct Stores {
    // A shared field basket and the returner's last report, known at the mill.
    pub(super) basket_away: bool,
    pub(super) check_after: u64,
    // All weights are whole kg. Processing and meals are the only sinks.
    pub(super) quantities: [[u16; 4]; HOMES],
    pub grain_arrivals: u32,
    pub eaten_kg: u32,
    pub(super) ripening: u16,
}
impl Stores {
    /// Loading a basket commits to the destination as well as the trip
    /// home. Leave it on the shelf when daylight runs out.
    pub(super) fn can_dispatch(
        &self,
        here: usize,
        trade: Trade,
        m: &Mind,
        r: Resident,
        scene: &Scene<'_>,
    ) -> bool {
        let to = match here {
            WELL if trade.workplaces.contains(&GARDEN) => GARDEN,
            WELL | MARKET => INN,
            GARDEN => MILL,
            MILL | QUAY | SHORE => MARKET,
            _ => return true,
        };
        let mut loaded = r;
        loaded.load_kg = trade.capacity;
        m.fits_day(loaded, scene, to)
    }
    // The feed shoe meters a kilogram at each paddle entry. Derive crossings
    // from the same drive as the visible wheel. The saved tick is its clock.
    pub(super) fn grind(&mut self, drive: port::current::Drive, tick: u64) {
        let stock = &mut self.quantities[MILL];
        if stock[Grain as usize] == 0 || stock[Meal as usize] == u16::MAX {
            return;
        }
        let rate =
            f64::from(drive.radians_per_second.abs()) / (f64::from(drive.pitch()) * f64::from(HZ));
        let strokes = |t: u64| (f64::from(drive.start) + t as f64 * rate).floor();
        if strokes(tick) > strokes(tick.saturating_sub(1)) {
            stock[Grain as usize] -= 1;
            stock[Meal as usize] += 1;
        }
    }

    // A collector can inspect these goods only on arriving at the counter.
    pub(super) fn awaiting_food(&self, here: usize, trade: Trade, mind: &Mind) -> bool {
        let collecting = match here {
            MARKET => trade.capacity > 0 && trade.workplaces.contains(&INN),
            INN => mind.hunger > 20 * HZ as u16 && self.quantities[INN][Water as usize] > 0,
            _ => false,
        };
        collecting
            && mind.load.is_none()
            && self.quantities[here][Fish as usize] == 0
            && self.quantities[here][Meal as usize] == 0
    }

    pub fn open(seed: u64) -> Self {
        if let Some(homes) = households(seed) {
            return Self::from_homes(homes);
        }
        let mut stores = Self::default();
        // Grain from the previous harvest, drinking water and food. The
        // actual balances are serialized and survive joining mid-day.
        stores.quantities[GARDEN][Grain as usize] = 18 + (stream(seed, 534) % 8) as u16;
        stores.quantities[MILL][Grain as usize] = 7;
        stores.quantities[MILL][Meal as usize] = 5;
        stores.quantities[MARKET][Meal as usize] = 3;
        stores.quantities[INN][Water as usize] = 3;
        stores
    }

    fn from_homes(homes: &[Household]) -> Self {
        use terrain::town::Trade as Work;
        let mut stores = Self::default();
        for h in homes.iter().filter(|h| h.adults() > 0) {
            // A census sack represents one person's seasonal provisions.
            // For a single compressed day, release one kilogram per sack,
            // bounded by the adults available to bring it to the counter.
            let kg = h.stores.min(u16::from(h.adults()));
            let (here, goods) = match h.work {
                Work::Mill => (MILL, Meal),
                Work::Grain => (MILL, Grain),
                Work::Inn => (INN, Meal),
                Work::Market => (MARKET, Meal),
                Work::Fish => (MARKET, Fish),
                Work::Garden => (GARDEN, Grain),
            };
            stores.quantities[here][goods as usize] += kg;
        }
        stores
    }

    pub fn grow(&mut self, daylight: bool) {
        // This is the kitchen plot, independent of the upland field.
        if daylight && self.quantities[GARDEN][Water as usize] >= 2 {
            self.ripening = self.ripening.saturating_add(1);
        }
    }

    pub fn visit(
        &mut self,
        here: usize,
        trade: Trade,
        mind: &mut Mind,
        daylight: bool,
    ) -> Delivery {
        let mut delivery = Delivery::default();
        if here >= HOMES {
            return delivery;
        }
        let stock = &mut self.quantities[here];
        if let Some(load) = mind.load {
            if load.destination as usize == here {
                let shelf = &mut stock[load.goods as usize];
                *shelf = shelf.saturating_add(u16::from(load.kg));
                if matches!(load.goods, Grain | Meal) {
                    self.grain_arrivals += 1;
                    delivery.spill_g = u16::from(load.kg) * 3;
                }
                mind.load = None;
            }
        } else if trade.capacity > 0 && daylight {
            let mut send = |goods: Goods, kg: u8, destination: usize| {
                if kg > 0 {
                    mind.load = Some(Load {
                        goods,
                        kg,
                        destination: destination as u8,
                    });
                }
            };
            match here {
                WELL => {
                    let target = if trade.workplaces.contains(&GARDEN) {
                        GARDEN
                    } else {
                        INN
                    };
                    send(Water, trade.capacity, target);
                }
                SHORE | QUAY if trade.workplaces.contains(&SHORE) => {
                    // Fishing effort produces a modest catch. Patience matters
                    // more than capacity. A failed trip has a real cost in time.
                    let landed = (stream(mind.random, mind.trips as u64) % 8) as u8;
                    send(Fish, landed.min(trade.capacity), MARKET);
                }
                GARDEN => {
                    if self.ripening >= HZ as u16 * 190
                        && stock[Water as usize] >= 2
                        && stock[Grain as usize] < 10
                    {
                        self.ripening = 0;
                        stock[Water as usize] -= 2;
                        stock[Grain as usize] += 15;
                        delivery.harvested = true;
                    }
                    if trade.workplaces.contains(&MILL) {
                        let amount = stock[Grain as usize].min(trade.capacity as u16);
                        stock[Grain as usize] -= amount;
                        send(Grain, amount as u8, MILL);
                    }
                }
                MILL => {
                    let amount = stock[Meal as usize].min(trade.capacity as u16);
                    stock[Meal as usize] -= amount;
                    send(Meal, amount as u8, MARKET);
                }
                MARKET if trade.workplaces.contains(&INN) => {
                    let food = if stock[Fish as usize] > stock[Meal as usize] {
                        Fish
                    } else {
                        Meal
                    };
                    let amount = stock[food as usize].min(trade.capacity as u16);
                    stock[food as usize] -= amount;
                    send(food, amount as u8, INN);
                }
                _ => (),
            }
        }
        if here == INN && mind.hunger > 20 * HZ as u16 {
            let food = if stock[Fish as usize] > 0 { Fish } else { Meal };
            if stock[food as usize] > 0 && stock[Water as usize] > 0 {
                stock[food as usize] -= 1;
                stock[Water as usize] -= 1;
                self.eaten_kg += 1;
                mind.hunger = 0;
            }
        }
        // Remember the actual local situation even when somebody else took
        // the last sack in front of this person. The next trip can change.
        mind.observed[here] = match here {
            GARDEN => stock[Grain as usize],
            MILL => stock[Meal as usize] + stock[Grain as usize],
            MARKET => stock[Fish as usize] + stock[Meal as usize],
            INN => stock[Water as usize],
            _ => 0,
        }
        .min(120) as u8;
        delivery
    }
}

#[derive(Default, Clone, Copy)]
pub struct Delivery {
    pub at: P,
    pub spill_g: u16,
    pub harvested: bool,
}

#[cfg(test)]
mod tests {
    use super::*;
    use terrain::town::Trade as Work;

    #[test]
    fn the_race_powers_the_mill_even_when_nobody_visits() {
        let mut drive = port::current::drive(7);
        let finish = 120 * u64::from(HZ);
        let mut stores = Stores::default();
        stores.quantities[MILL][Grain as usize] = 100;
        let grind = |s: &mut Stores, d, start, end| {
            for t in start..=end {
                s.grind(d, t);
            }
            let stock = s.quantities[MILL];
            assert_eq!(stock[Grain as usize] + stock[Meal as usize], 100);
            stock[Meal as usize]
        };
        let full = grind(&mut stores.clone(), drive, 0, finish);
        assert!(full > 2);
        let mut saved = stores.clone();
        grind(&mut saved, drive, 0, finish / 3);
        let bytes = serde_json::to_vec(&saved).unwrap();
        let mut resumed = serde_json::from_slice(&bytes).unwrap();
        assert_eq!(grind(&mut resumed, drive, finish / 3 + 1, finish), full);
        assert_eq!(grind(&mut resumed, drive, finish + 1, finish * 50), 100);
        drive.radians_per_second *= 0.5;
        let half = grind(&mut stores.clone(), drive, 0, finish);
        assert!((2 * half).abs_diff(full) <= 1);
        drive.radians_per_second = 0.;
        assert_eq!(grind(&mut stores, drive, 0, finish), 0);
    }

    #[test]
    fn a_household_shortfall_changes_demand_and_the_available_load() {
        let mut home = Household {
            work: Work::Garden,
            workplace: p(1., 2.),
            work_m: 2,
            income: 3,
            shortfall: 0,
            residents: 3,
            stores: 3,
            trips: 6,
            founded: 1,
            vacant_for: 0,
        };
        let open = |h: Household| {
            let mut mind = Mind::default();
            mind.start_day(&h, GARDEN);
            let mut store = Stores::from_homes(&[h]);
            let mut trader = Trade::for_id(3);
            trader.workplaces = Trade::workplaces(h.work);
            store.visit(GARDEN, trader, &mut mind, true);
            assert_eq!(store.quantities[GARDEN][Grain as usize], 0);
            mind
        };
        let supplied = open(home);
        assert_eq!(supplied.load.unwrap().kg, home.adults());
        assert_eq!(supplied.load.unwrap().destination, MILL as u8);
        home.stores = 0;
        let just_fed = open(home);
        assert_eq!(just_fed.hunger, supplied.hunger);
        assert!(just_fed.load.is_none());
        home.shortfall = home.residents;
        let scarce = open(home);
        assert_eq!(scarce.hunger - just_fed.hunger, 24 * HZ as u16);
        assert!(scarce.load.is_none());
        assert_eq!(scarce.since, supplied.since);
        home.trips = 2;
        assert!(open(home).since[GARDEN] < scarce.since[GARDEN]);
        home.stores = 12;
        home.residents = 0;
        assert_eq!(Stores::from_homes(&[home]).quantities, [[0; 4]; HOMES]);
    }
}
