use super::*;
use wire::{inlet, terrain::town};

#[test]
fn contact_grid_follows_the_fine_diagonal_up_to_each_shifted_border() {
    for seed in 0..wire::valley::PAGES as u64 {
        let c = inlet::site(seed).origin;
        let half = inlet::HALF;
        let mut visited = BTreeSet::new();
        for a in [-1., 0., 1.] {
            for b in [-1., 0., 1.] {
                let q = c + p(a * (half.x - 0.157), b * (half.z - 0.381)) + p(0.021, 0.039);
                let origin = region::corner(region::key(q));
                let earth = inlet_patch(seed, origin).unwrap().build();
                let target = town::height(seed, q);
                let ray = Ray::new(point![q.x, target + 10., q.z], -Vector::y());
                let hit = earth
                    .shape()
                    .cast_ray(earth.position(), &ray, 20., true)
                    .unwrap();
                assert!(
                    (hit - 10.).abs() < 0.001,
                    "seed {seed}, {q:?} off by {}m",
                    hit - 10.
                );
                assert!(region::detailed(seed, q.x, q.z));
                visited.insert(region::key(q));
            }
        }
        assert_eq!(visited.len(), 9);
    }
}

#[test]
fn the_physical_bridge_keeps_walkers_on_its_upper_face() {
    for seed in 0..wire::valley::PAGES as u64 {
        let deck = town::bridge(seed);
        let map = Layout {
            seed,
            plate: p(0., 34.),
            half_plate: 1.18,
            barrel: p(4., 32.),
            den: p(8., 37.),
            prize: p(1., 48.),
            blocks: wire::port::buildings(seed),
            ..Layout::default()
        };
        let mut world = World::new(&map, 0., 0.);
        world.place(0, deck.center, true);
        for _ in 0..10 {
            world.step(36., 46);
        }
        let walker = world.read(0, 0.);
        assert!(
            (walker.y - deck.top).abs() < 0.025,
            "bridge {seed}: {walker:?}, plate {deck:?}"
        );
    }
}
