use super::*;
use wire::harbor::{self, DECK, HALF_HEIGHT, LIP, SEA, SOCKET};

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

#[test]
fn migrating_the_berth_preserves_local_footing_and_salvage() {
    let first = scene(0);
    let moved = (1..wire::valley::PAGES as u64)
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
