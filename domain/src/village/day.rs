//! Observe complete, unprompted shifts. Nothing here drives a resident.
//! The clock, standing crop and animal contact match the authority.
use super::*;
use crate::{Rules, layout, stock::Flock};
use wire::stock::Pose;

fn day(seed: u64, trace: bool) -> bool {
    let map = layout(seed, Rules::load());
    let mut village = Village::settled(seed);
    let shop = commerce::site(seed);
    let merchant = commerce::attendant(seed);
    let mut at_counter = 0;
    let mut ewes = (!shop.abandoned).then(|| Flock::new(seed));
    let mut v = View {
        doors: [valley::LIFT; valley::DRIVES],
        crop: DAY as u16,
        crossing: voyage::Crossing::new(shop.provisions.try_into().unwrap()),
        ..Default::default()
    };
    let farm = husbandry::site(seed);
    let id = farm.farmer;
    let mut worked = [false; RESIDENTS];
    let mut asleep = [false; RESIDENTS];
    let mut fed = 0;
    let mut reaped = false;
    let mut sleep_at = [0; RESIDENTS];
    let mut round = 0.;
    let mut ok = true;
    let mut last = None;
    let watch = std::env::var("LAB_TRACE_STREET").ok().and_then(|s| {
        s.split_once('/').and_then(|(island, id)| {
            (island.parse::<u64>().ok()? == seed)
                .then(|| id.parse::<usize>().ok())
                .flatten()
        })
    });
    let mut unloaded = false;
    let mut at_bed = [false; stock::COUNT];
    let mut shots = 0;
    let mut tick = 0;
    loop {
        tick += 1;
        assert!(
            tick < 3 * DAY,
            "seasonal clock never reached dawn on {seed}"
        );
        v.tick = u64::from(tick);
        v.clock = weather::advance(seed, &v);
        if v.clock == 0 {
            break;
        }
        let before = village.people;
        let events = village.step(&map, &v, [false; MAX]);
        if let Some(i) = watch {
            let r = village.people[i];
            let m = &village.minds[i];
            if tick % HZ == 0 || before[i].job != r.job {
                let pos = r.body.pos;
                let streets = streets(seed);
                let aim = streets.lead(pos, m.goal as usize).unwrap_or(pos);
                let n = village
                    .people
                    .iter()
                    .filter(|r| r.id as usize != i)
                    .map(|other| pos.dist(other.body.pos))
                    .fold(f32::INFINITY, f32::min);
                let table = shop
                    .counter()
                    .is_some_and(|t| t.blocks(pos, aim, walking::RADIUS));
                println!(
                    "commute {seed} {tick} id={i} state={:?} {:?} goal={} pos={:.2},{:.2} lead={:.2},{:.2} next={n:.2} counter={table} stalled={}",
                    r.job, m.trip, m.goal, pos.x, pos.z, aim.x, aim.z, m.blocked
                );
            }
        }
        let Some(ewes) = &mut ewes else {
            assert!(village.people.iter().all(|r| !r.body.alive));
            assert!(!village.cutting() && merchant.is_none() && shop.hull.is_some());
            continue;
        };
        if let Some(i) = merchant {
            let seller = village.people[i];
            if seller.job == Job::Tend && seller.body.pos.dist(shop.point) < 0.2 {
                at_counter += 1;
            }
        }
        let farmer = village.people[id];
        let hay = ewes.step(seed, &v, Some(farmer));
        village.rack_received(seed, hay);
        fed += hay;
        if v.clock >= DUSK {
            for (i, e) in ewes.sheep().iter().enumerate() {
                at_bed[i] |= e.pose == Pose::Rest
                    && e.pos.dist(stock::bed(farm.shelter, farm.outward, i)) < 0.15;
            }
        }
        if village.cutting() {
            reaped = true;
            v.crop = v.crop.saturating_sub(DAY.div_ceil(7 * HZ) as u16);
        } else if v.clock < DUSK && v.crop < DAY as u16 {
            v.crop += 1;
        }
        let step = &village.minds[id];
        if trace {
            let key = (
                step.trip.map(|q| match q {
                    haul::Trip::Field(shift) => shift.activity().to_owned(),
                    _ => format!("{q:?}"),
                }),
                step.goal,
                farmer.job,
            );
            if last.as_ref() != Some(&key) && shots < 100 {
                println!(
                    "farm seed={seed} tick={tick} person={id} x={:.2} z={:.2} job={:?} trip={:?} goal={} kg={} crop={} rack={} water={}",
                    farmer.body.pos.x,
                    farmer.body.pos.z,
                    farmer.job,
                    key.0,
                    key.1,
                    farmer.load_kg,
                    v.crop,
                    ewes.fodder_grams(),
                    ewes.watered()
                );
                shots += 1;
            }
            last = Some(key);
        }
        if events[id].spill_g > 0 && farmer.body.pos.dist(streets(seed).destination(MILL)) < 1. {
            unloaded = true;
        }
        round += farmer.body.pos.dist(before[id].body.pos);
        for (i, r) in village.people.iter().enumerate() {
            let prev = before[i];
            let d = prev.body.pos.dist(r.body.pos);
            assert!(
                d * (HZ as f32) < 1.76 && (r.body.y - prev.body.y).abs() <= 0.33,
                "step {seed} {tick} {i}: {prev:?} -> {r:?}"
            );
            if r.job == Job::Tend && tick < DUSK {
                worked[i] = true;
            }
            let home = dwelling(seed, i);
            if r.job == Job::Sleep {
                assert!(
                    home.at_home(r.body.pos) && r.body.pos.dist(home.bed) < 0.07,
                    "wrong bed {seed} {i}"
                );
                if v.clock >= DUSK && sleep_at[i] == 0 {
                    sleep_at[i] = tick;
                }
            }
            if v.clock == DAY - 1 {
                asleep[i] = r.job == Job::Sleep;
            }
        }
    }
    let Some(ewes) = ewes else {
        println!("island {seed} deserted supply=skiff cycle={tick} ok=true");
        return true;
    };
    if let Some(i) = merchant
        && at_counter < HZ
    {
        eprintln!(
            "miss counter {seed} seller={i} spot={:?} seconds={}",
            shop.point,
            at_counter / HZ
        );
        ok = false;
    }
    let latest = *sleep_at.iter().max().unwrap();
    for (i, r) in village.people.iter().enumerate() {
        if !worked[i] || !asleep[i] || sleep_at[i] > NIGHT {
            let m = &village.minds[i];
            eprintln!(
                "miss {seed} {i} worked={} asleep={} tick={} {:?} trip={:?} goal={} blocked={}",
                worked[i], asleep[i], sleep_at[i], r, m.trip, m.goal, m.blocked
            );
            ok = false;
        }
    }
    let housed = at_bed.iter().filter(|&&x| x).count();
    if housed < stock::COUNT {
        eprintln!(
            "{seed}: no rest {at_bed:?} shelter {:?} outward {:?} flock {ewes:?}",
            farm.shelter, farm.outward
        );
    }
    ok &= fed > 0
        && reaped
        && unloaded
        && ewes.watered() > 0
        && ewes.eaten_grams() > 0
        && housed == stock::COUNT;
    println!(
        "island {seed} farmer={id} walked={round:.1} reaped={reaped} mill={unloaded} delivered={fed}kg ate={}g drinks={} sheltered={housed} last_sleep={latest} cycle={tick} seller={merchant:?} staffed_ticks={at_counter} ok={ok}",
        ewes.eaten_grams(),
        ewes.watered()
    );
    ok
}
#[test]
fn from_dawn_through_one_unprompted_night() {
    assert!(day(7, true));
}

#[test]
#[ignore = "watch one resident by installed island and household slot"]
fn follow_a_working_day() {
    if let Ok(input) = std::env::var("LAB_TRACE_STREET") {
        let (seed, _) = input.split_once('/').unwrap();
        assert!(day(seed.parse().unwrap(), false));
    }
}

#[test]
#[ignore = "one unprompted shift and sleep for each installed community"]
fn day_across_installed_islands() {
    let mut misses = Vec::new();
    for &seed in worlds::installed() {
        if !day(
            seed,
            std::env::var("LAB_TRACE_FARM")
                .ok()
                .and_then(|s| s.parse::<u64>().ok())
                == Some(seed),
        ) {
            misses.push(seed);
        }
    }
    assert!(misses.is_empty(), "missed shifts {misses:?}");
}
