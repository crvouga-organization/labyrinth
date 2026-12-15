//! Audit the shared collision survey, then drive a real player to a forest
//! interior. The grid and waypoints only exist in this test.
use sim::{Expedition, Rules};
use wire::{
    HZ, Input, Layout, Life, P, basin, harbor, haven, inlet, p, port, region, terrain, valley,
};

// Two-metre terrain vertices, from the dry quay to the north headland. Leave
// an impassable rim so a horizontal step cannot wrap to the next row.
const W: usize = basin::WIDTH;
const H: usize = basin::ROWS;
const SW: P = p(basin::WEST, basin::SOUTH);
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
    let deck = terrain::town::bridge(seed);
    let floor = |q: P| {
        // A habitat must be accessible even if every gate is shut.
        if valley::works(seed, q) {
            return f32::INFINITY;
        }
        let floor = port::floor(seed, q);
        let over = deck.contains(q, 0.) || harbor::pier(seed).contains(q, 0.);
        if !over && (floor <= harbor::SEA || inlet::water(seed, q).is_some()) {
            return f32::INFINITY;
        }
        floor
    };
    for row in 1..H - 1 {
        for col in 1..W - 1 {
            let i = row * W + col;
            ground[i] = floor(point(i));
        }
    }
    // Rasterize each local obstacle once. A full island has many more
    // vertices than the old fixed town window.
    for b in valley::walls(seed).iter().chain(map.blocks.iter()) {
        let v = b.half + p(0.6, 0.6);
        let a = (b.center - v - SW) * 0.5;
        let c = (b.center + v - SW) * 0.5;
        for j in a.z.ceil() as usize..=(c.z as usize).min(H - 1) {
            for k in a.x.ceil() as usize..=(c.x as usize).min(W - 1) {
                ground[j * W + k] = f32::INFINITY;
            }
        }
    }
    for rock in wire::regrowth::all(seed) {
        let solid = rock.solid_radius();
        if solid == 0. {
            continue;
        }
        let r = solid + 0.5;
        let v = p(r + 1., r + 1.);
        let a = (rock.pos - v - SW) * 0.5;
        let b = (rock.pos + v - SW) * 0.5;
        for j in a.z as usize..=(b.z as usize).min(H - 1) {
            for k in a.x as usize..=(b.x as usize).min(W - 1) {
                if point(j * W + k).dist(rock.pos) < r.hypot(1.) {
                    ground[j * W + k] = f32::INFINITY;
                }
            }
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
    // The half-metre town mesh and its reviewed freight line lead to
    // this precise exit. Rejoin at the first clear coarse inland vertex.
    let route = terrain::town::route(seed);
    let exit = inlet::site(seed).exit;
    assert_eq!(route.first().copied(), Some(inlet::site(seed).landing));
    assert_eq!(route.last().copied(), Some(exit));
    let home = nearest(exit + p(0., 4.));
    assert!(
        ground[home].is_finite(),
        "world {seed} exit {:?}",
        point(home)
    );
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
            if region::site(seed, q.x, q.z) || region::site(seed, to.x, to.z) {
                let mut last = ground[i];
                let clear = (1..=4).all(|k| {
                    let a = q + (to - q) * (0.25 * k as f32);
                    let h = floor(a);
                    let rise = (h - last).abs();
                    last = h;
                    h.is_finite() && rise <= 0.25 && !map.blocks.iter().any(|b| b.contains(a, 0.6))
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
    route.iter().copied().chain(path).collect()
}

#[test]
fn connected_interiors_on_every_compiled_page() {
    let rules = Rules::load();
    for &seed in wire::worlds::installed() {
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
    // Find a crest turn on this island, away from structures and water.
    // Preserve the original climb, 90-degree turn and downhill acceleration.
    let seed = 7;
    let focus = haven::site(seed).plain;
    let mut best = None;
    let mut score = 0.;
    for k in 0..W * H {
        let mid = point(k);
        if mid.dist(focus) > 100. || haven::site(seed).plain(mid) < 0.80 {
            continue;
        }
        let elevations = |v: P| region::height(seed, v.x, v.z);
        for (a, b) in [
            (p(2., 0.), p(0., 2.)),
            (p(-2., 0.), p(0., 2.)),
            (p(2., 0.), p(0., -2.)),
            (p(-2., 0.), p(0., -2.)),
        ] {
            let pts = [mid + a * 2., mid + a, mid, mid + b, mid + b * 2.];
            let ys = pts.map(elevations);
            let diff = (ys[2] - ys[0]).min(ys[2] - ys[4]);
            if diff <= score || !ys.windows(2).all(|pair| (pair[1] - pair[0]).abs() < 0.85) {
                continue;
            }
            if wire::regrowth::all(seed)
                .iter()
                .any(|r| r.pos.dist(mid) < 5. + 1.3 * r.scale)
            {
                continue;
            }
            score = diff;
            best = Some(pts);
        }
    }
    let [start, first, top, next, last] = best.expect("no downslope turn");
    let mut game = Expedition::fixture_at(seed, 0, start, (first - start).yaw());
    game.join(0);
    let gap = follow(&mut game, [first, top, next, last]);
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
            let surface = port::floor(game.map().seed, q);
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
