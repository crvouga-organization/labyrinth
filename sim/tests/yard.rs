//! One seed and identical input streams except for the named intervention.
//! No direct writes to poses, inventory, the clock or mechanism state.
use scenario::Walk;
use sim::{Expedition, Rules};
use wire::{Action, HZ, Input, P, p};

fn step(game: &mut Expedition, input: Input) {
    assert!(input.valid());
    assert_eq!(game.view().players[0].ack + 1, input.seq);
    game.step([Some(input), None, None, None]);
    assert!(!game.view().latched);
}

fn report(case: &str, game: &Expedition) {
    let v = game.view();
    let distance = |pos: P| pos.dist(game.map().plate);
    println!(
        "yard seed={} case={case} tick={} apple_on_plate={} feeding={} scared={} goat_m={:.2} barrel_m={:.2} load_kg={:.1} gate_fraction={:.3}",
        game.map().seed,
        v.tick,
        v.apple.is_some_and(|q| distance(q) < 0.2),
        v.feeding,
        v.scared,
        distance(v.goat.pos),
        distance(v.barrel.pos),
        v.load,
        v.gate
    );
}

fn command(game: &Expedition, action: Action, walk: P) -> Input {
    Input {
        seq: game.view().players[0].ack + 1,
        yaw: p(game.map().side, 0.).yaw(),
        walk,
        action,
        ..Input::default()
    }
}

#[test]
fn one_yard_different_causes() {
    let rules = Rules::load();
    let mut lighter = rules;
    lighter.grazer.mass_kg = rules.scale.threshold_kg * 0.75;
    let mut absent = rules;
    absent.grazer = Default::default(); // Same definition as an omitted inhabitant pack.
    let mut game = Expedition::new(7);
    let mut light = Expedition::configured(7, lighter);
    let mut empty = Expedition::configured(7, absent);
    for world in [&mut game, &mut light, &mut empty] {
        world.join(0);
    }
    let mut walk = Walk::route(game.map(), true);
    let mut kept = None;
    for _ in 0..scenario::VOYAGE_TICKS {
        let input = walk.next(game.view(), 0);
        if input.action == Action::Drop {
            kept = Some(Expedition::restore(&game.checkpoint()).unwrap());
        }
        if let Some(control) = &mut kept {
            step(
                control,
                Input {
                    action: Action::None,
                    ..input
                },
            );
            assert_eq!((control.view().load, control.view().gate), (0., 0.));
        }
        for world in [&mut game, &mut light, &mut empty] {
            step(world, input);
        }
        if game.view().feeding && game.view().gate == 1. {
            break;
        }
    }
    let kept = kept.unwrap_or_else(|| {
        let v = game.view();
        panic!(
            "walk never dropped the apple at tick {}, actor {:?}, slots {:?}, fruit {:?}",
            v.tick, v.players[0].body, v.players[0].slots, v.apple
        )
    });
    for (label, world) in [
        ("apple", &game),
        ("kept", &kept),
        ("light", &light),
        ("absent", &empty),
    ] {
        report(label, world);
        assert_eq!(world.view().tick, game.view().tick);
    }
    let plate = game.map().plate;
    assert!(game.view().apple.unwrap().dist(plate) < 0.2);
    assert!(kept.view().players[0].slots[0] && !kept.view().feeding);
    assert!(!empty.view().goat.alive && empty.view().apple.unwrap().dist(plate) < 0.2);
    assert_eq!((empty.view().load, empty.view().gate), (0., 0.));
    assert!(light.view().feeding && game.view().feeding);
    assert_eq!(
        (light.view().load, light.view().gate),
        (lighter.grazer.mass_kg, 0.)
    );
    assert_eq!(
        (game.view().load, game.view().gate),
        (rules.grazer.mass_kg, 1.)
    );

    // Omit just the whistle in the control. Save during real downward motion,
    // while the goat is still retreating and its fear memory must survive.
    let mut quiet = Expedition::restore(&game.checkpoint()).unwrap();
    let mut resumed = None;
    for t in 0..3 * HZ {
        let input = command(
            &game,
            if t == 0 { Action::Call } else { Action::None },
            P::default(),
        );
        step(&mut game, input);
        step(
            &mut quiet,
            Input {
                action: Action::None,
                ..input
            },
        );
        if let Some(copy) = &mut resumed {
            step(copy, input);
        } else if (0.1..0.9).contains(&game.view().gate) {
            report("save", &game);
            resumed = Some(Expedition::restore(&game.checkpoint()).unwrap());
        }
    }
    let mut resumed = resumed.expect("no partial descent");
    assert_eq!(game.hash(), resumed.hash());
    report("whistle", &resumed);
    report("quiet", &quiet);
    assert_eq!(quiet.view().apple, resumed.view().apple);
    assert!(quiet.view().feeding && quiet.view().gate == 1.);
    assert!(resumed.view().scared && !resumed.view().feeding);
    assert_eq!((resumed.view().load, resumed.view().gate), (0., 0.));

    // Retrieve the fruit, then strafe beside the barrel. Both walkers stay
    // clear of the scale and neither can push the barrel with their feet.
    let side = p(resumed.map().side * 1.75, 0.);
    for goal in [plate - p(0., 1.8), resumed.map().barrel - side] {
        for _ in 0..2 * HZ {
            let delta = goal - resumed.view().players[0].body.pos;
            if delta.len() < 0.09 {
                break;
            }
            let input = command(&resumed, Action::None, delta.unit());
            step(&mut resumed, input);
        }
        assert!(goal.dist(resumed.view().players[0].body.pos) < 0.09);
        if resumed.view().apple.is_some() {
            let take = command(&resumed, Action::Use, P::default());
            step(&mut resumed, take);
            assert!(resumed.view().players[0].slots[0]);
        }
    }
    let mut untouched = Expedition::restore(&resumed.checkpoint()).unwrap();
    for t in 0..6 * HZ {
        let delta = plate - side - resumed.view().players[0].body.pos;
        let walk = if delta.len() > 0.09 {
            delta.unit()
        } else {
            P::default()
        };
        let action = if t == 0 || t == 3 * HZ {
            Action::Use
        } else {
            Action::None
        };
        let input = command(&resumed, action, walk);
        step(&mut resumed, input);
        step(
            &mut untouched,
            if t == 0 {
                Input {
                    action: Action::None,
                    ..input
                }
            } else {
                input
            },
        );
        assert_eq!(resumed.view().holder, (t < 3 * HZ).then_some(0));
        assert_eq!((untouched.view().load, untouched.view().gate), (0., 0.));
    }
    report("barrel", &resumed);
    report("untouched", &untouched);
    assert!(resumed.view().apple.is_none() && !resumed.view().feeding);
    assert!(resumed.view().barrel.pos.dist(plate) < resumed.map().half_plate);
    assert_eq!(
        (resumed.view().load, resumed.view().gate),
        (rules.scale.weight_kg, 1.)
    );
}
