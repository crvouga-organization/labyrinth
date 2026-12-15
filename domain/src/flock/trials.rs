//! Headless observations. Only the test supplies events and counts visits.
use super::*;

fn checkpoint(flock: &Flock) -> Flock {
    let bytes = serde_json::to_vec(flock).unwrap();
    let restored = serde_json::from_slice(&bytes).unwrap();
    assert_eq!(bytes, serde_json::to_vec(&restored).unwrap());
    restored
}

fn advance(flock: &mut Flock, map: &Layout, v: &View) {
    flock.step(map, v, &[Resident::default(); RESIDENTS], [false; MAX]);
}

fn nearby(flock: &Flock, at: P) -> u32 {
    flock
        .birds
        .iter()
        .filter(|b| !b.airborne && b.pos.dist(at) < 1.25 && b.y == ground(b.pos.x, b.pos.z))
        .count() as u32
}

#[test]
fn unseen_grain_and_a_hidden_caller_cannot_change_a_search() {
    let mut map = crate::layout(7, crate::Rules::load());
    let at = market_lane() + p(0., 3.5);
    map.blocks.push(Block {
        center: market_lane() + p(0., 2.),
        half: p(12., 0.3),
        top: 12.,
    });
    let mut v = View::default();
    let mut quiet = Flock::new(map.seed);
    let mut busy = checkpoint(&quiet);
    busy.spill(at, 1);
    busy.spill(at + p(0., 100.), 2);
    v.players[0].online = true;
    v.players[0].body.pos = at;
    for _ in 0..30 * HZ {
        advance(&mut quiet, &map, &View::default());
        busy.step(&map, &v, &[Resident::default(); RESIDENTS], [true; MAX]);
    }
    assert_eq!(busy.grain_grams(), 3);
    assert_eq!(
        serde_json::to_vec(&quiet.birds).unwrap(),
        serde_json::to_vec(&busy.birds).unwrap()
    );
    assert_eq!(
        serde_json::to_vec(&quiet.habits).unwrap(),
        serde_json::to_vec(&busy.habits).unwrap()
    );
    map.blocks.pop();
    for _ in 0..60 * HZ {
        advance(&mut busy, &map, &View::default());
    }
    assert_eq!(busy.grain_grams(), 2, "only the nearby spill is reachable");
}

#[test]
fn a_call_interrupts_a_real_meal_and_the_alarm_survives_reload() {
    let map = crate::layout(7, crate::Rules::load());
    let at = market_lane();
    let mut quiet = Flock::new(map.seed);
    quiet.spill(at, 6);
    let mut v = View::default();
    v.players[0].online = true;
    v.players[0].body.pos = at + p(0., -3.);
    for _ in 0..60 * HZ {
        advance(&mut quiet, &map, &v);
        if quiet.habits.iter().filter(|h| h.appetite.feeding).count() >= 2 {
            break;
        }
    }
    let diners: Vec<_> = (0..BIRDS)
        .filter(|&i| quiet.habits[i].appetite.feeding)
        .collect();
    assert!(diners.len() >= 2);
    let mut called = checkpoint(&quiet);
    called.step(&map, &v, &[Resident::default(); RESIDENTS], [true; MAX]);
    for i in diners {
        assert!(called.birds[i].airborne);
        assert!(!called.habits[i].appetite.feeding);
        assert!(called.birds[i].pos.dist(quiet.birds[i].pos) < 4. * DT);
    }
    let mut replay = checkpoint(&called);
    advance(&mut quiet, &map, &v);
    let mut visits = [0; 2];
    for i in 0..60 * HZ {
        for flock in [&mut quiet, &mut called, &mut replay] {
            advance(flock, &map, &v);
        }
        if i < 5 * HZ {
            visits[0] += nearby(&quiet, at);
            visits[1] += nearby(&called, at);
        }
    }
    println!("Grounded bird-ticks within 1.25 m over 5 s, quiet/call {visits:?}");
    assert!(visits[0] > visits[1] + HZ);
    assert!(
        called.grain_grams() < 6,
        "birds must return when the street clears"
    );
    assert_eq!(
        serde_json::to_vec(&called).unwrap(),
        serde_json::to_vec(&replay).unwrap()
    );
}

#[test]
fn a_worker_can_cover_one_spill_while_another_is_eaten() {
    let map = crate::layout(7, crate::Rules::load());
    let mut flock = Flock::new(map.seed);
    let mut people = [Resident::default(); RESIDENTS];
    let at = market_lane();
    people[0].body.pos = at;
    people[0].body.alive = true;
    flock.spill(at, 10);
    flock.spill(at + p(0., 4.), 1);
    for _ in 0..90 * HZ {
        flock.step(&map, &View::default(), &people, [false; MAX]);
        for (bird, habit) in flock.birds.iter().zip(&flock.habits) {
            assert!(!habit.appetite.feeding || bird.pos.dist(at) > food::REACH);
        }
    }
    assert_eq!(flock.grain_grams(), 10);
    people[0].body.alive = false;
    for _ in 0..60 * HZ {
        flock.step(&map, &View::default(), &people, [false; MAX]);
    }
    assert!(flock.grain_grams() < 10);
}

#[test]
fn old_checkpoints_retain_flights_but_cannot_invent_grain() {
    let map = crate::layout(7, crate::Rules::load());
    let mut flock = Flock::new(map.seed);
    let mut v = View::default();
    v.players[0].online = true;
    v.players[0].body.pos = market_lane();
    flock.step(&map, &v, &[Resident::default(); RESIDENTS], [true; MAX]);
    flock.spill(market_lane(), 10);
    let old = serde_json::to_vec(&LegacyFlock::from(&flock)).unwrap();
    let mut restored: Flock = serde_json::from_slice::<LegacyFlock>(&old).unwrap().into();
    assert_eq!(
        old,
        serde_json::to_vec(&LegacyFlock::from(&restored)).unwrap()
    );
    assert_eq!(restored.grain_grams(), 0);
    assert!(restored.birds.iter().all(|b| b.airborne));
    for _ in 0..5 * HZ {
        advance(&mut restored, &map, &View::default());
    }
    assert!(restored.birds.iter().all(|b| !b.airborne));
}

fn compare_deliveries(seed: u64) -> f32 {
    let map = crate::layout(seed, crate::Rules::load());
    let mut v = View::default();
    let mut blocked = Flock::new(seed);
    let at = market_lane() + p(0., 4.);
    blocked.spill(market_lane(), 1);
    for _ in 0..60 * HZ {
        advance(&mut blocked, &map, &v);
    }
    assert_eq!(blocked.grain_grams(), 0, "initial crumbs, seed {seed}");
    let mut supplied = checkpoint(&blocked);
    supplied.spill(at, 10);
    let mut visits = [0; 2];
    let mut depleted = None;
    let mut fed = [false; BIRDS];
    for _ in 0..300 * HZ {
        v.tick += 1;
        v.clock += 1;
        for (total, flock) in visits.iter_mut().zip([&mut blocked, &mut supplied]) {
            let previous = flock.birds();
            advance(flock, &map, &v);
            *total += nearby(flock, at);
            for (i, bird) in flock.birds.iter().enumerate() {
                assert!(bird.pos.dist(previous[i].pos) < 4. * DT);
                if !bird.airborne {
                    for (j, other) in flock.birds[..i].iter().enumerate() {
                        assert!(
                            other.airborne || bird.pos.dist(other.pos) >= FOOTPRINT,
                            "ground contact overlap on seed {seed}, tick {}, bird {i} {:?} -> {bird:?}, bird {j} {:?} -> {other:?}",
                            v.tick,
                            previous[i],
                            previous[j]
                        );
                    }
                }
                if flock.habits[i].appetite.feeding {
                    assert!(!bird.airborne && bird.pos.dist(at) <= food::REACH);
                    assert_eq!(bird.y, ground(bird.pos.x, bird.pos.z));
                    fed[i] = true;
                }
            }
        }
        if supplied.grain_grams() == 0 {
            depleted.get_or_insert((v.clock, visits[1]));
        }
    }
    let (at_tick, before) = depleted.expect("the supply must run out");
    let present = before as f32 / at_tick as f32;
    let gone = (visits[1] - before) as f32 / (v.clock - at_tick) as f32;
    let visits = visits.map(|n| n as f32 / HZ as f32);
    println!(
        "seed {seed}: grounded bird-seconds within 1.25 m, blocked/supplied {visits:?}, 10 g gone at {at_tick} ticks, occupancy {present:.2} -> {gone:.2}"
    );
    assert_eq!(blocked.grain_grams(), 0);
    assert!(visits[1] > visits[0] + 60., "seed {seed}");
    assert!(
        v.clock - at_tick >= 10 * HZ && gone < present * 0.5,
        "seed {seed}"
    );
    assert!(fed.iter().all(|&ate| ate), "seed {seed}: {fed:?}");

    // Full hunger must still permit searching, descending and feeding.
    blocked.spill(at, 1);
    for _ in 0..90 * HZ {
        advance(&mut blocked, &map, &v);
    }
    assert_eq!(blocked.grain_grams(), 0, "late delivery, seed {seed}");
    visits[1] - visits[0]
}

#[test]
fn five_minutes_after_a_missed_or_completed_delivery() {
    compare_deliveries(7);
}

#[test]
#[ignore = "extended survey of every compiled page and two unseen seeds"]
fn all_pages_and_fresh_seeds() {
    let mut results: Vec<_> = (0..valley::PAGES as u64)
        .chain([2_567_723_531, 144_887_796])
        .map(|seed| (seed, compare_deliveries(seed)))
        .collect();
    results.sort_by(|a, b| a.1.total_cmp(&b.1));
    let mid = results.len() / 2;
    let median = (results[mid - 1].1 + results[mid].1) * 0.5;
    println!(
        "Additional bird-seconds, worst {:?}, median {median:.2}",
        results[0],
    );
}

#[test]
#[ignore = "release-only timing probe, no wall clock in authority"]
fn crowded_market_step_cost() {
    use std::time::Instant;

    let map = crate::layout(7, crate::Rules::load());
    let mut flock = Flock::new(map.seed);
    let mut v = View::default();
    let mut people = [Resident::default(); RESIDENTS];
    for (i, person) in people.iter_mut().enumerate() {
        person.body.alive = true;
        person.body.pos = market_lane() + forward(i as f32 * 2.4) * 1.35;
        person.body.moving = true;
    }
    for (i, player) in v.players.iter_mut().enumerate() {
        player.online = true;
        player.body.pos = market_lane() + forward(i as f32 * 1.57) * 2.;
        player.body.moving = true;
    }
    for i in 0..food::SITES {
        flock.spill(
            market_lane() + p((i % 4) as f32 - 1.5, (i / 4) as f32 * 2. - 3.),
            50,
        );
    }
    let mut ns = Vec::with_capacity((300 * HZ) as usize);
    for tick in 0..315 * HZ {
        v.tick += 1;
        v.clock += 1;
        let calls = [tick % (10 * HZ) == 0; MAX];
        let start = Instant::now();
        flock.step(&map, &v, &people, calls);
        if tick >= 15 * HZ {
            ns.push(start.elapsed().as_nanos());
        }
    }
    std::hint::black_box(&flock);
    ns.sort_unstable();
    let times = [50, 95, 99, 100].map(|q| ns[(ns.len() * q / 100) - 1]);
    let misses = ns.iter().filter(|&&t| t >= 3_000_000).count();
    println!(
        "Flock::step only, seed 7, {RESIDENTS} residents, {MAX} players, 15 s warm-up, 300 s at {HZ} Hz. p50/p95/p99/max ns {times:?}, {misses}/{} at least 3 ms",
        ns.len()
    );
}
