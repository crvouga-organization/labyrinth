//! Reach the back of the labyrinth on foot without entering its galleries.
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
fn round_the_east_flank_and_resume_across_unloaded_tiles() {
    let mut game = Expedition::new(7);
    game.join(0);
    let map = game.map();
    let wall = map
        .blocks
        .iter()
        .map(|b| b.center + b.half)
        .fold(P::default(), |a, b| p(a.x.max(b.x), a.z.max(b.z)));
    let front = p(0., 4.);
    let behind = p(0., wall.z + 5.);
    let bend = (9..=32)
        .map(|offset| wall.x + offset as f32)
        .find(|&x| {
            let a = p(x, front.z);
            let b = p(x, behind.z);
            clear(map.seed, front, a) && clear(map.seed, a, b) && clear(map.seed, b, behind)
        })
        .expect("no clear lane around the east flank");
    let flank = p(bend, wall.z * 0.5);
    assert!(flank.x - behind.x > 2. * region::SIZE);
    for q in map.route().into_iter().take_while(|q| q.z < 0.) {
        walk(&mut game, q, None);
    }
    walk(&mut game, front, None);
    walk(&mut game, p(bend, front.z), None);
    walk(&mut game, flank, None);
    let mut resumed = Expedition::restore(&game.checkpoint()).unwrap();
    // Passing behind the centre unloads the eastern tiles. Double back
    // along the rear to force both worlds to recreate their colliders.
    let corner = p(bend, behind.z);
    for target in [corner, behind, corner, flank] {
        walk(&mut game, target, Some(&mut resumed));
        assert_eq!(game.hash(), resumed.hash(), "diverged at {target:?}");
    }
    println!(
        "Reached {flank:?}, walked to {behind:?} and back in {} total ticks",
        game.view().tick
    );
}
