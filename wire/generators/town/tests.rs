use super::*;

#[test]
fn landing_rise_shore_and_unseen_histories() {
    let land = Land::survey();
    verify::trunk(&land);
    assert!(land.level(BRIDGE) - land.level(START) > 5.);
    assert!(land.level(BRIDGE) > land.level(BRIDGE + p(2., 0.)) + 0.5);
    let east = land.level(p(BANK, LANDING.z));
    let west = land.level(p(-BANK, LANDING.z));
    assert!(east > west + 6.);
    let mut batch = verify::Batch::default();
    for seed in [7, 18_374_613, 958_318, u64::MAX] {
        let plan = settle::grow(&land, seed);
        batch.check(&land, seed, &plan);
    }
}

#[test]
fn repeat_a_page_then_block_the_only_bridge() {
    let land = Land::survey();
    let mut plan = settle::grow(&land, 7);
    let mut original = vec![];
    plan.write(7, &mut original);
    let mut replay = vec![];
    settle::grow(&land, 7).write(7, &mut replay);
    assert_eq!(blake3::hash(&original), blake3::hash(&replay));
    assert!(verify::reach(&land, &plan)[node(BRIDGE)]);
    plan.lots.push(Lot {
        block: rect(BRIDGE, p(1.5, 0.5)),
        door: BRIDGE,
    });
    assert!(!verify::reach(&land, &plan)[node(BRIDGE)]);
}

#[test]
fn the_same_walk_gets_wider_with_more_foot_traffic() {
    let land = Land::survey();
    let mut streets = Streets::new(&land);
    let path = streets.walk(&land, LANDING, START, None).unwrap();
    streets.use_path(&path, 1);
    let quiet = streets.wear(&land, &[]);
    streets.use_path(&path, 24);
    let busy = streets.wear(&land, &[]);
    let halfway = (LANDING + START) * 0.5;
    for offset in [0., 0.5, 1.] {
        let i = node(halfway + p(offset, 0.));
        assert!(quiet[i] < busy[i]);
    }
    assert_eq!(quiet[node(BRIDGE)], busy[node(BRIDGE)]);
}

#[test]
fn a_closed_frontage_redirects_a_walk_without_moving_either_end() {
    let land = Land::survey();
    let streets = Streets::new(&land);
    let crossing = || streets.walk(&land, LANDING, START, None).unwrap();
    let before = crossing();
    let closure = rect((LANDING + START) * 0.5, p(1., 0.25));
    let detour = streets.walk(&land, LANDING, START, Some(closure)).unwrap();
    assert_eq!(before.first(), detour.first());
    assert_eq!(before.last(), detour.last());
    assert!(detour.len() > before.len());
    assert!(detour.iter().all(|&i| !closure.contains(point(i), PAD)));
    assert_eq!(before, crossing());
}

#[test]
fn the_price_survey_and_walk_take_the_same_detour() {
    let land = Land::survey();
    let mut streets = Streets::new(&land);
    let inland = node(exit());
    let before = streets.effort(&land, LANDING);
    let direct = streets.walk(&land, LANDING, exit(), None).unwrap();
    streets.occupy(rect(BRIDGE, p(1.5, 0.5)));
    let blocked = streets.effort(&land, LANDING);
    // On unbuilt land a longer route around the west bank remains.
    let detour = streets.walk(&land, LANDING, exit(), None).unwrap();
    assert!(blocked[inland].is_finite() && blocked[inland] > before[inland]);
    assert!(detour.len() > direct.len());
    assert!(blocked[node(BRIDGE)].is_infinite());
    assert_eq!(blocked[node(START)], before[node(START)]);
    assert!(!detour.contains(&node(BRIDGE)));
}

#[test]
fn changing_the_landing_trade_changes_addresses_and_work_trips() {
    let land = Land::survey();
    // Hold the fleet size, survey, claim pool and all random streams fixed.
    let quay = settle::with_fleet(&land, 7, 6, 1);
    let beach = settle::with_fleet(&land, 7, 6, 5);
    let mut batch = verify::Batch::default();
    batch.check(&land, 7, &quay);
    batch.check(&land, 7, &beach);
    assert_eq!(
        quay.lots[terrain::MILL].door,
        beach.lots[terrain::MILL].door
    );
    assert!(quay.wear[node(LANDING)] > beach.wear[node(LANDING)]);
    assert!(beach.wear[node(land.beach)] > quay.wear[node(land.beach)]);
    let mut original = vec![];
    quay.write(7, &mut original);
    let mut replay = vec![];
    settle::with_fleet(&land, 7, 6, 1).write(7, &mut replay);
    assert_eq!(blake3::hash(&original), blake3::hash(&replay));
}

#[test]
#[ignore = "extended survey of histories outside the release pages"]
fn fresh_histories() {
    let land = Land::survey();
    let mut batch = verify::Batch::default();
    // Reserved before changing growth, in addition to the original sweep.
    let new = [
        3_713_780_960,
        3_169_386_620,
        358_106_219,
        2_219_242_856,
        938_193_357,
        3_763_417_167,
        1_912_498_555,
        2_497_350_516,
    ];
    for seed in (0..128).map(|i| stream(0x7368_6f61_6c73, i)).chain(new) {
        let plan = settle::grow(&land, seed);
        batch.check(&land, seed, &plan);
    }
    batch.compare_density();
}
