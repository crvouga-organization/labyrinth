use scenario::Walk;
use sim::Expedition;
use wire::{Action, Input, MAX};

#[test]
fn solo_checkpoint() {
    for seed in [7, 42, 93, 0, u64::MAX] {
        let mut world = Expedition::new(seed);
        assert_eq!(world.map().seed, seed, "unexpected fallback");
        assert_eq!((world.view().tick, world.view().clock), (0, 0));
        assert!(world.view().players.iter().all(|p| !p.online && !p.trophy));
        world.join(0);
        let mut walk = Walk::route(world.map(), false);
        let mut other = None;
        for t in 0..2000 {
            let input = walk.next(world.view(), 0);
            if t == 320 {
                other = Some(Expedition::restore(&world.checkpoint()).unwrap())
            }
            let cmds = [Some(input), None, None, None];
            world.step(cmds);
            if let Some(w) = &mut other {
                w.step(cmds);
                assert_eq!(
                    bincode::serialize(world.view()).unwrap(),
                    bincode::serialize(w.view()).unwrap(),
                    "seed {seed} tick {t}"
                );
            }
            if walk.done() {
                break;
            }
        }
        let v = world.view();
        assert!(
            walk.done()
                && v.latched
                && v.won
                && v.players[0].body.pos.len() < 0.2
                && v.clock < wire::DUSK,
            "seed {seed} step {} at {:?}, barrel {:?} plate {:?} gate {}, latch {} won {}",
            walk.index,
            v.players[0].body,
            v.barrel,
            world.map().plate,
            v.gate,
            v.latched,
            v.won
        );
        assert_eq!(world.hash(), other.unwrap().hash());
        if seed == 7 {
            let mut commands = [None; MAX];
            commands[0] = Some(Input {
                seq: v.players[0].ack + 1,
                action: Action::New,
                ..Default::default()
            });
            world.step(commands);
            assert_eq!(world.map().seed, wire::stream(seed, 99));
            let next = world.view();
            assert_eq!((next.run, next.tick, next.clock), (1, 0, 0));
            assert!(next.players[0].online && next.players[0].trophy);
            assert!(!next.won && !next.latched && next.holder.is_none());
        }
    }
}

#[test]
fn difficult_seeds_keep_the_requested_layout() {
    // Longest bend, narrowest yard, both bend directions and both plate sides.
    for seed in [2, 158, 143, 255, 656] {
        assert_eq!(
            Expedition::new(seed).map().seed,
            seed,
            "unexpected fallback"
        );
    }
}

#[test]
#[ignore = "full physics sweep: cargo test --locked -p sim layout_sweep -- --ignored"]
fn layout_sweep() {
    let rules = domain::Rules::load();
    let mut seen = std::collections::BTreeSet::new();
    let mut rejected = vec![];
    for seed in 0..1024 {
        let m = domain::layout(seed, rules);
        if seen.insert([m.bend, m.side, m.width, m.plate.z].map(f32::to_bits)) {
            // Generation itself runs the full solo walk. Check it didn't substitute seed 7.
            if Expedition::new(seed).map().seed != seed {
                rejected.push(seed);
            }
        }
    }
    assert_eq!(seen.len(), 6 * 2 * 4 * 3);
    assert!(rejected.is_empty(), "{rejected:?}");
}

#[test]
fn capture_clock_does_not_advance_the_world() {
    let mut world = Expedition::fixture_at_clock(7, wire::DUSK - 1);
    assert_eq!((world.view().tick, world.view().clock), (0, wire::DUSK - 1));
    world.join(0);
    world.step([None; MAX]);
    assert_eq!((world.view().tick, world.view().clock), (1, wire::DUSK));
}
