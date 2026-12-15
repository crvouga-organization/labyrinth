use scenario::Walk;
use sim::Expedition;
use wire::MAX;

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
        for t in 0..scenario::VOYAGE_TICKS {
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
                && v.found
                && v.won
                && v.cargo.grip == wire::harbor::Grip::Secured
                && v.players[0].trophy
                && v.cargo.item.pos.dist(wire::harbor::cradle(seed, v.tick)) < 0.14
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
    }
}

#[test]
fn difficult_seeds_keep_the_requested_layout() {
    // Longest bend, narrowest yard, both bend directions and both plate sides.
    for seed in [2, 10, 33, 158, 143, 255, 656] {
        assert_eq!(
            Expedition::new(seed).map().seed,
            seed,
            "unexpected fallback"
        );
    }
}

#[test]
#[ignore = "cargo test --locked -p sim layout_sweep -- --ignored --nocapture"]
fn layout_sweep() {
    let rules = domain::Rules::load();
    let mut seen = std::collections::BTreeSet::new();
    for seed in 0..1024 {
        let m = domain::layout(seed, rules);
        if !seen.insert([m.bend, m.side, m.width, m.plate.z].map(f32::to_bits)) {
            continue;
        }
        let mut world = Expedition::new(seed);
        world.join(0);
        let mut walk = Walk::route(world.map(), false);
        for _ in 0..scenario::VOYAGE_TICKS {
            let input = walk.next(world.view(), 0);
            world.step([Some(input), None, None, None]);
            if walk.done() {
                break;
            }
        }
        assert!(
            walk.done() && world.view().found && world.view().won,
            "round trip seed {seed}"
        );
    }
    assert_eq!(seen.len(), 6 * 2 * 4 * 3);
}

#[test]
fn capture_clock_does_not_advance_the_world() {
    let mut world = Expedition::fixture_at_clock(7, wire::DUSK - 1);
    assert_eq!((world.view().tick, world.view().clock), (0, wire::DUSK - 1));
    world.join(0);
    world.step([None; MAX]);
    assert_eq!((world.view().tick, world.view().clock), (1, wire::DUSK));
}
