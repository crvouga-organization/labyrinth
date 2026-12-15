use scenario::Walk;
use sim::Expedition;
use wire::*;

fn command(game: &mut Expedition, action: Action, walk: P) {
    let input = Input {
        seq: game.view().players[0].ack + 1,
        action,
        walk,
        ..Input::default()
    };
    game.step([Some(input), None, None, None]);
}

#[test]
fn call_interrupts_feeding_and_taking_the_apple_keeps_the_gate_closed() {
    let mut game = Expedition::new(7);
    game.join(0);
    let mut approach = Walk::route(game.map(), true);
    for _ in 0..scenario::VOYAGE_TICKS {
        let input = approach.next(game.view(), 0);
        game.step([Some(input), None, None, None]);
        if game.view().feeding && game.view().gate == 1. {
            break;
        }
    }

    // Only the grazer should support the gate, well beyond the release delay.
    let plate = game.map().plate;
    let apple = game.view().apple.unwrap();
    let mass = domain::Rules::load().grazer.mass_kg;
    assert!(apple.dist(plate) < 0.2);
    for _ in 0..HZ {
        game.step([None; MAX]);
        let v = game.view();
        assert!(v.players[0].body.pos.dist(plate) > 2. && v.barrel.pos.dist(plate) > 2.);
        assert!(v.feeding && v.goat.pos.dist(apple) < 0.55);
        assert!((v.load - mass).abs() < 0.01 && v.gate == 1. && !v.latched);
    }

    command(&mut game, Action::Call, P::default());
    assert!(game.view().scared && !game.view().feeding);
    for _ in 0..HZ {
        game.step([None; MAX]);
    }
    assert_eq!(game.view().apple, Some(apple));
    assert!(game.view().load == 0. && game.view().gate < 1.);

    for _ in 0..HZ {
        let delta = apple - game.view().players[0].body.pos;
        if delta.len() < 2. {
            break;
        }
        command(&mut game, Action::None, delta.unit());
    }
    // Replay the same wait from the same position, changing only the pickup.
    let mut left_on_plate = Expedition::restore(&game.checkpoint()).unwrap();
    command(&mut game, Action::Use, P::default());
    command(&mut left_on_plate, Action::None, P::default());
    assert!(game.view().apple.is_none() && game.view().players[0].slots[0]);
    for _ in 0..2 * HZ {
        game.step([None; MAX]);
        left_on_plate.step([None; MAX]);
    }
    assert!(game.view().goat.pos.dist(game.map().pen) < 0.2);
    assert_eq!(game.view().gate, 0.);
    assert_eq!(left_on_plate.view().gate, 0.);

    for _ in 0..10 * HZ {
        game.step([None; MAX]);
        left_on_plate.step([None; MAX]);
        assert_eq!(game.view().gate, 0.);
    }
    assert!(!game.view().scared && !game.view().latched);
    assert!(left_on_plate.view().feeding && left_on_plate.view().gate == 1.);
}

#[test]
fn the_first_lift_comes_from_the_grazer_on_both_input_walks() {
    let mass = domain::Rules::load().grazer.mass_kg;
    for tour in [false, true] {
        let mut game = Expedition::new(7);
        game.join(0);
        let mut walk = if tour {
            Walk::tour(game.map(), true)
        } else {
            Walk::route(game.map(), true)
        };
        let mut dropped = false;
        let mut lifted = false;
        for _ in 0..scenario::VOYAGE_TICKS {
            let c = walk.next(game.view(), 0);
            game.step([Some(c), None, None, None]);
            let v = game.view();
            if !lifted && v.load > 0. {
                assert!(dropped, "plate pressed before drop at {}", v.tick);
                assert!((v.load - mass).abs() < 0.01);
                assert!(v.players[0].body.pos.dist(game.map().plate) > 2.);
                lifted = true;
            }
            if !lifted {
                assert_eq!(v.gate, 0.)
            }
            dropped |= c.action == Action::Drop;
            if walk.done() {
                break;
            }
        }
        assert!(lifted && walk.done() && game.view().won && game.view().latched);
    }
}
