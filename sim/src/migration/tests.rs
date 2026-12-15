use super::*;

fn advance(game: &mut Expedition, ticks: u32) {
    for _ in 0..ticks {
        game.step([None; MAX]);
    }
}

fn place(game: &mut Expedition, i: usize, q: P) {
    game.join(i);
    game.bodies.place(i, q, true);
    game.view.players[i].body = game.bodies.read(i, 0.);
}

fn use_at(game: &mut Expedition, i: usize, target: P) {
    let pl = game.view.players[i];
    let mut inputs = [None; MAX];
    inputs[i] = Some(Input {
        seq: pl.ack + 1,
        action: Action::Use,
        yaw: (target - pl.body.pos).yaw(),
        ..Default::default()
    });
    game.step(inputs);
}

#[test]
fn v9_first_town_keeps_its_work_and_replays_with_the_new_mechanisms() {
    let mut game = Expedition::new(27);
    game.village = domain::village::Village::on_street(27);
    let prize = game.map.prize;
    place(&mut game, 0, prize - p(0., 1.1));
    use_at(&mut game, 0, prize);
    advance(&mut game, u32::from(voyage::OPEN));
    use_at(&mut game, 0, prize);
    advance(&mut game, 5 * HZ);
    game.version = 9;
    let residents = |world: &Expedition| {
        bincode::serialize(&domain::village::VillageV9::from(&world.village)).unwrap()
    };
    let bytes = game.checkpoint();
    let mut restored = Expedition::restore(&bytes).unwrap();
    assert_eq!(restored.version, VERSION);
    assert_eq!(residents(&game), residents(&restored));
    assert_eq!(restored.view.cargo.grip, harbor::Grip::Player(0));
    assert_eq!(restored.view.cargo.item.pos, game.view.cargo.item.pos);
    assert!(restored.view.found && !restored.view.won);
    let mut branch = Expedition::restore(&restored.checkpoint()).unwrap();
    assert_eq!(restored.hash(), branch.hash());
    advance(&mut restored, HZ);
    advance(&mut branch, HZ);
    assert_eq!(restored.hash(), branch.hash());
    assert!(Expedition::restore(&bytes[..bytes.len() - 1]).is_err());
    let mut mislabeled = bytes;
    mislabeled[..4].copy_from_slice(&VERSION.to_le_bytes());
    assert!(Expedition::restore(&mislabeled).is_err());
}

#[test]
fn v9_an_old_position_at_a_new_hinge_keeps_the_passage_closed() {
    let mut game = Expedition::new(25);
    let leaf = valley::wicket::sites(game.map.seed)[0];
    let at = (leaf.hinge(0) + leaf.tip(0, 0.)) * 0.5;
    place(&mut game, 0, at);
    game.version = 9;
    let mut restored = Expedition::restore(&game.checkpoint()).unwrap();
    let q = restored.view.players[0].body.pos;
    let clearance = (q - at).dot(leaf.outward).abs();
    assert!(clearance >= 0.30 + valley::wicket::THICK * 0.5 && q.dist(at) <= 0.75);
    advance(&mut restored, HZ);
    assert!(
        restored.view.wickets[0]
            .iter()
            .all(|angle| angle.abs() < 0.001)
    );
}

#[test]
fn v8_keeps_a_disconnected_passenger_on_the_arriving_boat() {
    let mut game = Expedition::new(22);
    for i in 0..MAX {
        place(&mut game, i, harbor::seat(22, i, 0));
    }
    use_at(&mut game, 0, harbor::berth(22));
    advance(&mut game, 2 * HZ - 1);
    game.leave(1);
    advance(&mut game, HZ);
    game.version = 8;
    let mut restored = Expedition::restore(&game.checkpoint()).unwrap();
    for i in 0..MAX {
        assert_eq!(
            restored.view.players[i].body.pos,
            game.view.players[i].body.pos
        );
        assert!(restored.participated(i));
    }
    restored.join(1);
    advance(&mut restored, 7 * HZ);
    for pl in restored.view.players {
        assert!(harbor::aboard(
            pl.body.pos,
            harbor::berth(restored.map.seed)
        ));
        assert!((pl.body.y - harbor::DECK).abs() < 0.04);
    }
}

#[test]
fn v8_a_stalled_door_remains_supported_until_the_load_leaves() {
    let sill = valley::gates(22)[0];
    let mut game = Expedition::fixture_at(22, NIGHT - 1, sill.center, 0.);
    game.join(0);
    game.version = 8;
    advance(&mut game, HZ * 10);
    let lift = game.view.doors[0];
    assert!((1.70..1.80).contains(&lift));
    let mut restored = Expedition::restore(&game.checkpoint()).unwrap();
    assert!((restored.view.doors[0] - lift).abs() < 0.001);
    restored.join(1);
    advance(&mut restored, HZ);
    assert!((restored.view.doors[0] - lift).abs() < 0.02);
    restored.leave(0);
    advance(&mut restored, 4 * HZ);
    assert!(restored.view.doors[0] < 0.01);
}

#[test]
fn v8_a_loaded_counterweight_keeps_its_grip_and_continues_to_rise() {
    let mut game = Expedition::new(13);
    let plate = game.map.plate;
    place(&mut game, 0, plate - p(0., 1.25));
    game.bodies.place(WEIGHT, plate, true);
    advance(&mut game, 11);
    use_at(&mut game, 0, plate);
    assert_eq!(game.view.holder, Some(0));
    assert!(game.view.load > game.rules.scale.threshold_kg && game.view.gate > 0.);
    game.version = 8;
    let mut restored = Expedition::restore(&game.checkpoint()).unwrap();
    assert_eq!(restored.view.barrel.pos, game.view.barrel.pos);
    assert_eq!(restored.view.load, game.view.load);
    assert_eq!(restored.view.gate, game.view.gate);
    advance(&mut restored, HZ / 2);
    assert_eq!(restored.view.holder, Some(0));
    assert!(restored.view.load > game.rules.scale.threshold_kg);
    assert!(restored.view.gate > game.view.gate && !restored.view.latched);
}

#[test]
fn v8_rebuilds_the_port_while_a_carrier_is_returning_with_a_partial_latch() {
    let rules = Rules::load();
    let mut legacy_map = layout(17, rules);
    // One of the former outer masonry runs. This old solid is present in
    // both the saved layout and the Rapier scene, not just a stale version.
    let old_wall = Block {
        center: p(58.5, 12.86),
        half: p(44.5, 5.),
        top: 42.,
    };
    legacy_map.blocks.push(old_wall);
    let mut game = Expedition::from_layout(legacy_map, rules);
    let prize = game.map.prize;
    let latch = game.map.latch;
    place(&mut game, 0, prize - p(0., 1.1));
    place(&mut game, 1, latch);
    use_at(&mut game, 0, prize);
    advance(&mut game, u32::from(voyage::OPEN));
    use_at(&mut game, 0, prize);
    advance(&mut game, HZ);
    use_at(&mut game, 1, latch);
    advance(&mut game, 4);
    assert!(game.view.latched && game.view.gate > 0. && game.view.gate < 0.5);
    assert_eq!(game.view.cargo.grip, harbor::Grip::Player(0));
    game.version = 8;
    game.view.players[1].slots[2] = true;
    game.view.apple = None;
    game.view.run = 6;
    game.crop = 813;
    let mut restored = Expedition::restore(&game.checkpoint()).unwrap();
    assert_eq!(restored.map.seed, 17);
    assert_eq!(restored.map.blocks.len(), layout(17, rules).blocks.len());
    assert_eq!(restored.view.run, 6);
    assert_eq!(restored.view.crop, 813);
    assert_eq!(restored.view.clock, game.view.clock);
    assert!(restored.view.players[1].slots[2] && restored.view.apple.is_none());
    assert_eq!(restored.view.cargo.item.pos, game.view.cargo.item.pos);
    assert_eq!(restored.view.cargo.item.y, game.view.cargo.item.y);
    assert_eq!(restored.view.cargo.grip, harbor::Grip::Player(0));
    assert!(restored.view.found && !restored.view.won && restored.view.latched);
    let mut replay = Expedition::restore(&restored.checkpoint()).unwrap();
    for _ in 0..HZ {
        for world in [&mut restored, &mut replay, &mut game] {
            world.step([None; MAX]);
        }
        assert!((restored.view.gate - game.view.gate).abs() < 0.005);
        assert_eq!(restored.view.cargo.grip, harbor::Grip::Player(0));
    }
    assert_eq!(restored.hash(), replay.hash());
    restored.leave(0);
    assert_eq!(restored.view.cargo.grip, harbor::Grip::Free);
    assert!(restored.view.cargo.item.pos.dist(prize) < 1.);
    assert!(!restored.view.won && restored.view.players.iter().all(|p| !p.trophy));
}

#[test]
fn v7_preserves_the_crew_and_clock_without_awarding_a_second_victory() {
    let mut game = Expedition::fixture_at_clock(31, NIGHT + HZ);
    for i in 0..MAX {
        place(
            &mut game,
            i,
            inlet::site(31).landing + p(i as f32 * 0.7, 0.),
        );
    }
    game.leave(3);
    game.version = 7;
    game.view.players[0].life = Life::Down;
    game.bleed[0] = 27;
    game.view.players[1].life = Life::Dead;
    game.view.players[1].trophy = true;
    game.view.won = true;
    game.view.found = true;
    game.view.run = 17;
    // The old server persisted the draw before looking up slot 31.
    game.map.seed = 991;
    let mut restored = Expedition::restore(&game.checkpoint()).unwrap();
    assert_eq!(restored.map.seed, 31);
    assert_eq!(restored.view.tick, game.view.tick);
    assert_eq!(restored.view.clock, NIGHT + HZ);
    assert_eq!(restored.view.run, 17);
    assert_eq!(restored.view.doors, [0.; valley::DRIVES]);
    assert!((0..MAX).all(|i| restored.participated(i)));
    assert!(!restored.view.players[3].online);
    assert!(restored.view.players[1].trophy);
    assert!(!restored.view.found && !restored.view.won);
    assert_eq!(restored.view.cargo.item.pos, restored.map.prize);
    assert_eq!(restored.view.cargo.grip, harbor::Grip::Free);
    advance(&mut restored, 1);
    assert_eq!(restored.view.players[0].life, Life::Down);
    assert_eq!(restored.bleed[0], 26);
    assert_eq!(restored.view.players[1].life, Life::Dead);
    assert!(!restored.view.wipe);
}

#[test]
fn v8_only_moves_a_blocked_body_and_reacquires_its_floor_nearby() {
    for seed in [25, 27] {
        let rules = Rules::load();
        let mut map = layout(seed, rules);
        let lot = *terrain::plots(seed).last().unwrap();
        map.blocks.retain(|b| b.center != lot.center);
        let mut game = Expedition::from_layout(map, rules);
        place(&mut game, 0, lot.center);
        place(&mut game, 1, inlet::site(seed).landing);
        game.leave(0);
        // A second traveller occupied the same spot after the first left.
        place(&mut game, 2, lot.center);
        game.leave(2);
        game.version = 8;
        let bytes = game.checkpoint();
        let mut restored = Expedition::restore(&bytes).unwrap();
        let moved = restored.view.players[0].body.pos;
        assert_eq!(restored.hash(), Expedition::restore(&bytes).unwrap().hash());
        assert!(moved.dist(lot.center) < 6. && !lot.contains(moved, 0.30));
        assert!(moved.dist(restored.view.players[2].body.pos) >= 0.62);
        assert_eq!(restored.view.players[1].body.pos, inlet::site(seed).landing);
        restored.join(0);
        restored.join(2);
        advance(&mut restored, HZ);
        let body = restored.view.players[0].body;
        assert!(body.pos.dist(moved) < 0.35);
        assert!((body.y - port::floor(seed, body.pos)).abs() < 0.12);
    }
}

fn holding_over_the_cradle() -> Expedition {
    let mut game = Expedition::new(29);
    game.join(0);
    game.join(1);
    game.leave(1);
    advance(&mut game, 10 * HZ);
    let seat = flagship::cradle(game.map.seed);
    let edge = seat + p(-0.18, 1.16);
    game.bodies.recover_cargo(edge);
    place(&mut game, 0, seat + p(-1.03, 0.83));
    advance(&mut game, 4 * HZ);
    use_at(&mut game, 0, edge);
    assert_eq!(game.view.cargo.grip, harbor::Grip::Player(0));
    advance(&mut game, HZ);
    game.step([
        Some(Input {
            seq: game.view.players[0].ack + 1,
            yaw: (seat - game.view.players[0].body.pos).yaw(),
            ..Default::default()
        }),
        None,
        None,
        None,
    ]);
    advance(&mut game, HZ);
    assert_eq!(game.view.cargo.grip, harbor::Grip::Player(0));
    game
}

fn start_stowing(game: &mut Expedition) {
    let seat = harbor::cradle(game.map.seed, game.view.tick);
    use_at(game, 0, seat);
    assert_eq!(game.view.cargo.grip, harbor::Grip::Stowing(0));
}

#[test]
fn moving_the_harbour_preserves_the_load_in_hands_and_during_lowering() {
    for stowing in [false, true] {
        let mut game = holding_over_the_cradle();
        if stowing {
            start_stowing(&mut game);
        }
        let offset = game.bodies.cargo().pos - game.view.players[0].body.pos;
        // Keep the entire old Rapier scene, landing and people. Resolve the
        // saved ID against a different survey, as a replacement pack does.
        let old = game.map.refuge;
        game.map.seed = 0;
        game.version = 11;
        let mut restored = Expedition::restore(&game.checkpoint()).unwrap();
        assert!(restored.map.refuge.dist(old) > 20.);
        let player = restored.view.players[0].body.pos;
        let item = restored.view.cargo.item.pos;
        assert!(flagship::aboard(0, player));
        assert!((item - player).dist(offset) < 0.01);
        assert_eq!(restored.view.cargo.grip, game.view.cargo.grip);
        assert!(!restored.view.won);
        let mut replay = Expedition::restore(&restored.checkpoint()).unwrap();
        for run in [&mut restored, &mut replay] {
            advance(run, HZ);
            if stowing {
                assert!(run.view.won);
                assert_eq!(run.view.cargo.grip, harbor::Grip::Secured);
            } else {
                assert_eq!(run.view.cargo.grip, harbor::Grip::Player(0));
                run.leave(0);
                assert_eq!(run.view.cargo.grip, harbor::Grip::Free);
                assert!(run.view.cargo.item.pos.dist(player) < harbor::REACH);
            }
        }
        assert_eq!(restored.hash(), replay.hash());
    }
}

#[test]
fn a_loose_tideglass_on_the_bank_stays_with_the_landing() {
    let mut game = Expedition::new(29);
    let q = game.map.refuge + p(0., 1.);
    game.bodies.recover_cargo(q);
    game.view.found = true;
    game.map.seed = 0;
    game.version = 11;
    let restored = Expedition::restore(&game.checkpoint()).unwrap();
    assert!(
        restored
            .view
            .cargo
            .item
            .pos
            .dist(restored.map.refuge + p(0., 1.))
            < 0.02
    );
    assert_eq!(restored.view.cargo.grip, harbor::Grip::Free);
    assert!(!restored.view.won);
}

#[test]
fn v8_stowing_still_requires_contact_and_a_secured_cargo_stays_fixed() {
    let mut game = holding_over_the_cradle();
    start_stowing(&mut game);
    game.version = 8;
    let mut lowered = Expedition::restore(&game.checkpoint()).unwrap();
    assert!(!lowered.view.won && lowered.view.players.iter().all(|pl| !pl.trophy));
    advance(&mut lowered, HZ);
    assert_eq!(lowered.view.cargo.grip, harbor::Grip::Secured);
    assert!(lowered.view.won && lowered.view.players[0].trophy && lowered.view.players[1].trophy);
    lowered.version = 8;
    let mut secured = Expedition::restore(&lowered.checkpoint()).unwrap();
    secured.join(2);
    advance(&mut secured, HZ);
    assert_eq!(secured.view.cargo.grip, harbor::Grip::Secured);
    assert_eq!(secured.view.cargo.item.pos, lowered.view.cargo.item.pos);
    assert!(secured.view.won && !secured.view.players[2].trophy);
}

#[test]
fn legacy_draw_uses_the_original_table_once_and_current_saves_never_alias() {
    let mut game = Expedition::new(0);
    game.join(0);
    game.version = 11;
    game.map.seed = 32;
    let upgraded = Expedition::restore(&game.checkpoint()).unwrap();
    assert_eq!(upgraded.map.seed, 0);
    assert_eq!(
        Expedition::restore(&upgraded.checkpoint())
            .unwrap()
            .map
            .seed,
        0
    );
    let absent = (0..=worlds::COUNT as u64)
        .find(|id| worlds::try_slot(*id).is_err())
        .unwrap();
    game.map.seed = absent;
    game.version = VERSION;
    assert!(Expedition::try_new(absent).is_err());
    assert!(Expedition::restore(&game.checkpoint()).is_err());
}
