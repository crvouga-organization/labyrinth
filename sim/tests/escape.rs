//! A complete crossing from a fresh spawn using the public input surface.
use scenario::Walk;
use sim::Expedition;
use wire::{Action, DAY, HZ, Life, MAX, START, valley};

fn prove(seed: u64) {
    let mut game = Expedition::new(seed);
    assert_eq!(game.map().seed, seed, "unexpected survey fallback");
    game.join(0);
    let mut walk = Walk::escape(game.map()).expect("no clear route from the side gates");
    let mut distance = 0.;
    let mut previous = START;
    let mut entered = false;
    for _ in 0..DAY {
        let input = walk.next(game.view(), 0);
        assert!(input.valid() && input.action == Action::None);
        let mut commands = [None; MAX];
        commands[0] = Some(input);
        game.step(commands);
        let view = game.view();
        let player = view.players[0];
        assert_eq!(player.life, Life::Awake);
        let pos = player.body.pos;
        distance += previous.dist(pos);
        if !entered && valley::depth(pos) > 0. {
            assert!(
                valley::PORTALS
                    .iter()
                    .any(|gate| gate.center.dist(pos) < gate.half_width)
            );
            entered = true;
        }
        // Measure the threshold independently of the authority's win check.
        let crossed = valley::outside(seed, pos);
        assert_eq!(view.won, crossed, "seed {seed} at {pos:?}");
        assert_eq!(player.trophy, crossed);
        if crossed {
            assert!(
                entered
                    && valley::exits(seed).iter().any(|gap| {
                        let (along, side) = gap.offset(pos);
                        along > 3. && side < gap.half_width
                    })
            );
            println!(
                "seed {seed} escaped at {pos:?} after {distance:.1} m in {:.1} s",
                view.tick as f32 / HZ as f32
            );
            return;
        }
        previous = pos;
    }
    panic!("seed {seed} failed at leg {} near {previous:?}", walk.index);
}

#[test]
fn escape_through_the_outer_wall() {
    prove(7);
}

#[test]
#[ignore = "cargo test --locked -p sim --test escape -- --ignored --nocapture"]
fn escape_every_compiled_page() {
    for seed in 0..valley::PAGES as u64 {
        prove(seed);
    }
}

#[test]
fn no_straight_shot_from_a_gate_to_an_exit() {
    let mut offsets = std::collections::BTreeSet::new();
    for seed in 0..valley::PAGES as u64 {
        let walls = valley::walls(seed);
        let mut min = wire::p(f32::MAX, f32::MAX);
        let mut max = min * -1.;
        for wall in walls {
            let a = wall.center - wall.half;
            let b = wall.center + wall.half;
            min = wire::p(a.x.min(min.x), a.z.min(min.z));
            max = wire::p(b.x.max(max.x), b.z.max(max.z));
        }
        let shift = valley::CENTRE - (min + max) * 0.5;
        assert!(shift.x.abs() >= 64. && shift.z.abs() >= 64.);
        offsets.insert((shift.x as i32, shift.z as i32));
        let free = [valley::LIFT; valley::DRIVES];
        for door in valley::PORTALS {
            assert!(
                valley::blocked(
                    seed,
                    door.center,
                    door.center + door.outward * 700.,
                    free,
                    1.6
                ),
                "seed {seed} has an unbroken cardinal line from {door:?}"
            );
            for end in valley::exits(seed) {
                assert!(
                    valley::blocked(seed, door.center, end.center, free, 1.6),
                    "seed {seed} has a direct sightline from {door:?} to {end:?}"
                );
            }
        }
    }
    assert!(offsets.len() >= 16);
    println!(
        "{} distinct offsets, 128 outward headings and 384 direct bearings blocked",
        offsets.len()
    );
}

#[test]
fn dusk_restore_and_late_arrival_observe_the_same_stalled_slab() {
    let gap = valley::PORTALS[1];
    let mut game = Expedition::fixture_at(7, wire::NIGHT - 1, gap.center, 0.);
    game.join(0);
    for _ in 0..2 * HZ {
        game.step([None; MAX]);
    }
    assert!((0.1..4.9).contains(&game.view().doors[1]));
    let mut resumed = Expedition::restore(&game.checkpoint()).unwrap();
    for world in [&mut game, &mut resumed] {
        world.join(1);
        for _ in 0..9 * HZ {
            world.step([None; MAX]);
        }
        let lifts = world.view().doors;
        assert!((1.6..1.9).contains(&lifts[1]), "{lifts:?}");
        assert!(lifts[4] < 0.02 && lifts[5] > 4.98);
        world.leave(0);
        for _ in 0..4 * HZ {
            world.step([None; MAX]);
        }
        assert!(world.view().doors[1] < 0.02);
        assert!(!world.map().unobstructed(
            gap.center - gap.outward,
            gap.center + gap.outward,
            1.,
            world.view().doors,
            1.6
        ));
        assert!(!world.view().won);
    }
    assert_eq!(game.hash(), resumed.hash());
}
