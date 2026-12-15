use super::*;
use land::{CLEAR, GRADE, span};
use wire::{Block, inlet, stream};

struct Study<F> {
    ground: F,
    blocks: Vec<Block>,
}

impl<F: Fn(P) -> Option<f32>> Land for Study<F> {
    fn dry(&self, q: P) -> Option<f32> {
        (self.ground)(q)
    }
    fn drag(&self, _: P) -> f32 {
        0.
    }
    fn blocks(&self) -> &[Block] {
        &self.blocks
    }
}

fn study<F: Fn(P) -> Option<f32>>(ground: F) -> Study<F> {
    Study {
        ground,
        blocks: Vec::new(),
    }
}

fn plan_study(land: &impl Land, a: P, b: P) -> Network {
    let mut survey = Survey::new(land, a, b, region::STEP);
    let road = survey.route(land, Traffic::Goods).unwrap();
    let journey = measure(land, &road).unwrap();
    Network {
        road,
        journey,
        short: None,
        work: None,
    }
}

#[test]
fn closing_only_the_low_pass_redirects_traffic_and_wear() {
    let (a, b) = (p(0., -31.), p(0., 31.));
    let mut land = study(|q| Some(0.045 * q.z + 0.002 * q.x * q.x));
    let rock = |left: f32, right: f32| Block {
        center: p((left + right) * 0.5, 0.),
        half: p((right - left) * 0.5, 1.2),
        top: 4.,
    };
    land.blocks
        .extend([rock(-60., -4.), rock(4., 14.), rock(22., 60.)]);
    let open = plan_study(&land, a, b);
    let checkpoint = encode(&land, &open);
    let saddle = p(0., 0.);
    assert!(nearest(&open.road, saddle).1 < 1.);
    land.blocks.push(rock(-4., 4.));
    assert!(measure(&land, &open.road).is_none());
    let detour = plan_study(&land, a, b);
    assert!(nearest(&detour.road, saddle).1 > 9.);
    assert!(nearest(&detour.road, p(18., 0.)).1 < 12.);
    assert!(detour.journey.effort > open.journey.effort);
    assert_ne!(checkpoint, encode(&land, &detour));
    println!("pass open {:?}, closed {:?}", open.journey, detour.journey);
    land.blocks.pop();
    assert_eq!(checkpoint, encode(&land, &plan_study(&land, a, b)));
}

#[test]
fn reject_bad_support_between_good_endpoints_and_at_the_shoulder() {
    let (a, b) = (p(0., -4.), p(0., 4.));
    let walk = |h: fn(P) -> Option<f32>| span(&study(h), a, b);
    assert!(walk(|q| Some(0.42 * q.z)).is_some());
    assert!(walk(|q| Some(0.51 * q.z)).is_none());
    assert!(walk(|q| Some(0.6 * q.x)).is_none());
    assert!(walk(|q| Some(if q.z.abs() < 0.3 { 0.08 } else { 0. })).is_none());
    assert!(walk(|q| (q.z.abs() > 0.2 || q.x < 0.5).then_some(0.)).is_none());
    let mut land = study(|_| Some(0.));
    let mut wall = Block {
        center: p(CLEAR, 0.061),
        half: p(0.02, 0.001),
        top: 1.,
    };
    land.blocks.push(wall);
    assert!(span(&land, a, b).is_none());
    wall.center.x += 0.04;
    land.blocks[0] = wall;
    assert!(span(&land, a, b).is_some());
}

#[test]
fn an_unladen_shortcut_must_pay_for_its_steeper_grade() {
    let (a, b) = (p(0., -14.), p(0., 14.));
    let traverse = [a, p(7., -7.), p(14., 0.), p(7., 7.), b];
    let direct = [a, p(0., -7.), p(0., 0.), p(0., 7.), b];
    let hill = study(|q| Some(0.44 * q.z));
    let way = shortcut(&hill, &traverse, &direct).unwrap();
    assert_eq!((way.from, way.to), (0, Some(4)));
    assert!(shortcut(&study(|_| Some(0.)), &traverse, &direct).is_none());
    let mut network = Network {
        road: traverse.into(),
        journey: measure(&hill, &traverse).unwrap(),
        short: None,
        work: None,
    };
    let before = marks(&hill, &network);
    network.short = Some(way);
    let after = marks(&hill, &network);
    assert!(before[0][2].1[0] > after[0][2].1[0]);
    assert!(after[0][2].1[0] > after[1][2].1[0]);
    assert!(after[0][2].1[1] > after[1][2].1[1]);
    assert_eq!(before[0][0], after[0][0]);
}

#[test]
fn independent_unbaked_catchments_route_around_the_water() {
    // Use all 64 bits here. Asking the release for a new seed alone would
    // only exercise the modulo mapping to the existing 32 pages.
    for seed in [6_182_856_564_822_687_579, 16_662_648_413_935_325_156] {
        let shift = (stream(seed, 1) % 1000) as f32 * 0.01 - 5.;
        let pool = p(shift, (stream(seed, 2) % 11) as f32 - 5.);
        let radius = 7. + (stream(seed, 3) % 4) as f32;
        let land =
            study(|q| (q.dist(pool) > radius).then_some(0.08 * q.z + (q.x * 0.18 + shift).sin()));
        let (a, b) = (p(-1.25, -34.5), p(1.75, 35.5));
        assert!(span(&land, a, b).is_none());
        let detour = plan_study(&land, a, b);
        assert!(nearest(&detour.road, pool).1.sqrt() > radius + 0.3);
        assert_eq!(detour.road.first(), Some(&a));
        assert_eq!(detour.road.last(), Some(&b));
        assert!(detour.journey.grade <= GRADE);
        println!(
            "independent seed {seed}, pool {pool:?}, {:?}",
            detour.journey
        );
    }
}

#[test]
fn a_distant_pass_can_be_the_only_dry_crossing() {
    let (a, b) = (p(0., -30.), p(0., 30.));
    let mut land = study(|_| Some(0.));
    land.blocks.push(Block {
        center: p(-10., 0.),
        half: p(52., 1.),
        top: 5.,
    });
    let mut near = Survey::new(&land, a, b, region::STEP);
    assert!(near.route(&land, Traffic::Goods).is_none());
    let road = freight(&land, a, b)
        .expect("pass beyond the local horizon")
        .1;
    assert!(road.iter().any(|q| q.x > 42. + CLEAR));
    assert!(measure(&land, &road).is_some());
}

#[test]
#[ignore = "extended all-page survey and byte replay, run optimized"]
fn every_trade_cycle_on_the_release_replays() {
    for seed in 0..valley::PAGES as u64 {
        let land = Island::new(seed);
        let network = plan(&land).unwrap_or_else(|| panic!("disconnected page {seed}"));
        assert_eq!(network.road.first().unwrap(), &inlet::site(seed).exit);
        assert_eq!(
            network.road.last().unwrap(),
            &(valley::gates(seed)[0].center - p(0., 3.))
        );
        for path in marks(&land, &network) {
            let points: Vec<_> = path.iter().rev().map(|x| x.0).collect();
            assert!(
                measure(&land, &points).is_some(),
                "return blocked on page {seed}"
            );
        }
        let alias = Island::new(seed + valley::PAGES as u64);
        assert_eq!(
            encode(&land, &network),
            encode(&alias, &plan(&alias).unwrap()),
            "page {seed}"
        );
    }
}
