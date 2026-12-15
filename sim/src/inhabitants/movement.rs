use super::*;

#[test]
fn a_grazer_gives_way_when_someone_takes_the_fruit_it_is_eating() {
    let mut game = Expedition::new(7);
    game.join(0);
    let position = game.map.pen - p(game.map.side * 2.2, 2.);
    game.view.goat.pos = position;
    place_actor(&mut game.bodies, GRAZER, &mut game.view.goat, true);
    game.view.apple = Some(position - p(0., 0.5));
    let body = &mut game.view.players[0].body;
    body.pos = position - p(0., 1.5);
    place_actor(&mut game.bodies, 0, body, true);
    for _ in 0..HZ {
        game.step([None; MAX]);
    }
    assert!(game.view.feeding);
    let mut quiet = Expedition::restore(&game.checkpoint()).unwrap();
    let command = |action| {
        [
            Some(Input {
                seq: 1,
                action,
                ..Default::default()
            }),
            None,
            None,
            None,
        ]
    };
    game.step(command(Action::Use));
    quiet.step(command(Action::None));
    for _ in 0..HZ / 2 {
        game.step([None; MAX]);
        quiet.step([None; MAX]);
    }
    assert!(game.view.players[0].slots[0] && game.view.scared && !game.view.feeding);
    assert!(quiet.view.feeding && !quiet.view.scared);
    assert!(game.view.goat.pos.dist(game.map.pen) + 1. < quiet.view.goat.pos.dist(game.map.pen));
}

fn meadow(seed: u64) -> Expedition {
    let mut game = Expedition::new(seed);
    game.join(0);
    game.view.players[0].slots[0] = true;
    game.view.apple = None;
    game
}

#[test]
fn a_quiet_voice_behind_the_pen_draws_a_turn_before_a_shout_causes_flight() {
    let mut start = meadow(7);
    let ear = start.map.pen;
    let speaker = ear + p(start.map.side, -4.);
    let body = &mut start.view.players[0].body;
    body.pos = speaker;
    place_actor(&mut start.bodies, 0, body, true);
    let threshold = start.rules.grazer.flees_db;
    let snapshot = start.checkpoint();
    for loud in [0, threshold - 5, threshold] {
        let mut game = Expedition::restore(&snapshot).unwrap();
        for tick in 0..HZ {
            let input = Input {
                seq: u64::from(tick + 1),
                loud,
                ..Default::default()
            };
            game.step([Some(input), None, None, None]);
            assert_eq!(game.view.scared, loud >= threshold);
        }
        let r = game.view.goat;
        println!(
            "voice {loud}, ear offset {:.3}, facing {:?}",
            r.pos.dist(ear),
            forward(r.yaw)
        );
        let looking = forward(r.yaw).dot((speaker - r.pos).unit()) > 0.95;
        assert_eq!(looking, loud > 0);
        if looking {
            assert!(r.pos.dist(ear) < 0.18);
        }
    }
}

#[test]
fn an_approaching_hunter_matters_even_without_a_player_in_the_yard() {
    let mut start = meadow(7);
    start.view.clock = DUSK;
    let r = &mut start.view.hunter;
    r.pos = start.view.goat.pos - p(0., 4.1);
    place_actor(&mut start.bodies, STALKER, r, true);
    let snapshot = start.checkpoint();
    for towards in [false, true] {
        let mut game = Expedition::restore(&snapshot).unwrap();
        let direction = if towards { p(0., 1.) } else { p(0., -1.) };
        game.bodies.drive(STALKER, direction * 1.5);
        game.view.hunter = game.bodies.read(STALKER, direction.yaw());
        game.step([None; MAX]);
        assert_eq!(game.view.scared, towards);
        let mut copy = Expedition::restore(&game.checkpoint()).unwrap();
        for _ in 0..2 * HZ {
            game.step([None; MAX]);
            copy.step([None; MAX]);
        }
        assert_eq!(game.hash(), copy.hash());
    }
}

fn watch(seed: u64) -> [f32; 2] {
    let mut game = meadow(seed);
    let mut travel = [0.; 2];
    let mut stops = [0; 2];
    let mut far = [0_f32; 2];
    let mut turns = [0_f32; 2];
    for _ in 0..HZ * 20 {
        let before = [game.view.goat, game.view.hunter];
        game.step([None; MAX]);
        for (i, r) in [game.view.goat, game.view.hunter].into_iter().enumerate() {
            let old = before[i];
            let dist = r.pos.dist(old.pos);
            travel[i] += dist;
            stops[i] += u32::from(old.moving && !r.moving);
            far[i] = far[i].max(r.pos.dist([game.map.pen, game.map.den][i]));
            assert!(
                dist * (HZ as f32) < 2.8,
                "jump on {seed} at {}",
                game.view.tick
            );
            let dot = forward(old.yaw).dot(forward(r.yaw));
            assert!(dot > 0.97);
            turns[i] += dot.min(1.).acos() / std::f32::consts::TAU;
            assert!(!game.map.blocks.iter().any(|b| b.contains(r.pos, 0.28)));
        }
        assert_eq!(
            game.view.load, 0.,
            "idle animal pressed the scale on {seed}"
        );
    }
    println!(
        "seed {seed} walked {travel:?} m, farthest {far:?} m, stopped {stops:?}, turns {turns:?}"
    );
    travel
}

#[test]
fn both_animals_can_move_without_seeing_the_crew_or_fruit() {
    assert!(watch(7).into_iter().all(|distance| distance > 1.));
}

#[test]
#[ignore = "watch the unprompted yard on every page"]
fn yard_sweep() {
    for seed in (0..valley::PAGES as u64).chain([stream(41, 77), stream(19, 27)]) {
        assert!(watch(seed).into_iter().all(|distance| distance > 1.));
    }
}
