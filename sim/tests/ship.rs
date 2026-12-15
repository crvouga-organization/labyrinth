//! Room persistence, exercised through public controls and checkpoints.
//! Each voyage has one winning edge. Tests never move the prize by hand.
use scenario::Walk;
use sim::Expedition;
use wire::{Action, HZ, Input, MAX, commerce, flagship, harbor, stock, voyage, worlds};

fn press(world: &mut Expedition, action: Action) -> Input {
    let player = world.view().players[0];
    let input = Input {
        seq: player.ack + 1,
        yaw: player.body.yaw,
        action,
        ..Default::default()
    };
    world.step([Some(input), None, None, None]);
    input
}

fn reload(world: &mut Expedition) {
    let saved = world.checkpoint();
    *world = Expedition::restore(&saved).unwrap();
    assert_eq!(world.hash(), blake3::hash(&saved).to_hex().to_string());
}

#[test]
fn two_landfalls_keep_the_same_hold_and_only_the_schooner_can_bank() {
    let origin = wire::chart::active().unwrap().map_or(7, |chart| chart.seed);
    let mut world = Expedition::new(origin);
    world.join(0);
    let mut loot = vec![];
    for leg in 0..2 {
        let seed = world.map().seed;
        assert_eq!(world.view().run, leg);
        assert!(flagship::aboard(seed, world.view().players[0].body.pos));
        assert!(world.view().crossing.ship());
        assert!(!world.view().found && !world.view().won && !world.view().crossing.open());
        assert_eq!(world.view().hold.recent().collect::<Vec<_>>(), loot);
        let mut walk = Walk::route(world.map(), false);
        let mut moments = [0; 5];
        // Daylight is needed at the outer opening. The mainland road and
        // launch remain usable after dusk. Require an uninterrupted exit
        // before closure and the actual homecoming before the next dawn.
        let gate = wire::valley::gates(seed)[0];
        let mut passed = None;
        for _ in 0..wire::DAY {
            let input = walk.next(world.view(), 0);
            world.step([Some(input), None, None, None]);
            let v = world.view();
            let passage = v.crossing;
            if passed.is_none() && v.found && v.cargo.grip.held_by(0) {
                let (along, across) = gate.offset(v.players[0].body.pos);
                if along.abs() < 0.4 && across < gate.half_width {
                    passed = Some(v.tick);
                }
            }
            if v.tick == u64::from(wire::DUSK) {
                println!(
                    "island {seed} dusk at {:?}, loaded gate {passed:?}, next {}",
                    v.players[0].body.pos,
                    walk.pending()
                );
            }
            let phase =
                if passage.moving() && !passage.sailing_home() && passage.station() >= HZ as u64 {
                    Some(0)
                } else if passage.shore() && passage.lid > 1 && !passage.open() {
                    Some(1)
                } else if passage.sailing_home() && passage.station() < harbor::ARRIVAL - HZ as u64
                {
                    Some(2)
                } else if matches!(v.cargo.grip, harbor::Grip::Stowing(0)) {
                    Some(3)
                } else if v.won {
                    Some(4)
                } else {
                    None
                };
            if !v.won {
                assert_eq!(v.hold.count(), leg);
            }
            if let Some(i) = phase
                && moments[i] == 0
            {
                moments[i] = v.tick;
                if i == 2 {
                    assert!(v.found && v.cargo.grip.held_by(0) && !v.won);
                    assert!(harbor::aboard(v.players[0].body.pos, passage.boat(seed)));
                    assert!(!flagship::aboard(seed, v.players[0].body.pos));
                }
                reload(&mut world);
            }
            if world.view().won {
                break;
            }
        }
        assert!(
            moments.windows(2).all(|q| q[0] > 0 && q[1] > q[0]),
            "{seed} {moments:?} {:?} at {:?} with {:?}",
            walk.pending(),
            world.view().players[0].body,
            world.view().lock
        );
        assert!(
            passed.is_some_and(|t| t < u64::from(wire::NIGHT)),
            "island {seed}, gate {passed:?}"
        );
        assert!(world.view().cargo.item.pos.dist(flagship::cradle(seed)) < 0.14);
        loot.push(seed);
        for _ in 0..HZ {
            let input = press(&mut world, Action::Use);
            world.step([Some(input), None, None, None]);
            assert_eq!(world.view().hold.count(), leg + 1);
        }
        world.leave(0);
        reload(&mut world);
        world.join(0);
        assert!(world.view().players[0].trophy);
        assert_eq!(world.view().hold.recent().collect::<Vec<_>>(), loot);
        println!(
            "voyage {leg} island {seed} outward/lid/return/stowing/banked {moments:?} hold {loot:?}"
        );
        if leg == 0 {
            let input = press(&mut world, Action::New);
            reload(&mut world);
            world.step([Some(input), None, None, None]);
            assert_ne!(world.map().seed, seed);
        }
    }
}

#[test]
fn provision_purchase_is_local_finite_and_replay_safe() {
    let mut channels = [0; 3];
    let mut abandoned = 0;
    for &seed in worlds::installed() {
        let port = commerce::site(seed);
        let mut world =
            Expedition::fixture_at(seed, 0, port.stand, (port.point - port.stand).yaw());
        world.join(0);
        let before = world.view().crossing;
        assert!(
            world.view().offer(world.map(), 0).is_some(),
            "trader unreachable on {seed}"
        );
        let input = press(&mut world, Action::Use);
        let bought = world.view().crossing;
        assert_eq!(bought.stores + 1, before.stores);
        assert_eq!(bought.purse[0] + port.price, before.purse[0]);
        assert_eq!(bought.provisions[0], voyage::MEAL);
        assert_eq!(bought.provisions[1..], [0; MAX - 1]);
        reload(&mut world);
        world.step([Some(input), None, None, None]);
        press(&mut world, Action::Use);
        assert_eq!(world.view().crossing, bought);
        let staffed = world.residents().iter().filter(|r| r.body.alive).count();
        let livestock = world
            .sheep()
            .iter()
            .filter(|s| s.pose != stock::Pose::Absent)
            .count();
        if port.abandoned {
            abandoned += 1;
            assert_eq!((staffed, livestock), (0, 0));
        } else {
            assert_eq!((staffed, livestock), (wire::RESIDENTS, stock::COUNT));
        }
        channels[port.channel as usize] += 1;
    }
    println!("counters {channels:?}, abandoned {abandoned}");
    assert!(channels.iter().all(|&n| n > 0));
    assert!(abandoned > 0);
}
