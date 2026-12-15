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
    /// Goals index workplaces and households, so they still resolve through
    /// the new lanes even when the compiler has assigned a different plot.
    /// Only a blocked position needs a new spot, on the nearest usable
    /// half-metre street sample. Keep the original order for equal distances.
    pub fn resurvey_v9(&mut self, map: &Layout) -> Result<()> {
        let district = streets(map.seed);
        let clear = |q| walking::traverse(district, map, q, q);
        let mut taken: Vec<_> = self
            .people
            .iter()
            .map(|r| r.body.pos)
            .filter(|&q| clear(q))
            .collect();
        for person in &mut self.people {
            let at = person.body.pos;
            if !clear(at) {
                let mut nearest = None;
                let mut distance = f32::INFINITY;
                for i in 0..CELLS {
                    let q = position(i);
                    let d = at.dist(q);
                    if d < distance && clear(q) && taken.iter().all(|&p| q.dist(p) >= 0.53) {
                        nearest = Some(q);
                        distance = d;
                    }
                }
                person.body.pos = nearest.ok_or("no available street for saved resident")?;
                taken.push(person.body.pos);
            }
            person.body.y = port::floor(map.seed, person.body.pos);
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
    let old_position = terrain::plots(seed)[terrain::INN].center;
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
    assert!(q != old_position && walking::traverse(streets(seed), &map, q, q));
    assert_eq!(town.people[id].load_kg, 6);
    assert_eq!(town.minds[id].goal, MILL as u8);
    assert_eq!(town.minds[id].load.unwrap().kg, 6);
    assert_eq!((town.minds[id].trips, town.minds[id].hunger), (14, 307));
    assert_eq!(town.stores.quantities[MILL], [1, 2, 3, 4]);
    assert_eq!((town.stores.ripening, town.stores.eaten_kg), (120, 21));
    assert!(town.minds.iter().all(|m| m.trip.is_none()));
    assert!(!town.stores.basket_away && town.stores.check_after == 0);
}
