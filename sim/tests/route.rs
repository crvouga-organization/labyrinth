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
        // Both the next layout after seed 93 and its retry lose the load too early.
        if seed == 93 {
            let mut commands = [None; MAX];
            commands[0] = Some(Input {
                seq: v.players[0].ack + 1,
                action: Action::New,
                ..Default::default()
            });
            world.step(commands);
            assert_eq!(world.map().seed, 7);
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
fn early_gate_closure_triggers_retry_then_verified_fallback() {
    // On 10 the retry works. On 33 the weight slips again on the retry.
    assert_eq!(Expedition::new(10).map().seed, wire::stream(10, 48));
    let fallback = Expedition::new(33);
    assert_eq!(fallback.map().seed, 7);
    assert_eq!(fallback.hash(), Expedition::new(7).hash());
}

#[test]
#[ignore = "cargo test --locked -p sim layout_sweep -- --ignored --nocapture"]
fn layout_sweep() {
    let rules = domain::Rules::load();
    let mut seen = std::collections::BTreeSet::new();
    let mut retries = vec![];
    let mut fallbacks = vec![];
    for seed in 0..1024 {
        let m = domain::layout(seed, rules);
        if !seen.insert([m.bend, m.side, m.width, m.plate.z].map(f32::to_bits)) {
            continue;
        }
        // Generation itself performs the full solo walk for each attempted layout.
        let accepted = Expedition::new(seed).map().seed;
        if accepted == seed {
            continue;
        }
        if accepted == 7 {
            fallbacks.push(seed);
        } else {
            assert_eq!(accepted, wire::stream(seed, 48), "seed {seed}");
            retries.push(seed);
        }
    }
    println!(
        "{} layouts, retry successes {retries:?}, fallbacks {fallbacks:?}",
        seen.len()
    );
    assert_eq!(seen.len(), 6 * 2 * 4 * 3);
    // Guard against losing layout variety if a new pack disrupts the route.
    assert!(
        retries.len() + fallbacks.len() <= 20 && fallbacks.len() <= 3,
        "retries {retries:?}, fallbacks {fallbacks:?}"
    );
}

#[test]
fn capture_clock_does_not_advance_the_world() {
    let mut world = Expedition::fixture_at_clock(7, wire::DUSK - 1);
    assert_eq!((world.view().tick, world.view().clock), (0, wire::DUSK - 1));
    world.join(0);
    world.step([None; MAX]);
    assert_eq!((world.view().tick, world.view().clock), (1, wire::DUSK));
}
