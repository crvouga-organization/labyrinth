//! Public-input voyages. No world callbacks or prize-placement exceptions.
use scenario::Walk;
use sim::Expedition;
use wire::*;

#[test]
fn dusk_restore_and_late_arrival_observe_the_same_stalled_slab() {
    let gap = valley::gates(7)[0];
    let mut game = Expedition::fixture_at(7, wire::NIGHT - 1, gap.center, 0.);
    game.join(0);
    for _ in 0..2 * HZ {
        game.step([None; MAX]);
    }
    assert!((0.1..4.9).contains(&game.view().doors[0]));
    let mut resumed = Expedition::restore(&game.checkpoint()).unwrap();
    for world in [&mut game, &mut resumed] {
        world.join(1);
        for _ in 0..9 * HZ {
            world.step([None; MAX]);
        }
        let lifts = world.view().doors;
        assert!((1.6..1.9).contains(&lifts[0]), "{lifts:?}");
        world.leave(0);
        for _ in 0..4 * HZ {
            world.step([None; MAX]);
        }
        assert!(world.view().doors[0] < 0.02);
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

fn voyage(seed: u64, num: usize) {
    let mut w = Expedition::new(seed);
    let mut walks = vec![Walk::route(w.map(), false)];
    w.join(0);
    for i in 1..num {
        w.join(i);
        walks.push(Walk::escort(w.map(), i));
    }
    let mut reached = [false; MAX];
    let mut checkpoint = None;
    let mut lifted = false;
    for _ in 0..scenario::VOYAGE_TICKS {
        let v = w.view();
        let input = std::array::from_fn(|i| walks.get_mut(i).map(|walk| walk.next(v, i)));
        w.step(input);
        let v = w.view();
        for (p, r) in v.players.iter().zip(&mut reached) {
            *r |= p.body.pos.z > 26.5;
        }
        if v.found && !lifted {
            assert!(!v.won && v.players.iter().all(|p| !p.trophy));
            assert_eq!(v.cargo.grip, harbor::Grip::Player(0));
            assert!(
                v.cargo.item.pos.dist(w.map().prize) < 0.28,
                "cargo moved more than one servo step at pickup: {:?}",
                v.cargo.item
            );
            lifted = true;
        }
        if lifted && !v.won && checkpoint.is_none() && v.players[0].body.pos.z < -151. {
            assert!(v.cargo.grip.held_by(0));
            checkpoint = Some(Expedition::restore(&w.checkpoint()).unwrap());
        } else if let Some(saved) = &mut checkpoint {
            saved.step(input);
        }
        if walks.iter().all(Walk::done) {
            break;
        }
    }
    let v = w.view();
    println!(
        "seed {seed} players {num} tick {} grips {:?} positions {:?} steps {:?}",
        v.tick,
        v.cargo,
        v.players.map(|p| p.body.pos),
        walks.iter().map(|w| w.index).collect::<Vec<_>>()
    );
    assert!(lifted && v.won && v.latched && !v.wipe);
    assert_eq!(v.cargo.grip, harbor::Grip::Secured);
    assert!(v.cargo.item.pos.dist(harbor::cradle(seed, v.tick)) < 0.14);
    assert_eq!(checkpoint.unwrap().hash(), w.hash());
    for (i, pl) in v.players.iter().enumerate() {
        assert_eq!(pl.trophy, i < num);
        if i < num {
            assert!(
                reached[i] && harbor::aboard(pl.body.pos, harbor::berth(seed)) && walks[i].done(),
                "crew {i} did not complete the voyage"
            );
        }
    }
    let saved = Expedition::restore(&w.checkpoint()).unwrap();
    let mut w = saved;
    let secured = w.view().cargo.item.pos;
    for _ in 0..HZ {
        let inputs = std::array::from_fn(|i| {
            Some(Input {
                seq: w.view().players[i].ack + 1,
                action: Action::Use,
                ..Default::default()
            })
        });
        w.step(inputs);
        assert_eq!(w.view().cargo.item.pos, secured);
        assert_eq!(w.view().run, 0);
        assert!(w.view().won);
    }
    let seq = w.view().players[0].ack + 1;
    w.step([
        Some(Input {
            seq,
            action: Action::New,
            ..Default::default()
        }),
        None,
        None,
        None,
    ]);
    assert_eq!(w.view().run, 1);
    assert!(w.view().players[..num].iter().all(|pl| pl.trophy));
    assert_eq!(w.view().cargo.item.pos, w.map().prize);
    assert!(!w.view().won && !w.view().found);
}

#[test]
fn all_four_travel_to_the_counterweight_and_return_to_the_cutter() {
    voyage(7, 4);
}
#[test]
#[ignore = "run python3 tools/verify.py --sweep to exercise each compiled page"]
fn both_directions_with_real_cargo_on_every_page() {
    for &seed in wire::worlds::installed() {
        voyage(seed, 1);
    }
}
