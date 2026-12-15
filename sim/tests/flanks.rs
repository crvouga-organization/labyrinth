//! Test streaming directly in the open country. Solid buttresses stop
//! travellers, but the visible ground around their ends is open.
use sim::Expedition;
use std::collections::{BTreeMap, VecDeque};
use wire::{HZ, Input, Layout, P, p, region, valley};

const RADIUS: f32 = 0.31;

// Walk cardinal edges at the survey spacing. Check the half-metre intervals
// too, because a wall face need not be aligned with the terrain triangles.
fn clear(map: &Layout, a: P, b: P) -> bool {
    let seed = map.seed;
    let mut h = region::height(seed, a.x, a.z);
    // A centreline can be nearly level along the face of a cliff. Require
    // room for both sides of the capsule on a walkable cross slope.
    let axis = (b - a).unit();
    let side = p(axis.z, -axis.x) * RADIUS;
    for i in 0..=4 {
        let q = a + (b - a) * (i as f32 * 0.25);
        let y = region::height(seed, q.x, q.z);
        if (y - h).abs() > 0.25
            || y < wire::harbor::SEA
            || [q + side, q - side]
                .iter()
                .any(|r| (region::height(seed, r.x, r.z) - y).abs() > RADIUS)
            || map.blocks.iter().any(|w| w.contains(q, 0.6))
        {
            return false;
        }
        h = y;
    }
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

fn excursion(map: &Layout, face: P) -> Option<Vec<P>> {
    // Follow the contour around each fold of the outer wall. Stay clear
    // of both the occupied bays and the thickness of their stone faces.
    let outside = |q: P| {
        !valley::works(map.seed, q) && !valley::walls(map.seed).iter().any(|w| w.contains(q, 0.6))
    };
    // Follow the first complete vertex line on this side of the wall.
    // Two metres straight out can already be over the lip of a cliff.
    let start = p(
        ((face.x + 0.6) / region::STEP).ceil() * region::STEP,
        face.z,
    );
    if !outside(start) || !clear(map, start, face) {
        return None;
    }
    let at = |(i, j): (i32, i32)| start + p(i as f32, j as f32) * region::STEP;
    let mut via = BTreeMap::from([((0, 0), (0, 0))]);
    let mut todo = VecDeque::from([(0, 0)]);
    while let Some(mut cell) = todo.pop_front() {
        let q = at(cell);
        let offset = q - face;
        if offset.x.abs().max(offset.z.abs()) > 5. * region::SIZE {
            let mut path = vec![q];
            while cell != (0, 0) {
                cell = via[&cell];
                path.push(at(cell));
            }
            path.reverse();
            return Some(path);
        }
        for (di, dj) in valley::grid::EDGES {
            let next = (cell.0 + di, cell.1 + dj);
            if !via.contains_key(&next) && outside(at(next)) && clear(map, q, at(next)) {
                via.insert(next, cell);
                todo.push_back(next);
            }
        }
    }
    None
}

fn eastern_face(map: &Layout) -> (P, Vec<P>) {
    let walls = valley::walls(map.seed);
    // A projecting tower may have only a cliff or open water on its
    // outer side. Use the easternmost face with a connected dry approach.
    let east = |w: &wire::Block| w.center.x + w.half.x;
    let mut exposed: Vec<_> = walls
        .iter()
        .filter(|w| w.half.z > w.half.x && !valley::works(map.seed, p(east(w), w.center.z)))
        .collect();
    exposed.sort_by(|a, b| east(b).total_cmp(&east(a)));
    for wall in exposed {
        let face = p(east(wall), wall.center.z);
        if wall.top > region::height(map.seed, face.x, face.z) + 1.8
            && let Some(path) = excursion(map, face)
        {
            return (face, path);
        }
    }
    panic!("no accessible eastern wall on page {}", map.seed);
}

fn walk(game: &mut Expedition, target: P, replay: &mut Expedition) {
    let start = game.view().players[0].body.pos;
    for _ in 0..HZ * (2 + start.dist(target).ceil() as u32) {
        let player = game.view().players[0];
        let delta = target - player.body.pos;
        if delta.len() < 0.14 {
            let floor = region::height(game.map().seed, target.x, target.z);
            assert!(
                (player.body.y - floor).abs() < 0.4,
                "lost footing at {target:?}: body {:?}, floor {floor}",
                player.body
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
        replay.step(commands);
        let body = game.view().players[0].body;
        let floor = region::height(game.map().seed, body.pos.x, body.pos.z);
        assert!(
            (body.y - floor).abs() < 0.4,
            "page {} lost footing at {body:?}, floor {floor}",
            game.map().seed
        );
    }
    panic!(
        "blocked on the way to {target:?} at {:?}",
        game.view().players[0].body
    );
}

#[test]
fn east_flank_stops_at_stone_and_resumes_across_unloaded_tiles() {
    traverse(7);
}

#[test]
#[ignore = "full east-coast traversal and checkpoint survey"]
fn east_flank_on_every_page() {
    for &seed in wire::worlds::installed() {
        traverse(seed);
    }
}

fn traverse(seed: u64) {
    let map = domain::layout(seed, sim::Rules::load());
    let (face, path) = eastern_face(&map);
    let mut game = Expedition::fixture_at(seed, 0, path[0], p(-1., 0.).yaw());
    game.join(0);
    game.step([None; wire::MAX]); // load the local faces before serialising
    let mut resumed = Expedition::restore(&game.checkpoint()).unwrap();
    press_against(&mut game, &mut resumed, face);
    // Visit five other tile rows or columns. Neither the character nor
    // any of the inhabitants at home should retain the tested collider.
    for &q in &path {
        walk(&mut game, q, &mut resumed);
    }
    let far = game.view().players[0].body.pos;
    let (x, z) = region::key(face);
    let (u, v) = region::key(far);
    assert!((x - u).abs().max((z - v).abs()) >= 5);
    assert_eq!(game.hash(), resumed.hash());
    resumed = Expedition::restore(&game.checkpoint()).unwrap();
    for &q in path.iter().rev() {
        walk(&mut game, q, &mut resumed);
    }
    press_against(&mut game, &mut resumed, face);
    println!(
        "page {seed}, east face {face:?}, detour {far:?}, {} ticks",
        game.view().tick
    );
}

fn press_against(game: &mut Expedition, resumed: &mut Expedition, face: P) {
    for _ in 0..HZ * 2 {
        let input = Input {
            seq: game.view().players[0].ack + 1,
            walk: p(-1., 0.),
            yaw: p(-1., 0.).yaw(),
            ..Input::default()
        };
        for w in [&mut *game, &mut *resumed] {
            w.step([Some(input), None, None, None]);
            let q = w.view().players[0].body.pos;
            assert!(
                q.x > face.x && !w.view().won,
                "walked through stone at {q:?}"
            );
        }
    }
    let body = game.view().players[0].body;
    assert!(
        (body.pos.x - face.x - RADIUS).abs() < 0.03,
        "no capsule contact at {face:?}, body {body:?}"
    );
    assert_eq!(game.hash(), resumed.hash());
}
