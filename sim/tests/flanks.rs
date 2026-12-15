//! Test streaming directly in the open country. Solid buttresses stop
//! travellers, but the visible ground around their ends is open.
use sim::Expedition;
use wire::{HZ, Input, P, p, region};

// Pick a lane between the actual trunks, including trees rooted in the
// neighbouring tile. All three legs around the wall follow a compass axis.
fn clear(seed: u64, a: P, b: P) -> bool {
    let lo = p(a.x.min(b.x), a.z.min(b.z));
    let hi = p(a.x.max(b.x), a.z.max(b.z));
    let (x0, z0) = region::key(lo - p(2., 2.));
    let (x1, z1) = region::key(hi + p(2., 2.));
    (x0..=x1).all(|x| {
        (z0..=z1).all(|z| {
            region::trees(seed, (x, z)).iter().all(|tree| {
                let q = tree.pos;
                let closest = p(q.x.clamp(lo.x, hi.x), q.z.clamp(lo.z, hi.z));
                q.dist(closest) > tree.radius() + 0.6
            })
        })
    })
}

fn walk(game: &mut Expedition, target: P, mut replay: Option<&mut Expedition>) {
    let start = game.view().players[0].body.pos;
    for _ in 0..HZ * (2 + start.dist(target).ceil() as u32) {
        let player = game.view().players[0];
        let delta = target - player.body.pos;
        if delta.len() < 0.14 {
            let floor = region::height(game.map().seed, target.x, target.z);
            assert!(
                (player.body.y - floor).abs() < 0.4,
                "lost footing at {target:?}"
            );
            return;
        }
        let cmd = Input {
            seq: player.ack + 1,
            walk: delta.unit(),
            yaw: delta.yaw(),
            ..Input::default()
        };
        let commands = [Some(cmd), None, None, None];
        game.step(commands);
        if let Some(other) = replay.as_deref_mut() {
            other.step(commands);
        }
    }
    panic!(
        "blocked on the way to {target:?} at {:?}",
        game.view().players[0].body
    );
}

#[test]
fn east_flank_stops_at_stone_and_resumes_across_unloaded_tiles() {
    let front = p(0., 4.);
    let mut game = Expedition::fixture_at(7, 0, front, 0.);
    game.join(0);
    let map = game.map();
    let wall = map
        .blocks
        .iter()
        .map(|b| b.center + b.half)
        .fold(P::default(), |a, b| p(a.x.max(b.x), a.z.max(b.z)));
    let flank = (9..=32)
        .map(|offset| p(wall.x + offset as f32, front.z))
        .find(|&q| clear(map.seed, front, q))
        .expect("lane along north wall");
    walk(&mut game, flank, None);
    let block = game.map().blocks.iter()
        .filter(|b| b.center.x - b.half.x > 0. && b.center.z - b.half.z > front.z)
        .min_by(|a,b| (a.center.z-a.half.z).total_cmp(&(b.center.z-b.half.z)))
        .unwrap();
    let sill = block.center.z - block.half.z;
    let facing = p(block.center.x, front.z);
    walk(&mut game, facing, None);
    let mut resumed = Expedition::restore(&game.checkpoint()).unwrap();
    for _ in 0..HZ * 2 {
        let input = Input {
            seq: game.view().players[0].ack + 1,
            walk: p(0., 1.),
            ..Input::default()
        };
        for w in [&mut game, &mut resumed] {
            w.step([Some(input), None, None, None]);
            let q = w.view().players[0].body.pos;
            assert!(
                q.z < sill && !w.view().won,
                "walked through stone at {q:?}"
            );
        }
    }
    // Return across five unloaded tiles then revisit the same solid.
    for q in [facing, flank, front, flank] {
        walk(&mut game, q, Some(&mut resumed));
        assert_eq!(game.hash(), resumed.hash(), "diverged at {q:?}");
    }
}
