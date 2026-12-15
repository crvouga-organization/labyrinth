use super::*;
use crate::WEIGHT;
use wire::{HZ, Layout, p};

fn yard() -> Layout {
    Layout {
        seed: 7,
        plate: p(0., 34.),
        half_plate: 1.18,
        barrel: p(4., 32.),
        den: p(8., 37.),
        prize: p(1., 48.),
        ..Layout::default()
    }
}

fn edge_discrepancy(seed: u64) -> f32 {
    let map = Layout { seed, ..yard() };
    let mut worst = 0_f32;
    for (slot, &w) in sites(map.seed).iter().enumerate() {
        for i in 0..2 {
            let pin = w.hinge(i);
            let line = w.center + (pin - w.center) * 0.4;
            let n = w.outward;
            for side in [-1., 1.] {
                let mut world = World::new(&map, 0., 0.);
                world.place(0, line - n * side, true);
                let tag = TAG + (slot * 2 + i) as u128;
                let (_, hinge) = world
                    .joints
                    .iter()
                    .find(|(_, j)| j.data.user_data == tag)
                    .unwrap();
                let body = hinge.body2;
                let anchor = hinge.data.local_anchor2().coords;
                for _ in 0..HZ {
                    world.drive(0, n * (4. * side));
                    world.step(36., 46);
                    let angle = world.wicket_angles()[slot][i];
                    let leaf = &world.bodies[body];
                    for (expected, offset) in [(pin, anchor), (w.tip(i, angle), -anchor)] {
                        let pos = leaf.position() * Point::from(offset);
                        let goal = point![expected.x, w.base + HEIGHT * 0.5, expected.z];
                        let error = (pos - goal).norm();
                        assert!(error.is_finite());
                        worst = worst.max(error);
                    }
                }
            }
        }
    }
    worst
}

#[test]
fn both_contact_faces_follow_the_reported_pins_and_free_edges() {
    let worst = edge_discrepancy(7);
    eprintln!("maximum wicket edge discrepancy {:.2} mm", worst * 1000.);
    assert!(worst < 0.01);
}

#[test]
#[ignore = "all surveyed wicket leaves under load from both sides"]
fn wicket_edge_sweep() {
    let (seed, worst) = wire::worlds::installed()
        .iter()
        .copied()
        .map(|seed| (seed, edge_discrepancy(seed)))
        .max_by(|a, b| a.1.total_cmp(&b.1))
        .unwrap();
    eprintln!("worst wicket edge, seed {seed}, {:.2} mm", worst * 1000.);
    assert!(worst < 0.01);
}

#[test]
fn a_free_barrels_momentum_alone_can_open_a_leaf() {
    let map = yard();
    let w = sites(map.seed)[0];
    let line = w.center + (w.hinge(0) - w.center) * 0.4;
    let n = w.outward;
    let drift = |mass, speed| {
        let mut world = World::new(&map, 0., mass);
        world.place(WEIGHT, line - n * 0.65, true);
        let barrel = &mut world.bodies[world.ids[WEIGHT]];
        barrel.set_linvel(vector![speed * n.x, 0., speed * n.z], true);
        // No drive, player, or proximity command after the initial impulse.
        for _ in 0..HZ {
            world.step(36., 46);
        }
        world.wicket_angles()[0][0]
    };
    let rest = drift(58., 0.);
    let light = drift(20., 2.8);
    let full = drift(58., 2.8);
    eprintln!("free cask, rest {rest:.3}, light {light:.3}, full {full:.3} rad");
    assert!(rest < 0.001 && light > 0.02 && full > light + 0.1);
}
