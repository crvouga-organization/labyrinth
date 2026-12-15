use super::*;

fn player(game: &mut Expedition, id: usize, pos: P) {
    game.join(id);
    let body = &mut game.view.players[id].body;
    body.pos = pos;
    place_actor(&mut game.bodies, id, body, true);
}

fn wait(game: &mut Expedition, ticks: u32) {
    for _ in 0..ticks {
        game.step([None; MAX]);
    }
}

fn act(game: &mut Expedition, id: usize, action: Action) {
    let mut commands = [None; MAX];
    commands[id] = Some(Input {
        seq: game.view.players[id].ack + 1,
        action,
        ..Input::default()
    });
    game.step(commands);
}

#[test]
fn food_behind_a_closed_gate_is_ignored_until_a_teammate_holds_the_plate() {
    let mut game = Expedition::new(7);
    let plate = game.map.plate;
    game.join(0);
    player(&mut game, 1, plate - p(0., 2.));
    game.view.apple = Some(p(0., GATE + 0.4));
    wait(&mut game, 3 * HZ);
    assert!(game.view.goat.pos.dist(game.map.pen) < 0.2);
    assert_eq!(game.view.gate, 0.);

    for seq in 1..=15 {
        let step = Input {
            seq,
            walk: p(0., 1.),
            ..Input::default()
        };
        game.step([None, Some(step), None, None]);
    }
    wait(&mut game, 7 * HZ);
    assert_eq!(game.view.load, 72.);
    assert!(game.view.gate == 1. && !game.view.latched && game.view.feeding);
}

fn compete(game: &mut Expedition, target: P) -> Commands {
    player(game, 0, target - p(0.5, 1.));
    player(game, 1, target - p(-0.5, 1.));
    let take = Some(Input {
        seq: 1,
        action: Action::Use,
        ..Input::default()
    });
    let commands = [take, take, None, None];
    game.step(commands);
    commands
}

#[test]
fn simultaneous_pickups_grant_one_apple_and_replayed_inputs_cannot_retake_it() {
    let mut game = Expedition::new(7);
    let food = game.map.food;
    let commands = compete(&mut game, food);
    assert!(game.view.apple.is_none());
    assert!(game.view.players[0].slots[0] && !game.view.players[1].slots[0]);
    act(&mut game, 0, Action::Drop);
    game.step(commands);
    assert!(game.view.apple.is_some());
    assert!(game.view.players.iter().all(|pl| !pl.slots[0]));
}

#[test]
fn two_simultaneous_takers_get_one_grip_and_no_reward() {
    let mut game = Expedition::new(7);
    let prize = game.map.prize;
    // Simultaneous use can start one lid but cannot grant a grip
    // through it. Replay the press mid-swing and lift once fully open.
    let opening = compete(&mut game, prize);
    assert!(!game.view.found && !game.view.crossing.open());
    game.step(opening);
    assert_eq!(game.view.cargo.grip, harbor::Grip::Free);
    wait(&mut game, u32::from(voyage::OPEN));
    let mut take = opening;
    for cmd in take.iter_mut().flatten() {
        cmd.seq += 1;
    }
    game.step(take);
    assert!(
        game.view.found && !game.view.won && game.view.players[..2].iter().all(|pl| !pl.trophy)
    );
    assert_eq!(game.view.cargo.grip, harbor::Grip::Player(0));
    game.join(2);
    act(&mut game, 1, Action::Use);
    assert!(!game.view.players[2].trophy);
}

#[test]
fn dusk_sends_a_feeding_grazer_home_even_with_the_apple_still_present() {
    let mut game = Expedition::new(7);
    game.join(0);
    game.view.clock = DUSK - 6 * HZ;
    game.view.apple = Some(game.map.plate);
    wait(&mut game, 6 * HZ - 1);
    assert!(game.view.feeding && game.view.gate == 1.);
    wait(&mut game, 5 * HZ);
    assert_eq!(game.view.apple, Some(game.map.plate));
    assert!(!game.view.feeding && game.view.goat.pos.dist(game.map.pen) < 0.2);
    assert_eq!(game.view.gate, 0.);
}

#[test]
fn a_friend_can_rescue_a_downed_player_before_the_hunter_returns_at_dawn() {
    let mut game = Expedition::new(7);
    let victim = game.map.den + p(0., 1.);
    player(&mut game, 0, victim);
    player(&mut game, 1, victim + p(0., 1.));
    game.leave(1);
    game.view.clock = DAY - 3 * HZ;
    wait(&mut game, 2 * HZ);
    assert_eq!(game.view.players[0].life, Life::Down);
    assert!(game.view.hunter.pos.dist(game.map.den) > 3.);
    game.join(1);
    act(&mut game, 1, Action::Use);
    assert_eq!(game.view.players[0].life, Life::Awake);
    wait(&mut game, 4 * HZ);
    assert!(game.view.clock < DUSK && game.view.hunter.pos.dist(game.map.den) < 0.2);
}

#[test]
fn only_a_dead_party_wipes_and_a_returning_survivor_can_rest_until_dawn() {
    let mut game = Expedition::new(7);
    let den = game.map.den;
    let refuge = game.map.refuge;
    player(&mut game, 0, den + p(0., 1.));
    player(&mut game, 1, refuge);
    game.view.clock = NIGHT - 2;
    wait(&mut game, 1);
    assert_eq!(game.view.players[0].life, Life::Awake);
    wait(&mut game, 1);
    assert_eq!(game.view.players[0].life, Life::Down);
    game.leave(1);
    let mut alone = Expedition::restore(&game.checkpoint()).unwrap();
    alone.forget(1);
    wait(&mut alone, 20 * HZ);
    assert_eq!(alone.view.players[0].life, Life::Dead);
    assert!(alone.view.wipe && !alone.view.players[0].body.alive);
    act(&mut alone, 0, Action::New);
    assert!(alone.view.run == 1 && !alone.view.wipe);

    wait(&mut game, 20 * HZ);
    assert_eq!(game.view.players[0].life, Life::Dead);
    assert!(!game.view.wipe && game.view.clock >= NIGHT);
    game.join(1);
    act(&mut game, 1, Action::Sleep);
    assert_eq!(game.view.clock, 0);
    for pl in &game.view.players[..2] {
        assert!(pl.life == Life::Awake && pl.body.alive);
    }
    assert!(game.view.players[0].body.pos.dist(game.map.refuge) < 0.2);
}

#[test]
fn a_feeding_grazer_can_prop_the_gate_until_it_walks_away() {
    // The feeding position is half a metre short of the fruit. Drop it beyond the
    // threshold to put the animal under the gate instead of safely in front of it.
    for (gap, clearance) in [(0.4, 0.), (-0.25, 0.9)] {
        let mut game = Expedition::new(7);
        let plate = game.map.plate;
        let drop_from = p(0., GATE - gap - game.rules.food.drop_m);
        player(&mut game, 0, drop_from);
        player(&mut game, 1, plate);
        game.view.apple = None;
        game.view.players[0].slots[0] = true;
        wait(&mut game, 2 * HZ);
        act(&mut game, 0, Action::Drop);
        wait(&mut game, 6 * HZ);
        assert!(game.view.feeding && game.view.goat.alive && game.view.gate == 1.);
        game.leave(1);
        wait(&mut game, 3 * HZ);
        assert_eq!(game.view.load, 0.);
        assert!((game.view.gate * 3.5 - clearance).abs() < 0.01);
        assert!((game.view.goat.y - height(game.map.seed, GATE)).abs() < 0.01);
        let mut restored = Expedition::restore(&game.checkpoint()).unwrap();
        wait(&mut restored, HZ);
        assert!(restored.view.goat.alive && restored.view.feeding);
        assert!((restored.view.gate * 3.5 - clearance).abs() < 0.01);

        restored.view.clock = DUSK - 1;
        wait(&mut restored, 6 * HZ);
        assert!(restored.view.goat.alive && restored.view.goat.pos.dist(restored.map.pen) < 2.);
        assert_eq!(restored.view.gate, 0.);
    }
}

#[test]
fn a_hunter_can_finish_crossing_as_the_gate_descends() {
    let mut game = Expedition::new(7);
    game.join(0);
    let plate = game.map.plate;
    player(&mut game, 1, plate);
    wait(&mut game, 2 * HZ);
    assert_eq!(game.view.gate, 1.);
    game.leave(1);
    game.view.clock = DAY - 3 * HZ;
    let hunter = &mut game.view.hunter;
    hunter.pos = p(0., GATE + 2.5);
    place_actor(&mut game.bodies, STALKER, hunter, true);
    wait(&mut game, 2 * HZ);
    assert!(game.view.hunter.alive && game.view.hunter.pos.z < GATE - 1.);
    assert_eq!(game.view.gate, 0.);
    let mut restored = Expedition::restore(&game.checkpoint()).unwrap();
    wait(&mut restored, 2 * HZ);
    assert!(restored.view.clock < DUSK && restored.view.hunter.alive);
}

#[test]
fn unloaded_gate_coasts_while_a_seated_pawl_holds_without_load() {
    let mut game = Expedition::new(7);
    let (plate, latch) = (game.map.plate, game.map.latch);
    player(&mut game, 0, latch);
    player(&mut game, 1, plate);
    wait(&mut game, HZ / 2 + 1);
    let partial = game.view.gate;
    assert!(!game.view.latched && (0.1..0.5).contains(&partial));

    game.leave(1);
    wait(&mut game, 1);
    assert_eq!(game.view.load, 0.);
    assert!(game.view.gate > partial, "the rising gate should coast");
    let mut resumed = Expedition::restore(&game.checkpoint()).unwrap();
    for _ in 0..2 * HZ {
        wait(&mut game, 1);
        wait(&mut resumed, 1);
        assert_eq!(game.view.gate, resumed.view.gate);
    }
    assert_eq!(game.view.gate, 0.);
    assert_eq!(game.hash(), resumed.hash());

    game.join(1);
    wait(&mut game, 2 * HZ);
    assert_eq!(game.view.gate, 1.);
    act(&mut game, 0, Action::Use);
    assert!(game.view.latched);
    game.leave(1);
    wait(&mut game, 1);
    let mut latched = Expedition::restore(&game.checkpoint()).unwrap();
    wait(&mut latched, 3 * HZ);
    assert_eq!(latched.view.load, 0.);
    assert!(latched.view.latched && latched.view.gate == 1.);
}

#[test]
fn far_lever_recovers_a_closed_gate_one_physical_stroke_at_a_time() {
    let mut game = Expedition::new(13);
    let q = game.map.latch;
    player(&mut game, 0, q);
    // Both branches begin with the expedition's apple in hand. A loose
    // apple can bring the grazer across the plate during a lever stroke.
    game.view.apple = None;
    game.view.players[0].slots[0] = true;
    wait(&mut game, HZ);
    assert_eq!(game.view.gate, 0.);
    let mut untouched = Expedition::restore(&game.checkpoint()).unwrap();
    act(&mut game, 0, Action::Use);
    let onset = game.view.gate;
    assert!(game.view.latched && (0.0..0.04).contains(&onset));
    wait(&mut game, 2 * HZ);
    let held = game.view.gate;
    assert!((0.04..0.32).contains(&held));
    let mut resumed = Expedition::restore(&game.checkpoint()).unwrap();
    for world in [&mut game, &mut resumed] {
        for _ in 0..14 {
            let old = world.view.gate;
            act(world, 0, Action::Use);
            if old == 1. {
                break;
            }
            wait(world, HZ);
            assert!(
                world.view.gate > old,
                "{old} -> {} limit {} pos {:?}",
                world.view.gate,
                world.view.latched,
                world.view.players[0]
            );
            assert_eq!(world.view.load, 0.);
        }
        assert_eq!(world.view.gate, 1.);
        wait(world, HZ);
        assert_eq!(world.view.gate, 1.);
    }
    assert_eq!(game.hash(), resumed.hash());
    wait(&mut untouched, game.view.tick as u32 - HZ);
    assert_eq!(untouched.view.gate, 0.);
}
