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
    /// v9 and v10 used fixed town coordinates. Goals, deliveries and basket
    /// custody remain unchanged. A carrier already out in the country stays
    /// on the nearest leg of the new track, going in the same direction.
    pub fn resurvey_v9(&mut self, map: &Layout) -> Result<()> {
        use haul::Trip;
        let district = streets(map.seed);
        let shift = market_shift(map.seed);
        let mut taken = Vec::with_capacity(RESIDENTS);
        // Reserve the occupied farm leg before fitting any returning
        // pedestrians near the town end of that same track.
        for on_track in [true, false] {
            for (person, mind) in self.people.iter_mut().zip(&mut self.minds) {
                if mind.trip.is_some_and(Trip::on_track) != on_track {
                    continue;
                }
                let old = person.body.pos;
                let at = match mind.trip {
                    Some(Trip::Out(_) | Trip::Back(_)) => {
                        let (i, q) = (1..district.trail_len())
                            .map(|i| {
                                let a = district.trail(i - 1);
                                let edge = district.trail(i) - a;
                                let t =
                                    ((old - a).dot(edge) / edge.dot(edge).max(0.001)).clamp(0., 1.);
                                (i as u16, a + edge * t)
                            })
                            .min_by(|(_, a), (_, b)| old.dist(*a).total_cmp(&old.dist(*b)))
                            .ok_or("saved carrier has no field track")?;
                        mind.trip = Some(if matches!(mind.trip, Some(Trip::Out(_))) {
                            Trip::Out(i)
                        } else {
                            Trip::Back(i - 1)
                        });
                        q
                    }
                    Some(Trip::Reaping) => district.trail(district.trail_len() - 1),
                    _ => resettle(district, old + shift, &taken, 0.69)
                        .ok_or("no available street for saved resident")?,
                };
                person.body.pos = at;
                person.body.y = port::floor(map.seed, at);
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
fn migration_preserves_an_errand_and_the_previous_balance_when_a_lot_moves() {
    let seed = 1849;
    let map = crate::layout(seed, crate::Rules::load());
    let mut old = VillageV9::from(&Village::new(seed));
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
    let mut town = Village::new(seed);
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
    assert_eq!(
        serde_json::to_vec(&town).unwrap(),
        serde_json::to_vec(&replay).unwrap()
    );
}
