//! Compare resolved feet to the shared survey at grid edges in both axes.
use sim::Expedition;
use wire::{Input, P, p, region};

fn follow(seed: u64, origin: P, axis: P) {
    let mut game = Expedition::fixture_at(seed, 0, origin, axis.yaw());
    game.join(0);
    let mut resumed = None;
    for tick in 0..140 {
        let a = game.view().players[0];
        let input = Some(Input {
            seq: a.ack + 1,
            yaw: axis.yaw(),
            walk: axis,
            ..Default::default()
        });
        if tick == 55 {
            resumed = Some(Expedition::restore(&game.checkpoint()).unwrap());
        }
        let controls = [input, None, None, None];
        game.step(controls);
        if let Some(other) = &mut resumed {
            other.step(controls);
        }
        let a = game.view().players[0].body;
        let surface = region::height(seed, a.pos.x, a.pos.z);
        assert!((a.y - surface).abs() < 0.30, "seed {seed} tick {tick} surface {surface} body {a:?}");
    }
    let progress = (game.view().players[0].body.pos - origin).dot(axis);
    assert!(progress > 13.0, "seed {seed} origin {origin:?} axis {axis:?} only traveled {progress}m");
    assert_eq!(resumed.unwrap().hash(), game.hash());
}

#[test]
fn tile_boundaries_support_travel_along_and_across_the_seam() {
    for seed in [7, wire::stream(7, 1701), wire::stream(7, 1702)] {
        for offset in [-0.000061, -f32::EPSILON, 0., f32::EPSILON, 0.000061] {
            follow(seed, p(offset, -289.), p(0., 1.));
            follow(seed, p(offset, -271.), p(0., -1.));
            if offset == 0. || offset.abs() > 0.00003 {
                follow(seed, p(-9., -256. + offset), p(1., 0.));
                follow(seed, p(9., -256. + offset), p(-1., 0.));
            }
        }
    }
}
