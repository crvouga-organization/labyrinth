use super::*;
use crate::hamlet;
use wire::{Actor, NIGHT, RESIDENTS, lanes::dwelling, p, worlds};

fn returning(seed: u64, id: usize) -> Resident {
    let home = dwelling(seed, id);
    Resident {
        id: id as u8,
        body: Actor {
            pos: home.bed,
            yaw: (home.bed - home.door).yaw(),
            y: home.floor,
            alive: true,
            moving: false,
        },
        job: Job::Sleep,
        ..Default::default()
    }
}

#[test]
fn only_the_occupied_house_responds_to_its_resident() {
    let seed = 7;
    let homes: [_; RESIDENTS] = std::array::from_fn(|i| dwelling(seed, i));
    let mut residents = std::array::from_fn(|i| returning(seed, i));
    let observe = |people: &[Resident; RESIDENTS], clock| {
        let (amber, dark) = light::day_phase(clock);
        std::array::from_fn::<_, RESIDENTS, _>(|i| response(homes[i], people[i], amber + dark, 0.))
    };
    let baseline = observe(&residents, NIGHT);
    for i in 0..RESIDENTS {
        let h = homes[i];
        residents[i].job = Job::Rest;
        let awake = observe(&residents, NIGHT);
        assert!(baseline[i].1 > 0. && awake[i].1 > baseline[i].1);
        assert_eq!(awake[i].0, 0.);
        assert_eq!(observe(&residents, 0)[i], (0., 0.));
        residents[i].job = Job::Walk;
        residents[i].body.pos = h.door - h.outward * 0.75;
        let leaving = observe(&residents, NIGHT);
        assert_eq!(leaving[i].0, 1.);
        assert!(leaving[i].1 > 0.);
        assert_ne!(leaving[i].1, response(h, residents[i], 1., 1.).1);
        residents[i].body.pos = h.approach;
        let empty = observe(&residents, NIGHT);
        assert_eq!(empty[i], (0., 0.));
        for j in 0..RESIDENTS {
            if j != i {
                assert_eq!([awake[j], leaving[j], empty[j]], [baseline[j]; 3]);
            }
        }
        residents[i] = returning(seed, i);
        assert_eq!(observe(&residents, NIGHT), baseline);
    }
}

// A triangle with three vertices outside can still bridge the opening.
// Require a separating plane for the whole face against the walking body.
fn clear(mesh: &Paint, local: impl Fn(Vec3) -> Vec3, low: f32, high: f32) {
    for tri in mesh.indices.as_chunks::<3>().0 {
        let q = tri.map(|i| local(Vec3::from_array(mesh.points[i as usize])));
        assert!(
            q.iter().all(|v| v.x >= 0.265)
                || q.iter().all(|v| v.x <= -0.265)
                || q.iter().all(|v| v.y < 0.03)
                || q.iter().all(|v| v.y > 1.92)
                || q.iter().all(|v| v.z <= low)
                || q.iter().all(|v| v.z >= high),
            "blocked door at {low}..{high} m, triangle {q:?}"
        );
    }
}

#[test]
fn fitted_leaves_clear_the_walk_in_both_directions_on_every_island() {
    let kit = hamlet::bank().unwrap();
    let mut count = 0;
    let mut hands = [false; 2];
    let mut styles = std::collections::BTreeSet::new();
    for &seed in worlds::installed() {
        let port = hamlet::build(seed).unwrap();
        let houses = &port.houses;
        let homes: [_; RESIDENTS] = std::array::from_fn(|i| dwelling(seed, i));
        let relative = |h: Dwelling, v: Vec3| {
            let q = p(v.x, -v.z);
            Vec3::new(h.across(q), v.y - h.sill, h.depth(q))
        };
        let mut plot = 0;
        let entries = hamlet::house_batches(seed, houses, &kit, |_, wall, _| {
            if let Some(&h) = homes.iter().find(|h| h.plot == plot) {
                clear(&wall, |q| relative(h, q), h.depth(h.approach), 1.5);
            }
            plot += 1;
        })
        .unwrap();
        assert_eq!(entries.len(), RESIDENTS);
        for entry in entries {
            count += 1;
            let h = entry.home;
            let house = &houses[h.plot];
            styles.insert((house.trade, house.style));
            hands[usize::from(entry.fit.hand < 0.)] = true;
            let pin = entry.hinge.with_z(-entry.hinge.z);
            assert!((relative(h, pin).x.abs() - Dwelling::HALF_OPENING).abs() < 0.001);
            let mut r = returning(seed, entry.id);
            r.job = Job::Walk;
            for (from, to) in [(h.approach, h.bed), (h.bed, h.approach)] {
                r.body.yaw = (to - from).yaw();
                for i in 0..=32 {
                    r.body.pos = from + (to - from) * (i as f32 / 32.);
                    let d = h.depth(r.body.pos);
                    let (opening, _) = response(h, r, 1., 0.);
                    let rotation = swing(entry.fit.hand, opening);
                    for moving in [&entry.leaf, &entry.lights] {
                        clear(
                            moving,
                            |q| relative(h, pin + rotation * (q - pin)),
                            d - 0.265,
                            d + 0.265,
                        );
                    }
                }
            }
        }
    }
    assert_eq!(hands, [true, true]);
    eprintln!(
        "{count} fitted doors across {} occupied styles",
        styles.len()
    );
}
