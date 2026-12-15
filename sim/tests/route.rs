use scenario::Walk;
use sim::Expedition;
use wire::MAX;

#[test]
fn solo_checkpoint() {
    let ids = wire::worlds::installed();
    for i in 0..5 {
        let seed = ids[i * (ids.len() - 1) / 4];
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
    for &seed in wire::worlds::installed() {
        assert_eq!(
            Expedition::try_new(seed).unwrap().map().seed,
            seed,
            "unexpected fallback"
        );
    }
    let absent = (0..=wire::worlds::COUNT as u64)
        .find(|s| wire::worlds::try_slot(*s).is_err())
        .unwrap();
    assert!(Expedition::try_new(absent).is_err());
}

#[test]
#[ignore = "cargo test --locked -p sim layout_sweep -- --ignored --nocapture"]
fn layout_sweep() {
    // Similar-looking heart courts still belong to different islands.
    // Exercise their shore, lock and loaded return separately.
    for &seed in wire::worlds::installed() {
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
}

#[test]
fn capture_clock_does_not_advance_the_world() {
    let mut world = Expedition::fixture_at_clock(7, wire::DUSK - 1);
    assert_eq!((world.view().tick, world.view().clock), (0, wire::DUSK - 1));
    world.join(0);
    world.step([None; MAX]);
    assert_eq!((world.view().tick, world.view().clock), (1, wire::DUSK));
}
