//! Test both faces of each generated seam. Only the initial conditions are
//! placed. Movement, grip, cargo, checkpoint and revisit use normal inputs.
use super::*;
use wire::valley::wicket::{Wicket, sites};

fn walk(game: &mut Expedition, direction: P, facing: P) {
    let input = Input {
        seq: game.view.players[0].ack + 1,
        walk: direction,
        yaw: facing.yaw(),
        ..Default::default()
    };
    game.step([Some(input), None, None, None]);
}

fn exercise(seed: u64, slot: usize, door: Wicket, leaf: usize) -> f32 {
    let n = door.outward;
    let line = door.center + (door.hinge(leaf) - door.center) * 0.4;
    let distance = |q: P| (q - line).dot(n);
    let trace = || format!("seed {seed} seam {slot} leaf {leaf} {door:?}");

    // The same walker is faster without the treasure. A reverse shove must
    // meet a real stop, and must not unlatch the opposite leaf.
    let mut closed = Expedition::new(seed);
    put(&mut closed, 0, line + n * 2.4);
    for _ in 0..2 * HZ {
        walk(&mut closed, n * -1., n * -1.);
        let d = distance(closed.view.players[0].body.pos);
        assert!(d > 0.22, "{} reverse crossing at {d}", trace());
    }
    let stopped = distance(closed.view.players[0].body.pos);
    assert!(
        (0.22..0.5).contains(&stopped),
        "{} stopped {stopped}",
        trace()
    );
    assert!(
        closed.view.wickets[slot].iter().all(|&a| a < 0.05),
        "{}",
        trace()
    );

    let mut game = Expedition::new(seed);
    let start = line - n * 2.4;
    let item = start + n * harbor::HANDS;
    game.bodies.recover_cargo(item);
    game.view.cargo.item = game.bodies.cargo();
    put(&mut game, 0, start);
    act(&mut game, 0, Action::Use, item);
    wait(&mut game, HZ / 2);
    assert_eq!(game.view.cargo.grip, Grip::Player(0), "{}", trace());
    let mut peak = 0_f32;
    let mut restored = false;
    for side in [1., -1., 1.] {
        let goal = line + n * (side * 2.4);
        for _ in 0..3 * HZ {
            let a = game.view.players[0].body;
            if distance(a.pos) * side > 2.25 {
                break;
            }
            let motion = (goal - a.pos).unit();
            walk(&mut game, motion, n);
            let angle = game.view.wickets[slot][leaf];
            peak = peak.max(angle);
            assert_eq!(
                game.view.cargo.grip,
                Grip::Player(0),
                "{} angle {angle}",
                trace()
            );
            if !restored && (0.15..1.40).contains(&angle) {
                let mut copy = Expedition::restore(&game.checkpoint()).unwrap();
                assert_eq!(copy.view.wickets, game.view.wickets);
                // The hinge must retain contact impulses and momentum too.
                walk(&mut copy, motion, n);
                walk(&mut game, motion, n);
                assert_eq!(copy.hash(), game.hash(), "{}", trace());
                game = copy;
                restored = true;
            }
        }
        let d = distance(game.view.players[0].body.pos) * side;
        let cargo = distance(game.view.cargo.item.pos) * side;
        assert!(
            d > 2.25 && cargo > 1.,
            "{} direction {side} player {d} treasure {cargo} angles {:?}",
            trace(),
            game.view.wickets[slot]
        );
        wait(&mut game, 2 * HZ);
        assert_eq!(game.view.cargo.grip, Grip::Player(0), "{}", trace());
    }
    assert!(restored && peak > 0.9, "{} peak {peak}", trace());
    peak
}

fn each_leaf(seed: u64) -> f32 {
    sites(seed)
        .iter()
        .enumerate()
        .flat_map(|(slot, &site)| [0, 1].map(|i| exercise(seed, slot, site, i)))
        .fold(f32::INFINITY, f32::min)
}

#[test]
fn a_loaded_walker_opens_each_leaf_only_from_above_and_can_retrace() {
    let min = each_leaf(7);
    eprintln!("smallest loaded swing {:.1}°", min.to_degrees());
}

#[test]
#[ignore = "extended physical traversal across all compiled pages"]
fn wicket_sweep() {
    let minimum = wire::worlds::installed()
        .iter()
        .copied()
        .map(each_leaf)
        .fold(f32::INFINITY, f32::min);
    eprintln!("smallest loaded swing {:.1}°", minimum.to_degrees());
}
