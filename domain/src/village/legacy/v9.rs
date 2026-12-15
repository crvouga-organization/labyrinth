//! The first fishing town saved twelve households, nine public workplaces,
//! and the contents of every store. The field basket had no owner yet.
use super::*;

// Keep each on-disk field order in one place. Old checkpoint fixtures use
// the same typed conversion in reverse. Only new fields take their defaults.
macro_rules! saved_fields {
    ($old:ident => $live:ident { $($key:ident: $ty:ty),+ $(,)? }) => {
        #[derive(Serialize, Deserialize)]
        struct $old { $($key: $ty),+ }

        impl From<&$live> for $old {
            fn from(v: &$live) -> Self {
                Self { $($key: v.$key),+ }
            }
        }
        impl From<$old> for $live {
            fn from(v: $old) -> Self {
                Self { $($key: v.$key),+, ..Self::default() }
            }
        }
    };
}

saved_fields!(MindV9 => Mind {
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
    interest: [f32; 9],
    observed: [u8; 9],
    since: [u16; 9],
    caution: u64,
    last_object: Option<(P, u64)>,
});

saved_fields!(StoresV9 => Stores {
    quantities: [[u16; 4]; 9],
    grain_arrivals: u32,
    eaten_kg: u32,
    ripening: u16,
});

#[derive(Serialize, Deserialize)]
pub struct VillageV9 {
    people: [Resident; 12],
    minds: [MindV9; 12],
    stores: StoresV9,
}

impl From<&Village> for VillageV9 {
    fn from(v: &Village) -> Self {
        Self {
            people: v.people,
            minds: v.minds.each_ref().map(MindV9::from),
            stores: StoresV9::from(&v.stores),
        }
    }
}

impl VillageV9 {
    pub fn translated(mut self, delta: P) -> Self {
        for (r, m) in self.people.iter_mut().zip(&mut self.minds) {
            r.body.pos = r.body.pos + delta;
            m.attention = m.attention + delta;
            m.interrupted = m.interrupted.map(|q| q + delta);
            m.last_object = m.last_object.map(|(q, tick)| (q + delta, tick));
        }
        self
    }
}

impl TryFrom<VillageV9> for Village {
    type Error = wire::Error;
    fn try_from(v: VillageV9) -> Result<Self> {
        for (i, (person, mind)) in v.people.iter().zip(&v.minds).enumerate() {
            if usize::from(person.id) != i
                || usize::from(mind.goal) >= GOALS
                || mind
                    .load
                    .is_some_and(|load| usize::from(load.destination) >= HOMES)
                || !person.body.pos.x.is_finite()
                || !person.body.pos.z.is_finite()
            {
                return Err("invalid saved household".into());
            }
        }
        Ok(Self {
            people: v.people,
            minds: v.minds.map(Mind::from),
            stores: v.stores.into(),
        })
    }
}

impl Village {
    /// Write a synthetic old town without touching a live resident or a
    /// field carrier whose track already uses country coordinates.
    pub fn translated(&self, delta: P) -> Self {
        let mut copy = self.clone();
        for (r, m) in copy.people.iter_mut().zip(&mut copy.minds) {
            if !m.trip.is_some_and(haul::Trip::on_track) {
                r.body.pos = r.body.pos + delta;
                m.attention = m.attention + delta;
                m.interrupted = m.interrupted.map(|q| q + delta);
                m.last_object = m.last_object.map(|(q, tick)| (q + delta, tick));
            }
        }
        copy
    }

    /// v9 and v10 used fixed town coordinates. Goals, deliveries and basket
    /// custody remain unchanged. A carrier already out in the country stays
    /// on the nearest leg of the new track, going in the same direction.
    pub fn resurvey_v9(&mut self, map: &Layout) -> Result<()> {
        self.resurvey_at(map, market_shift(map.seed))
    }

    /// Since v11 the old room already has an inlet. Use only the measured
    /// difference between its saved landing and the revised landing.
    pub fn resurvey_at(&mut self, map: &Layout, shift: P) -> Result<()> {
        use haul::Trip;
        let district = streets(map.seed);
        let mut taken = Vec::with_capacity(RESIDENTS);
        // Reserve the occupied farm leg before fitting any returning
        // pedestrians near the town end of that same track.
        for on_track in [true, false] {
            for (person, mind) in self.people.iter_mut().zip(&mut self.minds) {
                if mind.trip.is_some_and(Trip::on_track) != on_track {
                    continue;
                }
                let old = person.body.pos;
                let home = dwelling(map.seed, person.id as usize);
                let at = match mind.trip {
                    Some(Trip::Field(_)) if husbandry::site(map.seed).clear(old) => old,
                    Some(Trip::Field(_)) => {
                        // A replacement survey may invalidate a leg. Keep
                        // the basket and return along the new farm track.
                        mind.trip = Some(Trip::Unloading);
                        mind.goal = MILL as u8;
                        husbandry::site(map.seed).town
                    }
                    Some(Trip::Threshold) => {
                        if home.depth(old + shift) >= home.depth(home.approach) - 0.1
                            && home.depth(old + shift) <= home.depth(home.bed) + 0.1
                            && home.across(old + shift).abs()
                                < Dwelling::HALF_OPENING - walking::RADIUS
                        {
                            old + shift
                        } else {
                            home.bed
                        }
                    }
                    None if person.job == Job::Sleep => home.bed,
                    Some(trip @ (Trip::Out(_) | Trip::Back(_)))
                        if trip.fits(district, map, old) =>
                    {
                        old
                    }
                    Some(Trip::Out(_) | Trip::Back(_)) => {
                        let outbound = matches!(mind.trip, Some(Trip::Out(_)));
                        let (trip, q) = (1..district.trail_len() as u16)
                            .filter_map(|i| {
                                let leg = if outbound {
                                    Trip::Out(i)
                                } else {
                                    Trip::Back(i - 1)
                                };
                                leg.project(district, old).map(|q| (leg, q))
                            })
                            .min_by(|(_, a), (_, b)| old.dist(*a).total_cmp(&old.dist(*b)))
                            .ok_or("saved carrier has no field track")?;
                        mind.trip = Some(trip);
                        q
                    }
                    Some(Trip::Reaping) => {
                        let crop = district.trail(district.trail_len() - 1);
                        if old.dist(crop) < 0.27 { old } else { crop }
                    }
                    _ => {
                        let q = old + shift;
                        let at = if !walking::traverse(district, map, q, q)
                            && let Some(i) = district.grid.cell(q)
                        {
                            district.grid.position(i)
                        } else {
                            q
                        };
                        resettle(district, at, &taken, walking::SPACE - 0.0001)
                            .ok_or("no available street for saved resident")?
                    }
                };
                person.body.pos = at;
                person.body.y = if mind.trip == Some(Trip::Threshold) || person.job == Job::Sleep {
                    home.height(map.seed, at)
                } else {
                    port::floor(map.seed, at)
                };
                taken.push(at);
                let offset = if on_track { at - old } else { shift };
                mind.attention = mind.attention + offset;
                if let Some(spot) = mind.interrupted {
                    mind.interrupted = if on_track {
                        Some(at)
                    } else {
                        resettle(district, spot + shift, &[], 0.)
                    };
                }
                if let Some((spot, tick)) = mind.last_object {
                    mind.last_object = Some((spot + offset, tick));
                }
            }
        }
        Ok(())
    }
}

#[test]
fn a_surveyed_market_uses_the_actual_landing_shift_only_once() {
    let seed = 7;
    let map = crate::layout(seed, crate::Rules::load());
    let mut village = Village::on_street(seed);
    village.minds[1].trips = 41;
    village.minds[1].attention = village.people[2].body.pos;
    village.minds[1].last_object = Some((village.people[5].body.pos, 102));
    village.stores.eaten_kg = 18;
    let snapshot = serde_json::to_vec(&village).unwrap();
    let delta = p(7., -3.);
    let mut revised = village.translated(delta * -1.);
    revised.resurvey_at(&map, delta).unwrap();
    assert_eq!(serde_json::to_vec(&revised).unwrap(), snapshot);
    revised.resurvey_at(&map, P::default()).unwrap();
    assert_eq!(serde_json::to_vec(&revised).unwrap(), snapshot);
    let old = LegacyVillage::from(&village).translated(market_shift(seed) * -1.);
    let settled = old.settle(seed);
    for (r, expected) in settled.people[..4].iter().zip(village.people) {
        assert!(r.body.pos.dist(expected.body.pos) < 0.0001);
    }
}

#[test]
fn migration_preserves_an_errand_and_the_previous_balance_when_a_lot_moves() {
    let seed = 25;
    let map = crate::layout(seed, crate::Rules::load());
    let mut old = VillageV9::from(&Village::on_street(seed)).translated(market_shift(seed) * -1.);
    let id = 3;
    let blocked = terrain::plots(seed)[terrain::INN].center;
    let old_position = blocked - market_shift(seed);
    old.people[id].body.pos = old_position;
    old.people[id].load_kg = 6;
    old.minds[id].goal = MILL as u8;
    old.minds[id].load = Some(Load {
        goods: provisions::Goods::Grain,
        kg: 6,
        destination: MILL as u8,
    });
    old.minds[id].trips = 14;
    old.minds[id].hunger = 307;
    old.stores.quantities[MILL] = [1, 2, 3, 4];
    old.stores.ripening = 120;
    old.stores.eaten_kg = 21;
    let mut town = Village::try_from(old).unwrap();
    town.resurvey_v9(&map).unwrap();
    let q = town.people[id].body.pos;
    assert!(q != blocked && walking::traverse(streets(seed), &map, q, q));
    assert_eq!(town.people[id].load_kg, 6);
    assert_eq!(town.minds[id].goal, MILL as u8);
    assert_eq!(town.minds[id].load.unwrap().kg, 6);
    assert_eq!((town.minds[id].trips, town.minds[id].hunger), (14, 307));
    assert_eq!(town.stores.quantities[MILL], [1, 2, 3, 4]);
    assert_eq!((town.stores.ripening, town.stores.eaten_kg), (120, 21));
    assert!(town.minds.iter().all(|m| m.trip.is_none()));
    assert!(!town.stores.basket_away && town.stores.check_after == 0);
}

#[test]
fn returning_basket_keeps_its_grain_and_direction_when_the_trail_changes() {
    use haul::Trip;
    let seed = 7;
    let map = crate::layout(seed, crate::Rules::load());
    let mut town = Village::on_street(seed);
    let path = streets(seed);
    let i = path.trail_len() / 2;
    let id = 3;
    let shift = market_shift(seed);
    for r in &mut town.people {
        r.body.pos = r.body.pos - shift;
    }
    town.people[id].body.pos = (path.trail(i) + path.trail(i + 1)) * 0.5;
    town.stores.basket_away = true;
    town.minds[id].trip = Some(Trip::Back(407));
    town.minds[id].load = Some(Load {
        goods: provisions::Goods::Grain,
        kg: 10,
        destination: MILL as u8,
    });
    town.people[id].load_kg = 10;
    town.resurvey_v9(&map).unwrap();
    assert!(town.stores.basket_away);
    assert_eq!(town.minds[id].trip, Some(Trip::Back(i as u16)));
    assert_eq!(town.people[id].load_kg, 10);
    assert_eq!(town.minds[id].load.unwrap().kg, 10);
    let snapshot = serde_json::to_vec(&town).unwrap();
    let mut replay: Village = serde_json::from_slice(&snapshot).unwrap();
    let mut view = View::default();
    for _ in 0..HZ {
        view.tick += 1;
        view.clock += 1;
        for village in [&mut town, &mut replay] {
            village.step(&map, &view, [false; MAX]);
        }
    }
    assert!(town.people[id].body.pos.dist(path.trail(i + 1)) > 0.5);
    // A matching survey keeps the actual lateral offset and the worker's
    // current direction even between samples of the country path.
    town.resurvey_at(&map, P::default()).unwrap();
    assert_eq!(
        serde_json::to_vec(&town).unwrap(),
        serde_json::to_vec(&replay).unwrap()
    );
}
