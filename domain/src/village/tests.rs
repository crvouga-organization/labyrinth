use super::*;
use crate::{Rules, flock::Flock, layout};

#[derive(Debug, Default)]
struct Count {
    visits: [u32; RESIDENTS],
    blocks: [u16; RESIDENTS],
    waves: u32,
    replies: u32,
    unloads: u32,
    grams: u32,
    fed_ticks: u32,
    loads: u32,
    meals: u32,
}

fn watch(seed: u64, barricade: bool, seconds: u32) -> Count {
    let mut map = layout(seed, Rules::load());
    let streets = streets(seed);
    let market = streets.destination(MARKET);
    if barricade {
        map.blocks.push(Block {
            center: market,
            half: p(0.65, 0.65),
            top: 100.,
        });
    }
    let mut flock = Flock::new(seed);
    let mut village = Village::new(seed);
    let mut v = View {
        doors: [valley::LIFT; valley::DRIVES],
        ..View::default()
    };
    let mut count = Count::default();
    for _ in 0..HZ * seconds {
        v.tick += 1;
        v.clock += 1;
        let before = village.people();
        for delivery in village.step(&map, &v, [false; MAX]) {
            if delivery.spill_g > 0 {
                flock.spill(delivery.at, delivery.spill_g);
                if delivery.at.dist(market) < 1. {
                    count.unloads += 1;
                    count.grams += u32::from(delivery.spill_g);
                }
            }
        }
        let people = village.people();
        flock.step(&map, &v, &people, [false; MAX]);
        count.fed_ticks += flock
            .birds()
            .iter()
            .filter(|bird| !bird.airborne && bird.pos.dist(market) < 2.5)
            .count() as u32;
        for (i, r) in people.iter().enumerate() {
            let a = r.body;
            assert!(
                a.pos.dist(before[i].body.pos) * (HZ as f32) < 1.75,
                "teleport {seed} {i}"
            );
            assert_eq!(a.y, port::floor(seed, a.pos));
            if !barricade {
                assert!(
                    !map.blocks.iter().any(|b| b.contains(a.pos, 0.252)),
                    "clipped {seed} {i} {:?}",
                    a.pos
                );
            }
            if before[i].job != r.job && r.job == Job::Greet {
                count.waves += 1;
                if before
                    .iter()
                    .any(|p| p.job == Job::Greet && a.pos.dist(p.body.pos) < 3.5)
                {
                    count.replies += 1;
                }
            }
            if village.minds[i].trips != count.visits[i] {
                count.visits[i] = village.minds[i].trips;
                if r.load_kg > 0 {
                    count.loads += 1;
                }
            }
            count.blocks[i] = count.blocks[i].max(village.minds[i].blocked);
            if !barricade && village.minds[i].blocked==120 && count.blocks[i]==120 {
                let m=&village.minds[i];
                let goal=m.goal as usize;
                let here=cell(a.pos).unwrap();
                let near=position(streets.next(here,goal,1));
                let lead=streets.lead(a.pos,goal).unwrap();
                eprintln!("stuck {i} toward {goal} from {:?} -> {:?} via {:?} goal at {:?} yaw {:.2} speed {:.2} grade {:.3} blocked {}",a.pos,lead,near,streets.destination(goal),a.yaw,m.speed,(port::floor(seed,near)-a.y)/a.pos.dist(near),map.blocks.iter().any(|b|b.contains(a.pos,0.28)));
            }
        }
    }
    count.meals = village.stores.eaten_kg;
    count
}

#[test]
fn market_supply_changes_the_flock_and_the_inns_meals() {
    let stocked = watch(7, false, 300);
    let closed = watch(7, true, 300);
    println!("five minutes with open stall {stocked:?}, barricade {closed:?}");
    assert!(stocked.visits.iter().all(|&n| n >= 2));
    assert!(stocked.waves >= 12 && stocked.replies >= 2);
    assert!(stocked.unloads >= 2 && stocked.grams >= 12 && stocked.loads > 6);
    assert_eq!(closed.grams, 0);
    assert!(stocked.fed_ticks > closed.fed_ticks + 10 * HZ);
    assert!(stocked.meals > closed.meals);
}

#[test]
#[ignore = "five minutes of the whole port on every page"]
fn settlement_sweep() {
    let mut worst = (u32::MAX, 0);
    for seed in (0..valley::PAGES as u64).chain([stream(117, 42), stream(31, 19)]) {
        let out = watch(seed, false, 300);
        println!("seed {seed} {out:?}");
        worst = worst.min((out.unloads, seed));
        assert!(out.visits.iter().all(|&n| n >= 2));
        assert!(out.blocks.iter().all(|&ticks| ticks<2*HZ as u16), "stall {seed}");
        assert!(out.unloads > 0 && out.meals > 0);
    }
    println!("fewest deliveries {worst:?}");
}

#[test]
fn a_visible_unclaimed_object_can_change_a_residents_plans() {
    let map = layout(7, Rules::load());
    let mut workers = Village::new(7);
    let paths = streets(7);
    let mut v = View::default();
    let thief = workers.people[5];
    let aim = paths.lead(thief.body.pos, QUAY).unwrap();
    let pos = thief.body.pos + (aim - thief.body.pos).unit() * 0.82;
    workers.people[5].body.yaw = (pos - thief.body.pos).yaw();
    v.cargo.item = Actor {
        alive: true,
        pos,
        y: port::floor(7, pos),
        ..Default::default()
    };
    let mut obstructed = layout(7, Rules::load());
    obstructed.blocks.push(Block {
        center: (thief.body.pos + pos) * 0.5,
        half: p(0.08, 0.08),
        top: 100.,
    });
    for map in [&obstructed, &map] {
        for _ in 0..8 {
            v.tick += 1;
            workers.step(map, &v, [false; MAX]);
        }
        if std::ptr::eq(map, &obstructed) {
            assert_eq!(workers.claimant(map, &v), None);
        }
    }
    assert_eq!(workers.claimant(&map, &v), Some(5));
    v.cargo.grip = Grip::Player(0);
    assert_eq!(workers.claimant(&map, &v), None);
}
