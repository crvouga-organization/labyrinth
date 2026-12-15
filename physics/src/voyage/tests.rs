use super::*;
use wire::{inlet, worlds};

fn port(seed: u64) -> World {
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
    world.dock_at(ARRIVAL);
    world
}

fn drop_at(world: &mut World, q: P, bottom: f32) {
    let body = &mut world.bodies[world.voyage.relic];
    body.set_translation(vector![q.x, bottom + HALF_HEIGHT, q.z], true);
    body.set_linvel(Vector::zeros(), true);
}

#[test]
fn exposed_round_shaft_supports_real_cargo_at_the_surveyed_height() {
    for &seed in worlds::installed() {
        let mut world = port(seed);
        let shaft = wire::port::shaft(seed);
        let (id, shape) = world
            .shapes
            .iter()
            .find(|(_, shape)| {
                let t = shape.translation();
                shape.parent().is_none()
                    && shape.shape().as_cylinder().is_some()
                    && p(t.x, t.z) == shaft.center
            })
            .expect("round mill spindle");
        let size = shape.compute_aabb().half_extents();
        assert!((size.x - shaft.half.x).abs() < 0.0001 && (size.z - shaft.half.z).abs() < 0.0001);
        assert!(!shaft.contains(terrain::door(seed, terrain::MILL), RADIUS));
        drop_at(&mut world, shaft.center, shaft.top + 0.075);
        let hull = world.bodies[world.voyage.relic].colliders()[0];
        let caught = (0..HZ).any(|_| {
            world.guide_cargo(None);
            world.step(36., 46);
            world.narrow.contact_pair(hull, id).is_some_and(|pair| {
                pair.has_any_active_contact && pair.total_impulse_magnitude() > 0.
            })
        });
        let gap = (world.cargo().y - shaft.top).abs();
        assert!(
            caught && gap < 0.03,
            "spindle contact world {seed}, gap {gap}"
        );
    }
}

#[test]
fn walking_and_unloaded_cargo_stay_dry_over_a_live_channel() {
    for &seed in worlds::installed() {
        let b = terrain::town::bridge(seed);
        let q = b.center;
        let stage = inlet::water(seed, q).expect("bridge over live river");
        assert!(b.top > stage);
        let mut world = port(seed);
        world.place(0, q, true);
        drop_at(&mut world, q, b.top + 0.012);
        world.sail(ARRIVAL + 1);
        world.guide_cargo(None);
        assert_eq!(*world.bodies[world.ids[0]].linvel(), Vector::zeros());
        assert_eq!(*world.bodies[world.voyage.relic].linvel(), Vector::zeros());
        world.place(0, q, false);
        for _ in 0..HZ {
            world.guide_cargo(None);
            world.step(36., 46);
        }
        let item = world.cargo();
        assert!(
            q.dist(item.pos) < 0.02 && (item.y - b.top).abs() < 0.025,
            "page {seed}: {item:?}"
        );
    }
}

#[test]
fn shallow_pond_supports_a_dropped_tideglass_but_travelers_wade_on_the_bed() {
    for &seed in worlds::installed() {
        let pool = wire::haven::site(seed);
        let q = pool.pond;
        let bed = region::height(seed, q.x, q.z);
        let mut world = port(seed);
        world.place(0, q, true);
        let walker = world.read(0, 0.);
        assert!((walker.y - bed).abs() < 0.03);
        assert!(water(seed, walker, 0.55, SWIM_DRAFT).is_none());
        world.place(0, q, false);
        drop_at(&mut world, q, bed + 0.04);
        assert_eq!(
            water(seed, world.cargo(), 0.14, CARGO_DRAFT),
            Some((pool.water_y, P::default()))
        );
        for _ in 0..2 * HZ {
            world.guide_cargo(None);
            world.step(36., 46);
        }
        let item = world.cargo();
        assert!(
            (item.y - (pool.water_y - CARGO_DRAFT)).abs() < 0.05,
            "wrong floating height on island {seed}: {item:?}"
        );
        assert!(item.pos.dist(q) < 0.03, "false current on {seed}");

        // Damp soil surrounds the pool. A dry cell with a low corner
        // must never support buoyancy on its exposed part.
        let rim = (1..=64)
            .map(|i| q + p(i as f32 * 0.5, 0.))
            .find(|&r| {
                pool.pond_stage(r).is_some()
                    && pool.wet(r) > 0.
                    && region::height(seed, r.x, r.z) > pool.water_y
            })
            .expect("moist exposed rim");
        let sunk = Actor {
            pos: rim,
            y: bed,
            ..item
        };
        assert!(water(seed, sunk, 0.14, CARGO_DRAFT).is_none());
    }
}

#[test]
fn only_the_wetted_bed_carries_a_free_vessel_downstream() {
    let mut total = 0;
    let mut deepest = 0_f32;
    for &seed in worlds::installed() {
        let s = inlet::site(seed);
        let mut reach = None;
        let mut best = CARGO_DRAFT + 0.04;
        for z in -20..=20 {
            for x in -9..=9 {
                let q = s.wheel + p(x as f32, z as f32) * 0.5;
                if wire::port::wheel(seed).contains(q, 0.9)
                    || terrain::town::bridge(seed).contains(q, 0.9)
                    || wire::port::shaft(seed).contains(q, 0.9)
                {
                    continue;
                }
                let Some(stage) = inlet::water(seed, q) else {
                    continue;
                };
                let floor = region::height(seed, q.x, q.z);
                let depth = stage - floor;
                deepest = deepest.max(depth);
                let traveler = Actor {
                    pos: q,
                    y: (stage - 0.8).max(floor),
                    ..Default::default()
                };
                assert_eq!(
                    water(seed, traveler, 0.55, SWIM_DRAFT).is_some(),
                    depth > SWIM_DRAFT,
                    "seed {seed} q={q:?} floor={floor} stage={stage} sea={SEA}"
                );
                if depth <= best {
                    continue;
                }
                let wet = [p(RADIUS, 0.), p(-RADIUS, 0.), p(0., RADIUS), p(0., -RADIUS)]
                    .into_iter()
                    .all(|o| {
                        region::height(seed, q.x + o.x, q.z + o.z) < stage - CARGO_DRAFT - 0.04
                    });
                if wet {
                    best = depth;
                    reach = Some((q, stage));
                }
            }
        }
        let Some((q, stage)) = reach else {
            continue;
        };
        let mut world = port(seed);
        let flow = inlet::flow(seed, q).expect("moving water");
        drop_at(&mut world, q, stage - CARGO_DRAFT);
        let here = world.cargo();
        world.guide_cargo(Some((q, here.y)));
        let body = world.voyage.relic;
        assert_eq!(world.bodies[body].linvel().z, 0.);
        world.guide_cargo(None);
        assert!((world.bodies[body].linvel().z - 0.08 * flow.z).abs() < 0.0001);
        let bytes = bincode::serialize(&world).unwrap();
        let mut replay: World = bincode::deserialize(&bytes).unwrap();
        replay.resume(seed);
        for _ in 0..12 {
            for w in [&mut world, &mut replay] {
                w.guide_cargo(None);
                w.step(36., 46);
            }
            assert_eq!(world.cargo().pos, replay.cargo().pos);
            assert_eq!(world.cargo().y, replay.cargo().y);
        }
        let item = world.cargo();
        assert!(
            (item.pos - q).dot(flow) > 0.001,
            "page {seed}, {item:?} vs {q:?} at {flow:?}"
        );
        assert!((item.y - (stage - CARGO_DRAFT)).abs() < 0.07);
        total += 1;
    }
    eprintln!("tested {total} free reaches, deepest measured water {deepest:.3} m");
    assert!(total > 0, "no channel can float the vessel");
}
