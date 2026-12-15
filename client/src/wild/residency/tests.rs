use super::*;

fn resident(n: usize) -> Resident {
    Resident {
        unique_bytes: n,
        batches: vec![Draw {
            geometry: Geometry {
                mesh: Handle::default(),
                bounds: Aabb::from_min_max(Vec3::ZERO, Vec3::ONE),
            },
            pose: Transform::IDENTITY,
            crown: false,
        }],
        instances: 0,
    }
}

#[test]
fn full_frames_delay_upload_and_publication_without_rebuilding_or_dropping_the_old_patch() {
    let seed = wire::worlds::id(0);
    let origin = sheet_origin(region::key(wire::haven::site(seed).forest));
    let incoming = stands::prepare(seed, origin, Patch::Ground, 0);
    assert_eq!(incoming.parts.len(), 1);
    let byte_cost = incoming.parts[0].bytes;
    let mut flight = Flight {
        request: ((origin, Layer::Land), Patch::Ground),
        job: None,
        incoming,
        assets: Resident::default(),
    };
    let mut meshes = Assets::<Mesh>::default();
    let mut bank = Bank::default();
    let mut full = Frame {
        bytes: FRAME_BYTES - 1,
        draws: 0,
    };
    assert!(!flight.ready(&mut meshes, &mut bank, &mut full, 1));
    assert!(meshes.is_empty());
    let mut crowded = Frame {
        bytes: 0,
        draws: FRAME_DRAWS - 1,
    };
    assert!(!flight.ready(&mut meshes, &mut bank, &mut crowded, 1));
    assert_eq!(crowded.bytes, byte_cost);
    assert_eq!(meshes.len(), 1);
    let mut free = Frame::default();
    assert!(flight.ready(&mut meshes, &mut bank, &mut free, 1));
    assert_eq!((free.bytes, free.draws), (0, 2));
    assert_eq!(meshes.len(), 1);
    assert_eq!(flight.assets.unique_bytes, byte_cost);
}

#[test]
fn an_immediate_return_cancels_an_upgrade_and_a_new_seed_drops_its_old_handles() {
    let seed = wire::worlds::id(0);
    let focus = wire::haven::site(seed).forest;
    let center = region::key(focus);
    let cell = (center, Layer::Plants);
    let old = Patch::Growth(2);
    let mut wood = Wood {
        center: Some((seed, center)),
        ..Wood::default()
    };
    wood.tiles.insert(
        cell,
        Visible {
            patch: old,
            assets: resident(8),
            entities: vec![],
        },
    );
    wood.flights.push(Flight {
        request: (cell, Patch::Growth(1)),
        job: None,
        incoming: Stand::default(),
        assets: resident(4),
    });
    let mut world = World::new();
    wood.move_to(&mut world.commands(), focus, seed);
    assert!(wood.flights.is_empty());
    assert!(wood.retiring.is_empty());
    assert!(!wood.pending.iter().any(|r| r.0 == cell));
    assert_eq!(wood.tiles[&cell].assets.unique_bytes, 8);
    wood.recent.insert((cell, Patch::Growth(0)), resident(2));
    wood.bank.known = 1;
    wood.move_to(&mut world.commands(), focus, wire::worlds::next(seed, 1));
    assert_eq!(wood.bank.known, 0);
    assert_eq!(wood.recent.bytes, 0);
    assert!(wood.tiles.is_empty());
    assert!(wood.pending.contains(&(cell, old)));
}

#[test]
fn returning_over_a_seam_reuses_the_exact_lod_and_keeps_two_independent_bounds() {
    let center = (-2, -7);
    let near = ((center, Layer::Plants), Patch::Growth(2));
    let other = ((center, Layer::Plants), Patch::Growth(1));
    let mut cache = Recent::default();
    cache.insert(near, resident(CACHE_BYTES - 1));
    assert!(cache.take(other).is_none());
    assert_eq!(cache.take(near).unwrap().unique_bytes, CACHE_BYTES - 1);
    assert_eq!(cache.bytes, 0);
    assert_eq!(cache.hits, 1);
    cache.insert(near, resident(CACHE_BYTES - 1));
    cache.insert(other, resident(2));
    assert!(cache.take(near).is_none());
    assert_eq!(cache.bytes, 2);
    // A forest of cheap shared placements still has a finite tile cap.
    for x in 0..=CACHE_SLOTS {
        cache.insert(
            (((x as i32, 0), Layer::Plants), Patch::Growth(0)),
            resident(0),
        );
    }
    assert_eq!(cache.entries.len(), CACHE_SLOTS);
    assert_eq!(cache.bytes, 0);
    assert!(cache.take(other).is_none());
}

#[test]
fn near_ground_and_stability_on_both_sides_of_signed_boundaries() {
    let eye = (-2, -13);
    let underfoot = (((-3, -15), Layer::Land), Patch::Ground);
    let plants = ((eye, Layer::Plants), Patch::Growth(2));
    assert!(priority(underfoot, eye) < priority(plants, eye));
    for dx in [-4.99, 0., region::SIZE + 4.99] {
        assert!(owns(region::corner(eye) + p(dx, 1.), eye));
    }
    assert!(!owns(region::corner(eye) - p(5.1, 1.), eye));
}

#[test]
fn a_cold_and_repeated_stand_share_one_mesh_per_shape_and_quality() {
    let seed = wire::worlds::id(wire::worlds::COUNT - 1);
    let origin = region::key(wire::haven::site(seed).forest);
    let mut patches = Vec::new();
    for j in -1..=1 {
        for i in -1..=1 {
            let at = (origin.0 + i, origin.1 + j);
            patches.push((region::trees(seed, at).len(), at));
        }
    }
    // Exercise the densest stand in the last installed forest.
    let (num, tile) = patches.into_iter().max().unwrap();
    assert!(num > 1);
    let trees = region::trees(seed, tile);
    let cold = || stands::prepare(seed, tile, Patch::Growth(0), 0);
    let mut first = cold();
    let mut delayed = cold();
    let mut bank = Bank::default();
    let mut meshes = Assets::<Mesh>::default();
    let mut a = Resident::default();
    let mut frame = Frame::default();
    assert!(frame.upload(&mut meshes, &mut bank, &mut first, &mut a));
    assert!(frame.bytes > 0 && frame.bytes <= FRAME_BYTES);
    assert_eq!(a.batches.len(), num);
    assert!(a.instances > 0);
    for tree in &trees {
        let root = v(
            tree.pos.x,
            region::height(seed, tree.pos.x, tree.pos.z),
            -tree.pos.z,
        );
        assert!(
            a.batches
                .iter()
                .any(|d| d.pose.translation == root && d.pose.scale == Vec3::splat(tree.height))
        );
    }
    let mut b = Resident::default();
    let mut next = Frame::default();
    assert!(next.upload(&mut meshes, &mut bank, &mut delayed, &mut b));
    assert_eq!(next.bytes, b.unique_bytes);
    assert_eq!(b.instances, a.instances);
    for (a, b) in a.batches.iter().zip(&b.batches) {
        if a.pose != Transform::IDENTITY {
            assert_eq!(a.geometry.mesh.id(), b.geometry.mesh.id());
            assert_eq!(a.pose, b.pose);
        }
    }
    let warm = stands::prepare(seed, tile, Patch::Growth(0), bank.known);
    assert_eq!(warm.stems.len(), a.instances);
    assert!(
        warm.parts
            .iter()
            .all(|p| !matches!(p.kind, Kind::Shared(_)))
    );
}

#[test]
fn established_lod_payloads_never_need_a_single_unbounded_upload() {
    for seed in [
        wire::worlds::id(0),
        wire::worlds::id(wire::worlds::COUNT - 1),
    ] {
        let forest = region::key(wire::haven::site(seed).forest);
        let held = region::key(wire::haven::site(seed).pond);
        for tile in [held, forest, (-1, -8)] {
            for level in 0..=2 {
                let stand = stands::prepare(seed, tile, Patch::Growth(level), 0);
                for part in &stand.parts {
                    assert!(
                        part.bytes <= FRAME_BYTES,
                        "seed {seed} tile {tile:?} level {level} uses {} bytes",
                        part.bytes
                    );
                }
            }
        }
    }
}

#[test]
#[ignore = "CPU streaming through a real Bevy world, without rendering"]
fn cold_crossing_and_return_publish_within_the_upload_budget() {
    use bevy::tasks::TaskPoolBuilder;
    AsyncComputeTaskPool::get_or_init(|| TaskPoolBuilder::new().num_threads(1).build());
    let seed = wire::worlds::id(wire::worlds::COUNT - 1);
    let mut wood = Wood::default();
    let mut world = World::new();
    let mut meshes = Assets::<Mesh>::default();
    let cover = Cover(Handle::default(), Handle::default());
    let home = harbor::seat(seed, 0, 0);
    let look = home + p(0., region::SIZE);
    let forest = wire::haven::site(seed).forest;
    for (visit, eye) in [home, look, home, forest, home].into_iter().enumerate() {
        wood.move_to(&mut world.commands(), eye, seed);
        let mut cycles = 0;
        while wood.report.start.is_some() {
            // Complete each job before the next publish step. These cycles
            // test asset budgets and support order, not frame intervals.
            for flight in &mut wood.flights {
                if let Some(job) = flight.job.take() {
                    flight.incoming = block_on(job);
                }
            }
            let frame = wood.advance(&mut world.commands(), &cover, &mut meshes, seed);
            assert!(frame.bytes <= FRAME_BYTES, "upload {} bytes", frame.bytes);
            assert!(frame.draws <= FRAME_DRAWS, "{} entity changes", frame.draws);
            wood.settle(&mut world.commands(), cycles, frame);
            world.flush();
            assert!(
                wood.flights
                    .iter()
                    .map(|f| work(f.request.1))
                    .sum::<usize>()
                    <= WORK_SLOTS
            );
            assert!(wood.recent.bytes <= CACHE_BYTES && wood.recent.entries.len() <= CACHE_SLOTS);
            for &(tile, layer) in wood.tiles.keys() {
                if layer == Layer::Plants {
                    assert!(wood.tiles.contains_key(&(sheet_origin(tile), Layer::Land)));
                }
            }
            cycles += 1;
            assert!(cycles < 512, "stream stalled at {eye:?}");
        }
        assert!(world.contains_resource::<Ready>());
        if visit == 2 {
            assert_eq!(
                wood.report.bytes, 0,
                "a one-tile reversal re-uploaded geometry"
            );
        }
        let wanted = layout(seed, region::key(eye));
        assert_eq!(wood.tiles.len(), wanted.len());
        for (key, patch) in wanted {
            let live = &wood.tiles[&key];
            assert!(live.patch == patch);
            assert_eq!(live.assets.batches.len(), live.entities.len());
            for (&entity, draw) in live.entities.iter().zip(&live.assets.batches) {
                assert_eq!(world.get::<Mesh3d>(entity).unwrap().0, draw.geometry.mesh);
            }
        }
        println!(
            "eye={eye:?} cycles={cycles} bytes={} peak={} cache_hits={}",
            wood.report.bytes, wood.report.peak, wood.recent.hits,
        );
    }
    assert!(wood.recent.hits > 0, "no cached assets survived the return");
}
