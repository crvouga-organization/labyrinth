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
#[ignore = "extended survey of histories outside the release pages"]
fn fresh_histories() {
    let land = Land::survey();
    let mut batch = verify::Batch::default();
    for history in 0..128 {
        let seed = stream(0x7368_6f61_6c73, history);
        let plan = settle::grow(&land, seed);
        batch.check(&land, seed, &plan);
    }
}
