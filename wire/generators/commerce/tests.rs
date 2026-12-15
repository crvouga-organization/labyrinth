use super::*;
use wire::{
    biome,
    commerce::{self, Ledger, YEARS},
    harbor, inlet, lanes, port, stream,
};

#[test]
fn every_resident_seller_can_walk_both_ways_from_the_correct_door() {
    let mut steepest = (0., 0);
    for &seed in worlds::installed() {
        let access = Access::survey(seed);
        let offer = commerce::site(seed);
        let duty = route::assign(&access, offer);
        let walk = commerce::to_counter(seed);
        assert_eq!(duty.attendant, commerce::attendant(seed));
        assert_eq!(duty.walk, walk, "rebake the counter walk on {seed}");
        if offer.channel == Channel::Boat || offer.abandoned {
            assert!(duty.attendant.is_none() && walk.is_empty());
            continue;
        }
        let id = duty.attendant.unwrap();
        assert_ne!(id, wire::husbandry::site(seed).farmer);
        assert_eq!(walk.first(), Some(&lanes::dwelling(seed, id).approach));
        assert_eq!(walk.last(), Some(&offer.point));
        let table = offer.counter().unwrap();
        assert!(
            access
                .frontage()
                .fits(&access, table, offer.point, offer.stand)
        );
        for pair in town::route(seed).windows(2) {
            let turn = harbor::HANDS.hypot(0.19) + harbor::RADIUS;
            assert!(!table.blocks(pair[0], pair[1], turn));
            assert!(!table.blocks(pair[1], pair[0], turn));
        }
        assert!(table.blocks(offer.point, offer.stand, 0.));
        for goal in 0..lanes::GOALS {
            let q = access.streets.destination(goal);
            assert!(
                !table.blocks(q, q, route::RADIUS),
                "blocked goal {goal} on {seed}"
            );
        }
        let slabs = [harbor::pier(seed), town::bridge(seed)];
        for edge in walk.windows(2) {
            let (a, b) = (edge[0], edge[1]);
            let ha = port::floor(seed, a);
            let hb = port::floor(seed, b);
            let deck = |q, h| slabs.iter().any(|d| d.contains(q, 0.) && d.top == h);
            let grade = (ha - hb).abs() / a.dist(b);
            assert!(grade <= 0.71 && a.dist(b) <= lanes::STEP * 2_f32.sqrt());
            assert!(deck(a, ha) == deck(b, hb) || (ha - hb).abs() <= 0.28);
            assert!(!table.blocks(a, b, route::RADIUS) && !table.blocks(b, a, route::RADIUS));
            if grade > steepest.0 {
                steepest = (grade, seed);
            }
            for i in 0..=8 {
                let q = a + (b - a) * (i as f32 / 8.);
                assert!(access.streets.clear(q));
                assert!(
                    !access
                        .map
                        .blocks
                        .iter()
                        .any(|b| b.contains(q, route::RADIUS))
                );
            }
        }
    }
    println!("steepest seller walk (grade, island)={steepest:?}");
}

#[test]
fn every_installed_offer_has_a_connected_customer_and_fits_its_berth() {
    let mut farthest = (0., 0);
    for &seed in worlds::installed() {
        let access = Access::survey(seed);
        let offer = compile(seed, &access, u16::MAX);
        assert_eq!(
            offer,
            *commerce::site(seed),
            "rebake trading history {seed}"
        );
        let streets = access.streets;
        let start = streets.grid.cell(offer.stand).unwrap();
        let end = streets.next(start, lanes::QUAY, streets.grid.cells());
        assert_eq!(streets.grid.position(end), streets.destination(lanes::QUAY));
        assert!(access.map.clear_at(offer.stand, offer.point, 0., 0.70));
        let floor = port::floor(seed, offer.stand);
        let top = if let Some(b) = offer.hull {
            assert_eq!(offer.channel, Channel::Boat);
            assert!(harbor::pier(seed).contains(offer.stand, -0.35));
            assert_eq!(floor, harbor::DECK);
            assert!(access::approach_depth(seed, b) >= access::MIN_DEPTH);
            assert!((b.center.x - harbor::berth(seed).x).abs() > b.half.x + harbor::HALF.x);
            b.top
        } else {
            assert!(streets.clear(offer.point));
            assert_ne!(offer.channel, Channel::Boat);
            port::floor(seed, offer.point)
        };
        let reach = offer
            .stand
            .dist(offer.point)
            .hypot(floor + 0.8 - top - harbor::HALF_HEIGHT);
        assert!(reach < harbor::REACH && offer.provisions >= wire::MAX as u16);
        if reach > farthest.0 {
            farthest = (reach, seed);
        }
    }
    println!("longest counter reach {farthest:?} m, island ID");
}

#[test]
fn embargo_changes_lean_years_without_moving_the_port() {
    let mut affected = 0;
    let mut spared = 0;
    let mut worst = (0, 0);
    for &seed in worlds::installed() {
        let frame = inlet::frame(seed);
        let coast = inlet::site(seed);
        let road = town::route(seed).to_vec();
        let access = Access::survey(seed);
        let normal = compile(seed, &access, u16::MAX);
        let closed = compile(seed, &access, 0);
        assert_eq!(inlet::frame(seed), frame);
        assert_eq!(inlet::site(seed), coast);
        assert_eq!(town::route(seed), &road[..]);
        let a = normal.ledger;
        let b = closed.ledger;
        assert_eq!(a.haul_m, b.haul_m);
        assert_eq!(
            (a.fertility, a.moisture, a.flood, a.exposure),
            (b.fertility, b.moisture, b.flood, b.exposure)
        );
        assert_eq!(
            (a.demand, a.households, a.trade, a.orders),
            (b.demand, b.households, b.trade, b.orders)
        );
        let mut losses = 0;
        for (good, bad) in a.recent().iter().zip(b.recent()) {
            assert_eq!(
                (good.rain, good.storm, good.catch, good.harvest),
                (bad.rain, bad.storm, bad.catch, bad.harvest)
            );
            assert_eq!(bad.imports, 0);
            assert_eq!(bad.shortfall, good.shortfall + good.imports);
            losses += good.imports;
        }
        if losses > 0 {
            affected += 1;
            worst = worst.max((losses, seed));
        } else {
            spared += 1;
            assert_eq!(
                (normal.channel, normal.point, normal.stand),
                (closed.channel, closed.point, closed.stand)
            );
        }
    }
    println!(
        "import closure affected {affected}, spared {spared}, worst lost sacks and island {worst:?}"
    );
    assert!(affected > 0 && spared > 0);
}

#[test]
fn departure_needs_sustained_failure_and_preserves_visiting_supply() {
    let census = town::Generation::default();
    let opening = Ledger {
        demand: 24,
        households: 8,
        market_homes: 2,
        trade: 40,
        haul_m: 25,
        ..Ledger::default()
    };
    let climate = &biome::island(worlds::installed()[0]).climate;
    let relief = market::settle(11, climate, census, opening, u16::MAX);
    assert_eq!(relief.recent()[0].shortfall, 0);
    assert!(relief.years > format::FAILURE);
    let empty = market::settle(11, climate, census, opening, 0);
    assert_eq!(empty.years, format::FAILURE);
    assert_eq!(empty.failures, format::FAILURE);
    for (berth, channel) in [(false, Channel::Rover), (true, Channel::Boat)] {
        let (supplier, count, price) = market::outlet(&empty, berth);
        assert_eq!(supplier, channel);
        assert!(count as usize >= wire::MAX && (1..=5).contains(&price));
    }
}

#[test]
fn unseen_weather_histories_replay_on_the_same_census() {
    for &seed in worlds::installed() {
        let history = town::history(seed).unwrap();
        let opening = market::inherit(seed, history, Access::survey(seed).haul_m);
        let census = *history.generations.last().unwrap();
        let climate = &biome::island(seed).climate;
        let resolve = |key| market::settle(key, climate, census, opening, u16::MAX);
        let original = resolve(seed);
        let alternative = stream(seed, 0x7765_6174_6865_7201);
        let changed = resolve(alternative);
        assert_eq!(resolve(alternative), changed);
        assert_eq!(resolve(seed), original);
        assert_ne!(changed.recent(), original.recent());
        assert!(usize::from(changed.years) <= YEARS);
        assert_eq!(changed.opening_stores, original.opening_stores);
        assert_eq!(changed.exposure, original.exposure);
    }
}

#[test]
fn less_rain_on_the_same_lots_leaves_the_fleet_and_freight_walk_unchanged() {
    let mut damaged = 0;
    let mut failed = 0;
    for &seed in worlds::installed() {
        let history = town::history(seed).unwrap();
        let opening = market::inherit(seed, history, Access::survey(seed).haul_m);
        let census = *history.generations.last().unwrap();
        let climate = biome::island(seed).climate;
        let mut dry = climate;
        dry.rain_mm *= 0.5;
        dry.dry_month_mm *= 0.5;
        for month in &mut dry.months {
            month.rain_mm *= 0.5;
        }
        let original = market::settle(seed, &climate, census, opening, u16::MAX);
        let reduced = market::settle(seed, &dry, census, opening, u16::MAX);
        assert_eq!(original.haul_m, reduced.haul_m);
        assert_eq!(original.fertility, reduced.fertility);
        let mut lost = 0;
        for (a, b) in original.recent().iter().zip(reduced.recent()) {
            assert_eq!(
                (a.storm, a.capacity, a.catch),
                (b.storm, b.capacity, b.catch)
            );
            assert!(b.rain <= a.rain && b.harvest <= a.harvest);
            lost += a.harvest - b.harvest;
        }
        damaged += usize::from(lost > 0);
        failed +=
            usize::from(original.failures < format::FAILURE && reduced.failures == format::FAILURE);
    }
    println!(
        "halved rainfall reduced harvests on {damaged} islands and emptied {failed} more ports"
    );
    assert!(damaged > 0);
}
