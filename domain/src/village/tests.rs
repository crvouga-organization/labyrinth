use super::*;
use crate::{Rules, flock::Flock, layout};

fn market_pair(half_gap: f32) -> (Layout, Village, usize, usize) {
    let seed = 7;
    let map = layout(seed, Rules::load());
    let mut village = Village::new(seed);
    let paths = streets(seed);
    let at = paths.destination(MARKET);
    let front = (inlet::site(seed).market - at).unit();
    let along = p(front.z, -front.x);
    // The people who deliver meal and collect it for the inn depend on
    // occupied trades. Place one of each within reach of this counter.
    let worker = |id: usize, outlet| {
        let trade = Trade::at(paths, id);
        trade.capacity >= 4
            && trade.workplaces.contains(&MARKET)
            && trade.workplaces.contains(&outlet)
    };
    let porter = (0..RESIDENTS).find(|&id| worker(id, MILL)).unwrap();
    let shopper = (porter + 1..RESIDENTS).find(|&id| worker(id, INN)).unwrap();
    for (id, side) in [(porter, half_gap), (shopper, -half_gap)] {
        let pos = at + along * side;
        assert!(walking::traverse(paths, &map, at, pos));
        let r = &mut village.people[id];
        r.body.pos = pos;
        r.body.y = port::floor(seed, pos);
        r.body.yaw = front.yaw();
        r.job = Job::Tend;
        let m = &mut village.minds[id];
        m.goal = MARKET as u8;
        m.work = 0;
    }
    village.stores.quantities[MARKET] = [0; 4];
    (map, village, porter, shopper)
}

#[test]
fn an_empty_stall_is_worth_waiting_at_when_a_basket_is_arriving() {
    use provisions::Goods::Meal;
    let (map, mut village, porter, shopper) = market_pair(0.54);
    village.minds[porter].work = HZ as u16;
    let snapshot = serde_json::to_vec(&village).unwrap();
    for kg in [0, 4] {
        let mut village: Village = serde_json::from_slice(&snapshot).unwrap();
        let mut view = View::default();
        village.minds[porter].load = (kg > 0).then_some(Load {
            goods: Meal,
            kg,
            destination: MARKET as u8,
        });
        village.people[porter].load_kg = kg;
        for _ in 0..=HZ {
            view.tick += 1;
            view.clock += 1;
            village.step(&map, &view, [false; MAX]);
            if kg == 0 {
                assert_eq!(village.minds[shopper].trips, 1);
                assert_eq!(village.people[shopper].load_kg, 0);
                break;
            }
            if view.clock <= HZ {
                assert_eq!(village.minds[shopper].trips, 0);
                assert_eq!(village.people[shopper].load_kg, 0);
            }
            if view.clock == HZ {
                let watching = village.people[shopper].body;
                let toward = (village.people[porter].body.pos - watching.pos).unit();
                assert!(toward.dot(forward(watching.yaw)) > 0.95);
            }
        }
        if kg > 0 {
            let collected = village.minds[shopper].load.unwrap();
            assert_eq!(collected.goods, Meal);
            assert_eq!(collected.destination as usize, INN);
            assert_eq!(collected.kg, kg);
            assert_eq!(village.people[porter].load_kg, 0);
            assert_eq!(village.stores.quantities[MARKET][Meal as usize], 0);
        }
    }
}

#[test]
fn a_blocked_handoff_keeps_the_load_until_the_counter_reopens() {
    use provisions::Goods::Meal;
    let (map, mut start, porter, shopper) = market_pair(0.54);
    let at = streets(map.seed).destination(MARKET);
    let from = start.people[porter].body.pos;
    start.minds[porter].load = Some(Load {
        goods: Meal,
        kg: 4,
        destination: MARKET as u8,
    });
    start.people[porter].load_kg = 4;

    // Block just the landing spot, then just the last part of the reach.
    // In both cases the workers can see over the obstruction and stand clear.
    for center in [at, at + (from - at).unit() * 0.08] {
        let mut blocked = map.clone();
        blocked.blocks.push(Block {
            center,
            half: p(0.055, 0.055),
            top: port::floor(map.seed, center) + 1.,
        });
        let mut village = start.clone();
        let mut v = View {
            tick: 1,
            clock: 1,
            ..Default::default()
        };
        assert!(blocked.visible(from, at, &v, 1.45));
        for id in [porter, shopper] {
            let q = village.people[id].body.pos;
            assert!(walking::traverse(streets(map.seed), &blocked, q, q));
        }
        let events = village.step(&blocked, &v, [false; MAX]);
        assert_eq!(events[porter].spill_g, 0);
        assert_eq!(village.people[porter].load_kg, 4);
        assert_eq!(village.people[shopper].load_kg, 0);
        assert_eq!(village.stores.quantities[MARKET], [0; 4]);
        assert_eq!(village.minds[porter].trips, 0);
        assert_eq!(village.minds[shopper].trips, 0);

        let checkpoint = serde_json::to_vec(&village).unwrap();
        let mut resumed: Village = serde_json::from_slice(&checkpoint).unwrap();
        v.tick += 1;
        v.clock += 1;
        for branch in [&mut village, &mut resumed] {
            let events = branch.step(&map, &v, [false; MAX]);
            assert_eq!(events[porter].spill_g, 12);
            assert_eq!(branch.people[porter].load_kg, 0);
            assert_eq!(branch.people[shopper].load_kg, 4);
            assert_eq!(
                branch.minds[shopper].load.unwrap().destination as usize,
                INN
            );
            assert_eq!(branch.stores.quantities[MARKET], [0; 4]);
        }
        assert_eq!(
            serde_json::to_vec(&village).unwrap(),
            serde_json::to_vec(&resumed).unwrap()
        );
    }
}

#[test]
fn close_pickup_preserves_body_clearance_as_the_carrier_leaves() {
    use provisions::Goods::Meal;
    // A neighbour stays at the same worksite while the collector picks up
    // a load. The extra carrying margin cannot appear in a single tick.
    let (map, mut village, porter, shopper) = market_pair(walking::SPACE * 0.5);
    village.minds[porter].work = (5 * HZ) as u16;
    village.stores.quantities[MARKET][Meal as usize] = 4;
    let mut v = View::default();
    let mut closest = f32::INFINITY;
    let loaded = walking::SPACE + walking::LOAD_MARGIN;
    for tick in 1..=5 * HZ {
        v.tick = u64::from(tick);
        v.clock = tick;
        let before = village.people[shopper].body.pos;
        village.step(&map, &v, [false; MAX]);
        let carrier = village.people[shopper];
        let gap = carrier.body.pos.dist(village.people[porter].body.pos);
        closest = closest.min(gap);
        assert!(
            gap >= 2. * walking::RADIUS,
            "body contact at tick {tick}, gap {gap}"
        );
        assert!(carrier.body.pos.dist(before) * (HZ as f32) < 1.75);
        assert_eq!(carrier.load_kg, 4);
        if tick == 1 {
            assert_eq!(carrier.body.pos, before);
            assert!((gap - walking::SPACE).abs() < 0.0001);
        } else if gap >= loaded {
            eprintln!("closest pair {closest:.4} m, carrying clearance at tick {tick}");
            return;
        }
    }
    panic!("carrier never regained the load margin, closest pair {closest:.4} m");
}

#[test]
fn only_a_ripe_field_sends_a_loaded_basket_back_to_the_mill() {
    assert!(compare_field(7).is_some());
}

fn compare_field(seed: u64) -> Option<u32> {
    use haul::Trip;
    let map = layout(seed, Rules::load());
    let path = streets(seed);
    let mut village = Village::new(seed);
    let mut v = View {
        doors: [valley::LIFT; valley::DRIVES],
        crop: DAY as u16,
        ..Default::default()
    };
    let id = loop {
        v.tick += 1;
        v.clock += 1;
        village.step(&map, &v, [false; MAX]);
        if let Some(id) = village
            .minds
            .iter()
            .position(|m| matches!(m.trip, Some(Trip::Out(_) | Trip::Field(_))))
        {
            break id;
        }
        if v.clock >= DUSK {
            assert!(
                !village.stores.basket_away,
                "basket stuck in town on {seed}"
            );
            // A well-supplied mill need never send a basket. Report that
            // observation too, without compelling a trip on every page.
            let stock = village.stores.quantities[MILL];
            println!(
                "seed {seed} no field departure, {} kg grain at dusk",
                stock[provisions::Goods::Grain as usize]
            );
            return None;
        }
    };

    // Both carriers have left town with the very same knowledge. Only the
    // condition of the standing crop at the end of the track changes.
    let snapshot = serde_json::to_vec(&village).unwrap();
    let mut latest = 0;
    for ripe in [false, true] {
        let mut village: Village = serde_json::from_slice(&snapshot).unwrap();
        let mut view = v.clone();
        if !ripe {
            view.crop = 0;
        }
        let mut visited = false;
        let mut cut = false;
        let mut carried = false;
        let grain = if ripe {
            Trade::at(path, id).capacity
        } else {
            0
        };
        while village.stores.basket_away {
            assert!(
                view.clock < DUSK,
                "basket stranded on {seed} at {:?}",
                village.people[id]
            );
            view.clock += 1;
            view.tick += 1;
            let delivery = village.step(&map, &view, [false; MAX])[id];
            let r = village.people[id];
            assert_eq!(r.body.y, port::floor(seed, r.body.pos));
            let distance = r.body.pos.dist(haven::site(seed).farm);
            visited |= distance < 1.;
            if r.job == Job::Tend && distance < 1. {
                assert!(village.cutting());
                cut = true;
                // The authority owns crop depletion. Feed back its completed
                // cut here. The sim test exercises the real cutting duration.
                view.crop = 0;
            }
            if matches!(village.minds[id].trip, Some(Trip::Back(_)))
                || matches!(village.minds[id].trip,Some(Trip::Field(s)) if s.heading_home())
            {
                assert!(visited);
                assert_eq!(r.load_kg, grain);
                carried |= r.load_kg > 0;
            }
            if !village.stores.basket_away {
                assert!(r.body.pos.dist(path.destination(MILL)) < 1.);
                assert_eq!(delivery.spill_g, u16::from(grain) * 3);
            }
        }
        assert!(visited);
        assert_eq!((cut, carried), (ripe, ripe));
        latest = latest.max(view.clock);
    }
    Some(latest)
}

fn sample() -> impl Iterator<Item = u64> {
    wire::worlds::installed().iter().copied()
}

#[test]
#[ignore = "two field trips and the return to the mill on every page"]
fn field_sweep() {
    let mut visits = 0;
    let mut latest = (0, 0);
    for seed in sample() {
        if let Some(tick) = compare_field(seed) {
            visits += 1;
            latest = latest.max((tick, seed));
        }
    }
    assert!(visits > 0);
    println!(
        "{visits} departures, last basket returned at tick {} on seed {}",
        latest.0, latest.1
    );
}

#[derive(Debug, Default)]
struct Count {
    closest_mm: u32,
    shoulder_contacts: u32,
    backsteps: u32,
    visits: [u32; RESIDENTS],
    farm: [bool; RESIDENTS],
    start: u32,
    blocks: [u16; RESIDENTS],
    waves: u32,
    replies: u32,
    waits: u32,
    unloads: u32,
    grams: u32,
    fed_ticks: u32,
    loads: u32,
    meals: u32,
}

fn watch(seed: u64, barricade: Option<bool>, seconds: u32) -> Count {
    let mut map = layout(seed, Rules::load());
    let streets = streets(seed);
    let market = streets.destination(MARKET);
    let barrier = Block {
        center: market,
        half: p(0.65, 0.65),
        top: 100.,
    };
    let mut flock = Flock::new(seed);
    let mut village = Village::new(seed);
    let mut v = View {
        doors: [valley::LIFT; valley::DRIVES],
        ..View::default()
    };
    if let Some(close) = barricade {
        // Start paired observations at the first safe opportunity to close
        // the stall. A delivery made while the apron is still occupied
        // belongs to the common history of both branches.
        while village
            .people()
            .iter()
            .any(|r| barrier.contains(r.body.pos, 0.27))
            || flock.birds().iter().any(|b| barrier.contains(b.pos, 0.15))
        {
            assert!(v.clock < 120 * HZ, "market stayed occupied for two minutes");
            v.tick += 1;
            v.clock += 1;
            for delivery in village.step(&map, &v, [false; MAX]) {
                if delivery.spill_g > 0 {
                    flock.spill(delivery.at, delivery.spill_g);
                }
            }
            flock.step(&map, &v, &village.people(), [false; MAX]);
        }
        if close {
            map.blocks.push(barrier);
        }
    }
    // Record only exchanges at a counter, never a scripted itinerary.
    // This observer cannot change demand, a destination or anyone's senses.
    let trace = std::env::var("LAB_TRADE_TRACE")
        .ok()
        .and_then(|s| s.parse::<u64>().ok())
        == Some(seed);
    if trace {
        println!("port {seed} opening stock {:?}", village.stores.quantities);
        for (id, m) in village.minds.iter().enumerate() {
            let job = Trade::at(streets, id);
            println!(
                "worker {id} {:?} carries {} kg, starts at {} for {:?}",
                streets.household(id).map(|h| h.work),
                job.capacity,
                m.goal,
                job.workplaces
            );
        }
    }
    let meals_before = village.stores.eaten_kg;
    let mut count = Count {
        closest_mm: u32::MAX,
        start: v.clock,
        ..Default::default()
    };
    for _ in 0..HZ * seconds {
        v.tick += 1;
        v.clock += 1;
        let before = village.people();
        let trips = village.minds.each_ref().map(|m| m.trips);
        let stops = trace.then(|| village.minds.each_ref().map(|m| (m.goal, m.load)));
        for delivery in village.step(&map, &v, [false; MAX]) {
            if delivery.spill_g > 0 {
                flock.spill(delivery.at, delivery.spill_g);
                if delivery.at.dist(market) < 1. {
                    count.unloads += 1;
                    count.grams += u32::from(delivery.spill_g);
                }
            }
        }
        let people = village.people();
        flock.step(&map, &v, &people, [false; MAX]);
        count.fed_ticks += flock
            .feeding()
            .filter(|bird| bird.pos.dist(market) < 2.5)
            .count() as u32;
        for (i, r) in people.iter().enumerate() {
            let a = r.body;
            for other in &people[..i] {
                let d = a.pos.dist(other.body.pos);
                count.closest_mm = count.closest_mm.min((d * 1000.).round() as u32);
                count.shoulder_contacts += u32::from(d < 2. * walking::RADIUS);
            }
            if a.moving && forward(a.yaw).dot(a.pos - before[i].body.pos) < -0.001 {
                count.backsteps += 1;
            }
            assert!(
                a.pos.dist(before[i].body.pos) * (HZ as f32) < 1.75,
                "teleport {seed} {i}"
            );
            let personal =
                village.minds[i].trip == Some(haul::Trip::Threshold) || r.job == Job::Sleep;
            let h = dwelling(seed, i);
            assert_eq!(
                a.y,
                if personal {
                    h.height(seed, a.pos)
                } else {
                    port::floor(seed, a.pos)
                }
            );
            if personal {
                assert!(
                    h.depth(a.pos) >= h.depth(h.approach) - 0.3
                        && h.depth(a.pos) <= h.depth(h.bed) + 0.1
                );
                assert!(
                    h.across(a.pos).abs() + walking::RADIUS < Dwelling::HALF_OPENING
                        || h.depth(a.pos) < -0.35
                );
            }
            if barricade != Some(true) {
                assert!(
                    !map.blocks.iter().any(|b| b.contains(a.pos, 0.252)
                        && !(personal && b.center == terrain::plots(seed)[h.plot].center)),
                    "clipped {seed} {i} {:?}",
                    a.pos
                );
            }
            if before[i].job != r.job && r.job == Job::Greet {
                count.waves += 1;
                if before.iter().enumerate().any(|(j, p)| {
                    p.job == Job::Greet
                        && village.minds[i].attention.dist(p.body.pos) < 0.25
                        && village.minds[j].attention.dist(a.pos) < 0.25
                }) {
                    count.replies += 1;
                }
            }
            if before[i].job != Job::Rest
                && r.job == Job::Rest
                && matches!(village.minds[i].goal as usize, MARKET | INN)
            {
                count.waits += 1;
            }
            if r.job == Job::Tend
                && before[i].job != Job::Tend
                && matches!(village.minds[i].trip, Some(haul::Trip::Field(_)))
                && a.pos.dist(haven::site(seed).farm) >= 1.
            {
                count.visits[i] += 1;
            }
            if village.minds[i].trips != trips[i] {
                count.visits[i] += 1;
                if let Some(stops) = stops {
                    let (stop, inventory) = stops[i];
                    println!(
                        "trade tick={} worker={} at={} next={} in={inventory:?} out={:?} stock={:?} away={:?}",
                        v.tick,
                        i,
                        stop,
                        village.minds[i].goal,
                        village.minds[i].load,
                        village.stores.quantities[stop as usize],
                        village.minds[i].trip
                    );
                }
                if r.load_kg > 0 {
                    count.loads += 1;
                }
            }
            // The upland field has no shop counter. Count its visit at
            // the crop itself, never on departure from town.
            if !count.farm[i]
                && village.minds[i].trip.is_some_and(haul::Trip::on_track)
                && a.pos.dist(haven::site(seed).farm) < 1.
            {
                count.farm[i] = true;
                count.visits[i] += 1;
            }
            count.blocks[i] = count.blocks[i].max(village.minds[i].blocked);
        }
    }
    count.meals = village.stores.eaten_kg - meals_before;
    count
}

#[test]
fn market_supply_changes_the_flock_and_the_inns_meals() {
    let stocked = watch(7, Some(false), 300);
    let closed = watch(7, Some(true), 300);
    assert_eq!(stocked.start, closed.start);
    assert!(stocked.visits.iter().all(|&n| n >= 2), "{stocked:?}");
    println!("five minutes with open stall {stocked:?}, barricade {closed:?}");
    for observation in [&stocked, &closed] {
        assert_eq!(observation.shoulder_contacts, 0);
        assert_eq!(observation.backsteps, 0);
    }
    assert!(stocked.waves >= 12 && stocked.replies >= 2);
    assert!(stocked.unloads >= 2 && stocked.grams >= 12 && stocked.loads > 6);
    assert_eq!(closed.grams, 0);
    assert!(stocked.fed_ticks > closed.fed_ticks + 10 * HZ);
    assert!(stocked.meals > closed.meals);
}

#[test]
#[ignore = "five minutes of the whole port on every page"]
fn settlement_sweep() {
    let mut worst = (u32::MAX, 0);
    let mut stalls = Vec::new();
    let mut few = Vec::new();
    let mut closest = (u32::MAX, 0);
    let mut longest = (0, 0, 0);
    let mut waits = 0;
    for seed in sample() {
        let out = watch(seed, None, 300);
        waits += out.waits;
        worst = worst.min((out.unloads, seed));
        closest = closest.min((out.closest_mm, seed));
        if out.visits.iter().any(|&n| n < 2) || out.unloads == 0 || out.meals == 0 {
            few.push((seed, out.visits, out.unloads, out.meals));
        }
        for (i, &delay) in out.blocks.iter().enumerate() {
            longest = longest.max((delay, seed, i));
            if delay >= 2 * HZ as u16 {
                stalls.push((seed, i, delay));
            }
        }
        assert_eq!(
            (out.shoulder_contacts, out.backsteps),
            (0, 0),
            "seed {seed}"
        );
    }
    println!(
        "fewest deliveries {worst:?}, closest pair (mm, seed) {closest:?}, longest stop (ticks, seed, worker) {longest:?}, waits {waits}"
    );
    assert!(waits > 0);
    assert!(
        few.is_empty() && stalls.is_empty(),
        "shortfalls {few:?}, stalls {stalls:?}"
    );
}

#[test]
fn a_visible_unclaimed_object_can_change_a_residents_plans() {
    let map = layout(7, Rules::load());
    let mut workers = Village::on_street(7);
    let paths = streets(7);
    let mut v = View::default();
    let thief = workers.people[5];
    let aim = paths.lead(thief.body.pos, QUAY).unwrap();
    let pos = thief.body.pos + (aim - thief.body.pos).unit() * 0.82;
    workers.people[5].body.yaw = (pos - thief.body.pos).yaw();
    v.cargo.item = Actor {
        alive: true,
        pos,
        y: port::floor(7, pos),
        ..Default::default()
    };
    let mut obstructed = layout(7, Rules::load());
    obstructed.blocks.push(Block {
        center: (thief.body.pos + pos) * 0.5,
        half: p(0.08, 0.08),
        top: 100.,
    });
    let mut hidden: Village =
        serde_json::from_slice(&serde_json::to_vec(&workers).unwrap()).unwrap();
    for _ in 0..HZ {
        v.tick += 1;
        workers.step(&map, &v, [false; MAX]);
        hidden.step(&obstructed, &v, [false; MAX]);
        assert_eq!(hidden.claimant(&obstructed, &v), None);
        if workers.claimant(&map, &v).is_some() {
            break;
        }
    }
    let worker = workers.people[5];
    assert_eq!(workers.claimant(&map, &v), Some(5));
    assert!(harbor::reachable(&map, &v, worker.body, v.cargo.item, 0.98));
    assert_eq!(hidden.minds[5].last_object, None);
    v.cargo.grip = Grip::Player(0);
    assert_eq!(workers.claimant(&map, &v), None);
}
