use super::*;

fn bytes(plan: &Plan, seed: u64) -> Vec<u8> {
    let mut data = Vec::new();
    plan.write(seed, &mut data);
    data
}

#[test]
fn a_blocked_counter_still_requires_a_real_walk_to_the_same_stall() {
    let seed = wire::worlds::id(0);
    let site = inlet::site(seed);
    let land = Land::survey(seed, site);
    let stall = civic(site, land.deck)[1];
    let mut streets = Streets::new(&land);
    let approach = |streets: &Streets| {
        let cost = streets.prices(&land, site.landing);
        settle::stands(&land, &cost, stall, site.well).unwrap()
    };
    let original = approach(&streets);
    for direction in DIRECTIONS {
        let reach = direction.dot(stall.half).abs() + 1.10;
        let at = land.point(land.node(stall.center + direction * reach));
        streets.occupy(&land, rect(at, square(0.10)));
    }
    let stand = approach(&streets);
    assert_ne!(stand, original);
    assert!(
        streets
            .walk(&land, site.landing, original, None, false)
            .is_none()
    );
    assert!(
        streets
            .walk(&land, site.landing, stand, None, false)
            .is_some()
    );
    let d = stand - stall.center;
    let dx = d.x.abs() - stall.half.x;
    let dz = d.z.abs() - stall.half.z;
    assert!(dx.min(dz) <= 0. && (0.79..=1.31).contains(&dx.max(dz)));
    assert_eq!(approach(&Streets::new(&land)), original);
}

#[test]
fn a_mill_sill_between_samples_is_seated_without_grading_the_lane() {
    let seed = wire::worlds::id(0);
    let site = inlet::site(seed);
    let lot = mill(site);
    let sill = lot.door - (lot.door - lot.block.center).unit();
    for rise in [-0.45, 0.10, 0.45] {
        let mut land = Land::survey(seed, site);
        let lane = land.level(lot.door);
        for i in land.patch(sill, square(1.5)) {
            let inside = lot.block.contains(land.point(i), 0.);
            land.height[i] = if inside { lane + rise } else { lane };
        }
        let before = land.height.clone();
        let step = |land: &Land| (land.level(sill) - land.level(lot.door)).abs();
        assert_eq!(step(&land) > 0.26, rise.abs() > 0.26);
        land.threshold(lot);
        assert!(step(&land) <= 0.201);
        for (i, &h) in before.iter().enumerate() {
            if h != land.height[i] {
                assert!(rise.abs() > 0.26);
                assert!(lot.block.contains(land.point(i), 0.));
                assert!(land.river[i].is_none());
            }
        }
        let seated = land.height.clone();
        land.threshold(lot);
        assert_eq!(land.height, seated);
    }
}

#[test]
fn replay_the_same_island_then_change_only_the_export_price() {
    let seed = 7;
    let first = build_page(seed);
    verify::Batch::default().check(seed, &first);
    let replay = build_page(seed);
    assert_eq!(
        blake3::hash(&bytes(&first, seed)),
        blake3::hash(&bytes(&replay, seed))
    );

    assert_eq!(first.early.height, replay.early.height);
    assert_eq!(first.early.wear, replay.early.wear);
    assert_eq!(first.early.history, replay.early.history);
    assert!(first.early.lots.len() < first.lots.len());
    assert!(
        first
            .history
            .generations
            .iter()
            .any(|g| g.births > 0 && g.deaths > 0)
    );
    let changed = settle::grow(seed, seed, study::CHANGED_PRICE);
    verify::Batch::default().check(seed, &changed);
    assert_eq!(first.land.natural, changed.land.natural);
    assert_eq!(first.land.river, changed.land.river);
    assert_eq!(first.land.soil, changed.land.soil);
    assert_eq!(first.land.deck.top, changed.land.deck.top);
    assert_eq!(
        first.lots[terrain::MILL].door,
        changed.lots[terrain::MILL].door
    );
    let fish = |p: &Plan| p.lots.iter().filter(|l| l.trade == Trade::Fish).count();
    let moved = first
        .lots
        .iter()
        .filter(|l| {
            !changed
                .lots
                .iter()
                .any(|b| b.block.center == l.block.center)
        })
        .count();
    let different = first
        .wear
        .iter()
        .zip(&changed.wear)
        .filter(|(a, b)| a != b)
        .count();
    println!(
        "same natural site, changed selling price, {} → {} fishing households, {moved} changed or lost claims, {different} changed tread samples",
        fish(&first),
        fish(&changed)
    );
    assert_ne!(first.history.generations, changed.history.generations);
    let sold = |p: &Plan| p.history.generations.iter().map(|g| g.exports).sum::<u16>();
    assert!(sold(&first) > sold(&changed));
    assert!(moved > 0 && different > 100);
    assert_ne!(first.land.height, changed.land.height);
}

#[test]
fn removing_a_crossing_changes_a_real_trip() {
    let seed = 7;
    let site = inlet::site(seed);
    let land = Land::survey(seed, site);
    let streets = Streets::new(&land);
    let closure = rect(
        site.bridge,
        if site.across.x != 0. {
            p(0.4, DECK_HALF)
        } else {
            p(DECK_HALF, 0.4)
        },
    );
    let mill = mill(site);
    let mut affected = false;
    for (a, b) in [
        (site.landing, mill.door),
        (site.exit, mill.door),
        (site.landing, site.exit),
    ] {
        let trip = streets.walk(&land, a, b, None, false).unwrap();
        let detour = streets.walk(&land, a, b, Some(closure), false);
        if trip.iter().any(|&i| closure.contains(land.point(i), 0.)) {
            affected = true;
            if let Some(path) = detour {
                assert!(path.iter().all(|&i| !closure.contains(land.point(i), PAD)));
                assert_ne!(trip, path);
            }
            assert_eq!(trip, streets.walk(&land, a, b, None, false).unwrap());
        }
    }
    assert!(affected, "no actual journey used the surveyed crossing");
}

#[test]
fn heavier_use_broadens_an_existing_path() {
    let seed = 7;
    let site = inlet::site(seed);
    let land = Land::survey(seed, site);
    let mut streets = Streets::new(&land);
    let path = streets
        .walk(&land, site.landing, site.exit, None, true)
        .unwrap();
    streets.use_path(&land, &path, 1, true);
    let quiet = streets.wear(&land);
    streets.use_path(&land, &path, 24, true);
    let busy = streets.wear(&land);
    assert!(path.iter().all(|&i| quiet[i] < busy[i]));
    let width = |v: &[u8]| v.iter().filter(|&&x| x >= 64).count();
    assert!(width(&busy) > width(&quiet));
    for _ in 0..4 {
        streets.age();
    }
    let disused = streets.wear(&land);
    assert!(
        path.iter()
            .all(|&i| disused[i] >= 64 && disused[i] < busy[i])
    );
    assert!(width(&disused) < width(&busy));
}

#[test]
fn zero_padding_is_legacy_and_new_history_must_fit_and_balance() {
    let seed = 0;
    let plan = build_page(seed);
    let raw = bytes(&plan, seed);
    let start = HEADER + MAX * RECORD;
    let mut tail = raw[start + 8 * plan.route.len()..start + 8 * WAYPOINTS].to_vec();
    let read = |data: &[u8]| History::read(data, plan.lots.len(), plan.land.grid);
    assert_eq!(read(&tail).unwrap(), plan.history);
    tail.fill(0);
    assert!(read(&tail).is_none());
    let mut changed = plan.history.clone();
    changed.generations[0].arrivals += 1;
    let mut bad = Vec::new();
    write_history(&changed, &mut bad);
    assert!(std::panic::catch_unwind(|| read(&bad)).is_err());
}

#[test]
#[should_panic(expected = "route and history overflow")]
fn history_never_truncates_the_freight_route() {
    let mut plan = build_page(1);
    plan.route.resize(WAYPOINTS, plan.land.site.exit);
    bytes(&plan, 1);
}

#[test]
fn full_history_key_changes_successors_on_identical_soil() {
    for seed in installed().take(2) {
        let base = build_page(seed);
        let key = seed.wrapping_add(32);
        let alternative = settle::grow(seed, key, 100);
        assert_eq!(base.land.site, alternative.land.site);
        assert_eq!(base.land.natural, alternative.land.natural);
        assert_ne!(base.history, alternative.history);
        assert_ne!(base.wear, alternative.wear);
        verify::Batch::default().check(seed, &alternative);
    }
}

#[test]
#[ignore = "extended survey of settlement histories on every physical page"]
fn fresh_histories() {
    // Hold each installed island fixed. Only succession and trade streams vary.
    for key in [9_130_617_016_477, 16_866_438_420_112_199_329, u64::MAX] {
        let mut batch = verify::Batch::default();
        for seed in installed() {
            let plan = settle::grow(seed, stream(key, seed), 100);
            batch.check(seed, &plan);
        }
        batch.finish();
    }
}
