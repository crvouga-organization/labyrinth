use super::*;

fn bytes(plan: &Plan, seed: u64) -> Vec<u8> {
    let mut data = Vec::new();
    plan.write(seed, &mut data);
    data
}

#[test]
fn replay_the_same_island_then_change_only_fishing_demand() {
    let seed = 7;
    let site = inlet::site(seed);
    let fleet = settle::boats(seed);
    let first = settle::grow(seed, site, fleet);
    verify::Batch::default().check(seed, &first);
    let replay = settle::grow(seed, site, fleet);
    assert_eq!(
        blake3::hash(&bytes(&first, seed)),
        blake3::hash(&bytes(&replay, seed))
    );

    let boats = if fleet > 5 { fleet - 2 } else { fleet + 2 };
    let changed = settle::grow(seed, site, boats);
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
        "same natural site, {fleet} → {boats} boats, {} → {} fishing households, {moved} changed or lost claims, {different} changed tread samples",
        fish(&first),
        fish(&changed)
    );
    assert_ne!(fish(&first), fish(&changed));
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
}

#[test]
#[ignore = "extended survey of settlement histories on every physical page"]
fn fresh_histories() {
    // Every page gets four unshipped histories. Every failure is fatal.
    for series in 0..4 {
        let mut batch = verify::Batch::default();
        for page in 0..valley::PAGES as u64 {
            let seed = (stream(0x7368_6f61_6c73 + series, page) / valley::PAGES as u64)
                * valley::PAGES as u64
                + page;
            let plan = settle::grow(seed, inlet::site(seed), settle::boats(seed));
            batch.check(seed, &plan);
        }
        batch.finish();
    }
    for seed in [4_960_213, 15_111_609, u64::MAX] {
        let plan = settle::grow(seed, inlet::site(seed), settle::boats(seed));
        verify::Batch::default().check(seed, &plan);
    }
}
