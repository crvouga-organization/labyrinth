use super::*;
use wire::{Actor, Life, Player, worlds};

fn tick(flock: &mut Flock, seed: u64, view: &mut View, worker: Option<Resident>) -> u8 {
    let before = flock.sheep();
    let kg = flock.step(seed, view, worker);
    view.tick += 1;
    view.clock += 1;
    let farm = husbandry::site(seed);
    for (i, (last, now)) in before.into_iter().zip(flock.sheep()).enumerate() {
        assert!(last.pos.dist(now.pos) <= 2.61 * DT, "jump on {seed}, {i}");
        assert!(
            farm.clear_line(last.pos, now.pos),
            "lost support on {seed}, {i}: {:?} to {:?}",
            last.pos,
            now.pos
        );
        for other in flock.sheep().iter().skip(i + 1) {
            assert!(
                other.pos.dist(now.pos) >= 2. * stock::BODY_RADIUS,
                "{seed} crowding"
            );
        }
    }
    kg
}

fn shepherd(pos: P) -> Resident {
    Resident {
        body: Actor {
            alive: true,
            pos,
            ..Actor::default()
        },
        load_kg: 2,
        job: Job::Tend,
        ..Resident::default()
    }
}

#[test]
fn interrupted_delivery_keeps_the_bundle_on_the_worker_and_changes_the_meal() {
    let seed = worlds::id(0);
    let farm = husbandry::site(seed);
    let mut supplied = Flock::new(seed);
    for ewe in &mut supplied.sheep {
        ewe.hunger = 0.85;
        ewe.thirst = 0.15;
    }
    let mut view = View::default();
    let mut worker = shepherd(farm.shelter);
    for _ in 1..UNLOAD {
        assert_eq!(tick(&mut supplied, seed, &mut view, Some(worker)), 0);
    }
    assert_eq!(supplied.fodder_grams(), 0);
    let mut interrupted = supplied.clone();
    let mut other_view = view.clone();
    let mut stopped = worker;
    stopped.job = Job::Startled;
    assert_eq!(
        tick(&mut interrupted, seed, &mut other_view, Some(stopped)),
        0
    );
    let moved = tick(&mut supplied, seed, &mut view, Some(worker));
    assert_eq!(moved, 1);
    worker.load_kg -= moved;
    assert_eq!(supplied.fodder_grams(), 1000);
    for _ in 0..2 * SECOND {
        assert_eq!(tick(&mut supplied, seed, &mut view, Some(worker)), 0);
        assert_eq!(
            tick(&mut interrupted, seed, &mut other_view, Some(stopped)),
            0
        );
    }
    // Resume during the approach, preserving both the forage and memories.
    let save = serde_json::to_vec(&supplied).unwrap();
    let mut restored: Flock = serde_json::from_slice(&save).unwrap();
    let mut replay = view.clone();
    let mut contacted = false;
    for _ in 0..33 * SECOND {
        tick(&mut supplied, seed, &mut view, None);
        tick(&mut interrupted, seed, &mut other_view, None);
        tick(&mut restored, seed, &mut replay, None);
        assert_eq!(supplied, restored);
        if supplied.eaten_grams() > 0 && !contacted {
            contacted = true;
            assert!(
                supplied.sheep().iter().any(|e| {
                    e.pos.dist(rack(farm)) <= stock::FEED_REACH && e.pose == Pose::Graze
                })
            );
        }
        assert_eq!(
            u32::from(supplied.fodder_grams()) + supplied.eaten_grams(),
            1000
        );
    }
    assert!(contacted, "never reached hay: {supplied:?}");
    assert_eq!(
        (interrupted.fodder_grams(), interrupted.eaten_grams()),
        (0, 0)
    );
    assert_ne!(supplied.sheep(), interrupted.sheep());
}

#[test]
fn an_empty_or_distant_worker_cannot_fill_the_rack() {
    let seed = worlds::id(1);
    let farm = husbandry::site(seed);
    let mut sheep = Flock::new(seed);
    let mut empty = shepherd(farm.shelter);
    empty.load_kg = 0;
    for worker in [empty, shepherd(farm.pasture)] {
        for _ in 0..3 * SECOND {
            assert_eq!(sheep.unload(farm, Some(worker)), 0);
        }
    }
    assert_eq!(sheep.fodder_grams(), 0);
}

#[test]
fn a_quiet_observer_can_watch_a_nearby_ewe_until_moving() {
    let seed = worlds::id(0);
    let mut calm = Flock::new(seed);
    let mut startled = calm.clone();
    let start = calm.sheep[0].pos;
    let mut view = View::default();
    let pos = start + (husbandry::site(seed).pasture - start).unit() * 2.5;
    view.players[0] = Player {
        body: Actor {
            pos,
            alive: true,
            ..Actor::default()
        },
        online: true,
        life: Life::Awake,
        ..Player::default()
    };
    calm.step(seed, &view, None);
    view.players[0].body.moving = true;
    startled.step(seed, &view, None);
    assert_eq!(calm.sheep[0].worry, 0);
    assert_eq!(startled.sheep()[0].pose, Pose::Bleat);
    let old_distance = pos.dist(start);
    for _ in 0..SECOND {
        tick(&mut startled, seed, &mut view, None);
    }
    assert!(startled.sheep[0].pos.dist(pos) > old_distance);
}

fn walk_to_water_and_bed(seed: u64) {
    let f = husbandry::site(seed);
    let mut flock = Flock::new(seed);
    for ewe in &mut flock.sheep {
        ewe.thirst = 0.05;
    }
    flock.sheep[0].thirst = 0.9;
    let mut view = View::default();
    for _ in 0..110 * SECOND {
        tick(&mut flock, seed, &mut view, None);
        if flock.watered() > 0 {
            break;
        }
    }
    let ewe = flock.sheep[0];
    assert!(
        ewe.pos.dist(f.drink) <= 0.031 && ewe.thirst < 0.06,
        "{seed} bank {ewe:?}"
    );
    assert_eq!(flock.watered(), 1);
    view.clock = DUSK;
    for _ in 0..120 * SECOND {
        tick(&mut flock, seed, &mut view, None);
        if flock.sheep.iter().all(|e| e.pose == Pose::Rest) {
            return;
        }
    }
    panic!("{seed} no bed at {:?}, flock {:?}", f.shelter, flock.sheep);
}

#[test]
fn water_then_shelter_requires_a_walk_both_ways() {
    walk_to_water_and_bed(worlds::id(0));
    walk_to_water_and_bed(*worlds::installed().last().unwrap());
}

#[test]
#[ignore = "extended survey across every installed farm"]
fn every_flock_can_drink_and_bed_down() {
    for &seed in worlds::installed() {
        walk_to_water_and_bed(seed);
    }
}
