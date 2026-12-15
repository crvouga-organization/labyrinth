use scenario::Walk;
use sim::Expedition;
#[test]
fn solo_checkpoint() {
    for seed in [7, 42, 93, 0, u64::MAX] {
        let mut world = Expedition::new(seed);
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
    }
}
