use super::*;
use wire::harbor::{self, DECK, HALF_HEIGHT, LIP, SEA};
// The historic single-deck fixture attached the socket to the launch.
const SOCKET: P = wire::p(0.84, 2.05);

fn scene(seed: u64) -> Layout {
    Layout {
        seed,
        plate: p(0., 34.),
        half_plate: 1.18,
        barrel: p(4., 32.),
        den: p(8., 37.),
        prize: p(1., 48.),
        ..Layout::default()
    }
}

/// The checkpoint deliberately drops runtime handles. Migration can
/// consult its old contacts and joint tags, never the new terrain.
fn rehouse(saved: &World, map: &Layout) -> World {
    let bytes = bincode::serialize(saved).unwrap();
    let mut old: World = bincode::deserialize(&bytes).unwrap();
    old.resume(saved.land.seed);
    let mut world = World::new(map, 0., 0.);
    world.transplant_guides(&old, true);
    let mut actor = old.read(0, 0.);
    world
        .sites(&old, map, true)
        .actors([(0, true, &mut actor)].into_iter())
        .unwrap();
    world
}

#[test]
fn a_loaded_gate_and_loose_cargo_keep_their_clearance_on_higher_and_lower_beds() {
    // Two actual surveys stand in for consecutive revisions of one room.
    let first = wire::worlds::id(0);
    let other = wire::worlds::installed()
        .iter()
        .copied()
        .find(|&seed| (wire::works_bed(seed) - wire::works_bed(first)).abs() > 0.1)
        .expect("the installed works must occupy different elevations");
    for (from, to) in [(first, other), (other, first)] {
        let old_map = scene(from);
        let map = scene(to);
        let mut old = World::new(&old_map, 0., 0.);
        old.place(0, old_map.plate, true);
        for _ in 0..2 * HZ {
            if old.step(36., 46).1 > 0.2 {
                break;
            }
        }
        let stroke = old.opening();
        assert!((0.2..0.5).contains(&stroke));
        old.catch_pawl();
        let before = old.read(0, 0.);
        let cargo = old.cargo();
        let mut moved = rehouse(&old, &map);
        let change = wire::works_bed(to) - wire::works_bed(from);
        let after = moved.read(0, 0.);
        assert_eq!(after.pos, before.pos);
        assert!((after.y - before.y - change).abs() < 0.001);
        assert!((moved.opening() - stroke).abs() < 0.0001);
        let mut sites = moved.sites(&old, &map, true);
        assert_eq!(sites.elevation_change(wire::inlet::site(to).market), 0.);
        let item = sites.cargo(cargo, None).unwrap();
        assert_eq!(item.pos, cargo.pos);
        assert!((item.y - cargo.y - change).abs() < 0.001);

        // The player steps off. The ratchet still holds the last tooth.
        moved.place(0, map.plate + p(3., 0.), true);
        for _ in 0..3 * HZ {
            moved.step(36., 46);
        }
        assert!((stroke - 0.04..=stroke + 0.002).contains(&moved.opening()));

        // Earliest saves carry only the normalized opening and latch.
        moved.migrate_gate(0.3, true);
        assert_eq!(moved.opening(), 1.);
    }
}

#[test]
fn loaded_stone_and_both_lock_pins_survive_a_survey_change() {
    use wire::valley::lock::{LIFT, MASS, STOP, site};
    let first = scene(7);
    let s = site(first.seed);
    let moved = wire::worlds::installed()
        .iter()
        .copied()
        .find(|&i| site(i).plate != s.plate)
        .unwrap();
    let next = scene(moved);
    let target = site(moved);
    let mut old = World::new(&first, 0., 0.);
    old.place(0, s.ballast - p(0., 1.35), true);
    // Let actual walking contact push the captive stone onto the pan.
    // Stop while both loads are still driving the rising slab.
    for _ in 0..6 * HZ {
        let q = old.lock_state().ballast.pos;
        let pushing = (q - s.plate).z < STOP - 0.02;
        old.drive(0, p(0., if pushing { 4. } else { 0. }));
        old.step(36., 46);
        let state = old.lock_state();
        if !pushing && state.load == MASS + 72. && state.lift > 0.9 {
            break;
        }
    }
    let part = old.lock_state();
    assert_eq!(part.load, MASS + 72.);
    assert!((0.8..LIFT - 0.1).contains(&part.lift) && !part.caught);
    let mut active = rehouse(&old, &next);
    let copied = active.lock_state();
    assert!((copied.lift - part.lift).abs() < 1e-4 && !copied.caught);
    assert!(copied.shortcut_lift < 0.01);
    assert!(((copied.ballast.pos - target.plate) - (part.ballast.pos - s.plate)).len() < 1e-4);
    assert!(
        ((active.read(0, 0.).pos - target.plate) - (old.read(0, 0.).pos - s.plate)).len() < 0.02
    );
    for _ in 0..5 {
        active.step(36., 46);
    }
    assert_eq!(active.lock_state().load, MASS + 72.);
    // The released shortcut is still rising in the second checkpoint.
    for _ in 0..6 * HZ {
        active.step(36., 46);
        if active.lock_state().shortcut_lift > 0.4 {
            break;
        }
    }
    let raised = active.lock_state();
    assert!(raised.caught && (0.4..LIFT - 0.1).contains(&raised.shortcut_lift));
    let mut home = rehouse(&active, &first);
    assert!(home.lock_state().caught);
    assert!((home.lock_state().shortcut_lift - raised.shortcut_lift).abs() < 1e-4);
    home.place(0, s.plate - p(0., 2.6), true);
    for _ in 0..5 * HZ {
        home.step(36., 46);
    }
    let mut open = rehouse(&home, &next);
    for _ in 0..HZ {
        open.step(36., 46);
    }
    let state = open.lock_state();
    assert_eq!(state.load, MASS);
    assert!(state.caught && state.lift > LIFT - 0.01 && state.shortcut_lift > LIFT - 0.01);
}

#[test]
fn held_wicket_rebases_its_angle_and_push_onto_the_new_jamb() {
    use wire::valley::wicket::sites;
    let first = scene(7);
    let w = sites(first.seed)[0];
    let next = scene(
        wire::worlds::installed()
            .iter()
            .copied()
            .find(|&seed| sites(seed)[0].outward != w.outward)
            .expect("wicket bearing must vary"),
    );
    let mut old = World::new(&first, 0., 0.);
    let line = w.center + (w.hinge(0) - w.center) * 0.4;
    old.place(0, line - w.outward, true);
    for _ in 0..HZ {
        old.drive(0, w.outward * 4.);
        old.step(36., 46);
        if old.wicket_angles()[0][0] > 0.47 {
            break;
        }
    }
    let angle = old.wicket_angles()[0][0];
    assert!((0.47..1.3).contains(&angle));
    let mut moved = rehouse(&old, &next);
    let door = sites(next.seed)[0];
    assert!((moved.wicket_angles()[0][0] - angle).abs() < 0.001);
    assert!(moved.read(0, 0.).pos.dist(door.center) < 1.6);
    moved.drive(0, door.outward * 4.);
    moved.step(36., 46);
    assert!(moved.wicket_angles()[0][0] > angle);
}

#[test]
fn migrating_the_berth_preserves_local_footing_and_salvage() {
    let first = scene(0);
    let moved = wire::worlds::installed()
        .iter()
        .copied()
        .find(|&seed| harbor::pier(seed).center != harbor::pier(first.seed).center)
        .expect("the landing must vary across expeditions");
    let next = scene(moved);
    let mut old = World::new(&first, 0., 0.);
    let mut world = World::new(&next, 0., 0.);
    for tick in [0, harbor::ARRIVAL / 2, harbor::ARRIVAL] {
        old.dock_at(tick);
        world.dock_at(tick);
        let offset = p(-0.81, -1.1);
        old.place(0, old.deck_origin() + offset, true);
        old.place(1, harbor::pier(first.seed).center, true);
        let mut passenger = old.read(0, 0.);
        let mut dockhand = old.read(1, 0.);
        let crate_pos = old.deck_origin() + SOCKET;
        old.bodies[old.voyage.relic].set_translation(
            vector![crate_pos.x, DECK + LIP + HALF_HEIGHT, crate_pos.z],
            true,
        );
        let mut sites = world.sites(&old, &next, true);
        let fruit = sites.fruit(old.deck_origin() + p(0.1, 0.3), true).unwrap();
        let swimmer = Actor {
            y: SEA - 1.,
            ..passenger
        };
        assert_eq!(sites.deck_shift(swimmer), P::default());
        sites
            .actors([(0, true, &mut passenger), (1, true, &mut dockhand)].into_iter())
            .unwrap();
        let item = sites.cargo(old.cargo(), None).unwrap();
        assert!(fruit.dist(world.deck_origin() + p(0.1, 0.3)) < 1e-4);
        assert!(item.pos.dist(world.deck_origin() + SOCKET) < 1e-4);
        assert!((item.y - DECK - LIP).abs() < 1e-4);
        assert!(passenger.pos.dist(world.deck_origin() + offset) < 1e-4);
        assert!(dockhand.pos.dist(harbor::pier(next.seed).center) < 1e-4);
    }
}
