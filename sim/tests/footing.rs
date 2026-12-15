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
        assert!(
            (a.y - surface).abs() < 0.30,
            "seed {seed} tick {tick} surface {surface} body {a:?}"
        );
    }
    let progress = (game.view().players[0].body.pos - origin).dot(axis);
    assert!(
        progress > 13.0,
        "seed {seed} origin {origin:?} axis {axis:?} only traveled {progress}m"
    );
    assert_eq!(resumed.unwrap().hash(), game.hash());
}

// Use crossing points in open pasture on the installed survey. A seam on
// one island can run through a coastal cliff, wall or boat on the next.
fn crossing(seed: u64) -> P {
    let focus = wire::haven::site(seed).plain;
    let mut candidates: Vec<_> = wire::grove::Z
        .flat_map(|z| wire::grove::X.map(move |x| region::corner((x, z))))
        .collect();
    candidates.sort_by(|a, b| a.dist(focus).total_cmp(&b.dist(focus)));
    candidates
        .into_iter()
        .find(|&q| {
            if wire::haven::site(seed).plain(q) < 0.55 {
                return false;
            }
            if wire::regrowth::all(seed).iter().any(|r| {
                (r.model == wire::regrowth::TREE || r.model >= wire::regrowth::ROCK)
                    && r.pos.dist(q) < 13. + r.scale * 1.3
            }) {
                return false;
            }
            let (x, z) = region::key(q);
            for u in [x - 1, x] {
                for v in [z - 1, z] {
                    if region::trees(seed, (u, v))
                        .iter()
                        .any(|tree| tree.pos.dist(q) < 12.)
                    {
                        return false;
                    }
                }
            }
            for dir in [p(1., 0.), p(0., 1.)] {
                let mut prev = None;
                for i in -22..=22 {
                    let b = q + dir * (i as f32 * 0.5);
                    let y = region::height(seed, b.x, b.z);
                    if y < wire::harbor::SEA + 0.4
                        || prev.is_some_and(|h: f32| (y - h).abs() > 0.19)
                        || wire::inlet::water(seed, b).is_some()
                        || wire::valley::works(seed, b)
                        || region::site(seed, b.x, b.z)
                    {
                        return false;
                    }
                    prev = Some(y);
                }
            }
            true
        })
        .expect("no seam crossed by open pasture")
}

#[test]
fn tile_boundaries_support_travel_along_and_across_the_seam() {
    let ids = wire::worlds::installed();
    for seed in [ids[0], ids[ids.len() / 2], ids[ids.len() - 1]] {
        let q = crossing(seed);
        for offset in [-0.000061, -f32::EPSILON, 0., f32::EPSILON, 0.000061] {
            for axis in [p(1., 0.), p(0., 1.), p(-1., 0.), p(0., -1.)] {
                let side = p(-axis.z, axis.x);
                follow(seed, q - axis * 9. + side * offset, axis);
            }
        }
    }
}
