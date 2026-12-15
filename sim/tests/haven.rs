//! Audit the shared collision survey, then drive a real player to a forest
//! interior. The grid and waypoints only exist in this test.
use sim::{Expedition, Rules};
use wire::{HZ, Input, Layout, Life, P, inlet, haven, p, region, valley};

// Two-metre terrain vertices, from the dry quay to the north headland. Leave
// an impassable rim so a horizontal step cannot wrap to the next row.
const W: usize = 337;
const H: usize = 193;
const SW: P = p(-336., -362.);
fn point(i: usize) -> P {
    SW + p((i % W) as f32, (i / W) as f32) * 2.
}
fn nearest(q: P) -> usize {
    let d = (q - SW) * 0.5;
    d.z.round() as usize * W + d.x.round() as usize
}

fn survey(map: &Layout) -> Vec<P> {
    let seed = map.seed;
    let land = haven::site(seed);
    let mut ground = vec![f32::INFINITY; W * H];
    for row in 1..H - 1 {
        for col in 1..W - 1 {
            let i = row * W + col;
            let q = point(i);
            if valley::walls(seed).iter().any(|b| b.contains(q, 0.6))
                || map.blocks.iter().any(|b| b.contains(q, 0.6))
            {
                continue;
            }
            ground[i] = region::height(seed, q.x, q.z);
            assert!(ground[i].is_finite(), "seed {seed} at {q:?}");
        }
    }

    // Reserve the trunk, walker and steering margin. For a trunk between
    // two vertices the nearer endpoint is at most 1 m along the edge.
    let mut trees = 0;
    let (west, south) = region::key(SW);
    let ne = point(W * H - 1);
    let (east, north) = region::key(ne);
    for x in west..=east {
        for z in south..=north {
            for tree in region::trees(seed, (x, z)) {
                let q = tree.pos;
                if q.x < SW.x || q.z < SW.z || q.x > ne.x || q.z > ne.z {
                    continue;
                }
                assert!(
                    !land.field(q) && land.plain(q) < 0.8,
                    "seed {seed} at {q:?}"
                );
                trees += usize::from(land.forest(q) > 0.8);
                let cell = nearest(q);
                let clearance = (tree.radius() + 0.5).hypot(1.);
                for row in (cell / W).saturating_sub(1)..=(cell / W + 1).min(H - 1) {
                    for col in (cell % W).saturating_sub(1)..=(cell % W + 1).min(W - 1) {
                        let i = row * W + col;
                        if q.dist(point(i)) < clearance {
                            ground[i] = f32::INFINITY;
                        }
                    }
                }
            }
        }
    }
    assert!(trees >= 250, "seed {seed} has just {trees} interior trunks");

    // Four neighbours follow actual triangle edges in the countryside.
    // Check the finer town mesh each half metre, including its bridge rails.
    let home = nearest(inlet::site(seed).landing);
    let mut from = vec![usize::MAX; W * H];
    let mut queue = vec![home];
    from[home] = home;
    let mut head = 0;
    let mut centre = home;
    let mut area = [0; 4];
    while head < queue.len() {
        let i = queue[head];
        head += 1;
        let q = point(i);
        let flooded = q.dist(land.pond) < land.radius - 4.;
        if flooded {
            assert!(
                (0.0..0.8).contains(&(land.water_y - ground[i])),
                "seed {seed} at {q:?}"
            );
        }
        // Each reachable vertex represents a two-metre square. Keep the
        // farm's inclusive fence line from adding a ring of half-squares.
        let plot = q - land.farm;
        let inside = [
            land.forest(q) > 0.8,
            land.plain(q) > 0.8,
            land.field(q)
                && plot.x.abs() < haven::FIELD_HALF.x
                && plot.z.abs() < haven::FIELD_HALF.z,
            flooded,
        ];
        for (m2, yes) in area.iter_mut().zip(inside) {
            if yes {
                *m2 += 4;
            }
        }
        if q.dist(land.forest) < point(centre).dist(land.forest) {
            centre = i;
        }
        for j in [i - W, i + W, i - 1, i + 1] {
            if from[j] != usize::MAX || !ground[j].is_finite() || (ground[i] - ground[j]).abs() > 1.
            {
                continue;
            }
            let to = point(j);
            if region::site(q.x, q.z) || region::site(to.x, to.z) {
                let mut last = ground[i];
                let clear = (1..=4).all(|k| {
                    let a = q + (to - q) * (0.25 * k as f32);
                    let h = region::height(seed, a.x, a.z);
                    let rise = (h - last).abs();
                    last = h;
                    rise <= 0.25 && !map.blocks.iter().any(|b| b.contains(a, 0.6))
                });
                if !clear {
                    continue;
                }
            }
            from[j] = i;
            queue.push(j);
        }
    }
    println!(
        "seed {seed} sampled reachable m² [forest, plain, farm, pond] {area:?}, {trees} trunks"
    );
    for (actual, minimum) in area.into_iter().zip([20000, 20000, 2200, 900]) {
        assert!(actual >= minimum, "seed {seed} reachable area {area:?}");
    }
    assert!(
        point(centre).dist(land.forest) < 6.,
        "seed {seed} forest centre"
    );
    let mut path = vec![point(centre)];
    while centre != home {
        centre = from[centre];
        path.push(point(centre));
    }
    path.reverse();
    path
}

#[test]
fn connected_interiors_on_every_compiled_page() {
    let rules = Rules::load();
    for seed in 0..valley::PAGES as u64 {
        survey(&domain::layout(seed, rules));
    }
}

#[test]
fn walk_from_home_into_the_woods() {
    let mut game = Expedition::fixture_at(7, 0, inlet::site(7).landing, 0.31);
    assert_eq!(game.map().seed, 7);
    game.join(0);
    let path = survey(game.map());
    let gap = follow(&mut game, path);
    let end = game.view().players[0].body.pos;
    assert!(haven::site(7).forest(end) > 0.95);
    println!(
        "forest reached at {end:?} after {} ticks, max gap {gap:.3} m",
        game.view().tick
    );
}

#[test]
fn turn_downhill_after_a_steep_climb() {
    // Reproduce the corner that launched a walker on the original woodland
    // survey, even if a new tree changes the path chosen by the flood fill.
    let mut game = Expedition::fixture_at(7, 0, p(-22., -246.), 0.);
    game.join(0);
    let gap = follow(
        &mut game,
        [
            p(-22., -244.),
            p(-22., -242.),
            p(-24., -242.),
            p(-26., -242.),
        ],
    );
    println!("maximum clearance on a climbing turn {gap:.3} m");
    assert!(gap < 0.3);
}

fn follow(game: &mut Expedition, path: impl IntoIterator<Item = P>) -> f32 {
    let mut peak = 0f32;
    for target in path {
        for _ in 0..2 * HZ {
            let player = game.view().players[0];
            let delta = target - player.body.pos;
            if delta.len() < 0.12 {
                break;
            }
            let input = Input {
                seq: player.ack + 1,
                yaw: delta.yaw(),
                walk: delta.unit() * (delta.len() * 3.8).min(1.),
                ..Input::default()
            };
            assert!(input.valid());
            game.step([Some(input), None, None, None]);
            let player = game.view().players[0];
            assert_eq!(player.life, Life::Awake);
            let q = player.body.pos;
            let surface = region::height(game.map().seed, q.x, q.z);
            let gap = (player.body.y - surface).abs();
            peak = peak.max(gap);
            assert!(
                gap < 0.5,
                "lost ground at {q:?}: feet={} surface={surface} target={target:?}",
                player.body.y
            );
        }
        let q = game.view().players[0].body.pos;
        assert!(q.dist(target) < 0.12, "blocked at {q:?} toward {target:?}");
    }
    peak
}
