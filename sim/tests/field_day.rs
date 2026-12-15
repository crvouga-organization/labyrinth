//! Observe an actual day with a stationary player. The second branch takes
//! the same address, weather and population and occupies the middle of the
//! first farmer's walk from the drills to the pasture.
use sim::Expedition;
use wire::{HZ, Job, NIGHT, P, husbandry, lanes, stock};

struct Shift {
    walk: Vec<P>,
    fed: u64,
    cut: u64,
    home: u64,
    work: f32,
}

fn watch(seed: u64, obstruction: Option<P>) -> Shift {
    let trace = std::env::var_os("LAB_TRACE_FIELD").is_some();
    let farm = husbandry::site(seed);
    let home = lanes::dwelling(seed, farm.farmer);
    let mut game = match obstruction {
        Some(q) => Expedition::fixture_at(seed, 0, q, (farm.rows[0] - q).yaw()),
        None => Expedition::new(seed),
    };
    game.join(0);
    let mut walk = Vec::new();
    let mut off = false;
    let mut fed = 0;
    let mut cut = 0;
    let mut asleep = 0;
    let mut work = 0.;
    let mut saved = false;
    let mut sheeps = [false; stock::COUNT];
    let mut prev = game.residents()[farm.farmer];
    assert!(home.at_home(prev.body.pos));
    for tick in 1..=u64::from(NIGHT + 60 * HZ) {
        game.step([None; 4]);
        assert_eq!(game.view().tick, tick);
        let r = game.residents()[farm.farmer];
        let at = r.body.pos;
        let step = prev.body.pos.dist(at);
        assert!(step * (HZ as f32) < 1.76);
        if trace && (tick.is_multiple_of(u64::from(HZ * 5)) || r.job != prev.job) {
            let other = game.view().players[0].body;
            println!(
                "tick {tick} clock={} farmer={:.2},{:.2} {:?} load={} player={:.2},{:.2} distance={:.2}",
                game.view().clock,
                at.x,
                at.z,
                r.job,
                r.load_kg,
                other.pos.x,
                other.pos.z,
                at.dist(other.pos)
            );
        }
        work += step;
        if r.job == Job::Tend && at.dist(farm.rows[0]) < 0.5 {
            off = true;
        }
        if off && r.load_kg == 0 && fed == 0 && r.job == Job::Walk {
            walk.push(at);
        }
        if r.load_kg == 1 && !saved {
            // A traveller stopping here must not consume or duplicate
            // the bundle already in the farmer's hands.
            let state = game.checkpoint();
            let mut resumed = Expedition::restore(&state).unwrap();
            assert_eq!(resumed.checkpoint(), state);
            let mut witness = Expedition::restore(&state).unwrap();
            for _ in 0..2 * HZ {
                resumed.step([None; 4]);
                witness.step([None; 4]);
            }
            assert_eq!(resumed.hash(), witness.hash());
            game = Expedition::restore(&state).unwrap();
            saved = true;
        }
        if game.fodder_grams() > 0 && fed == 0 {
            assert!(at.dist(farm.shelter) <= stock::FEED_REACH);
            fed = tick;
        }
        if game.view().crop < wire::DAY as u16 && cut == 0 {
            assert!(at.dist(farm.rows[1]) < 0.5);
            cut = tick;
        }
        if off && r.job == Job::Sleep && asleep == 0 {
            assert!(home.at_home(at) && at.dist(home.bed) < 0.07);
            asleep = tick;
        }
        for (i, ewe) in game.sheep().into_iter().enumerate() {
            sheeps[i] |= ewe.pose == stock::Pose::Rest
                && ewe.pos.dist(stock::bed(farm.shelter, farm.outward, i)) < 0.15;
        }
        prev = r;
    }
    assert!(
        saved && fed > 0 && cut > 0 && asleep > 0,
        "obstruction={obstruction:?} fed={fed} cut={cut} home={asleep} final={prev:?}"
    );
    assert!(sheeps.into_iter().all(|rest| rest));
    Shift {
        walk,
        fed,
        cut,
        home: asleep,
        work,
    }
}

#[test]
#[ignore = "two full authority days and mid-shift checkpoint replay"]
fn a_person_on_the_tread_changes_the_trip_without_relocating_the_farm() {
    let seed = 7;
    let site = husbandry::site(seed);
    let stable = (site.rows, site.pasture, site.shelter, site.drink);
    let ordinary = watch(seed, None);
    assert!(ordinary.walk.len() > HZ as usize);
    let q = ordinary.walk[ordinary.walk.len() / 2];
    if std::env::var_os("LAB_TRACE_FIELD").is_some() {
        println!("clear half metres around {q:?}, X marks occupied cells");
        for z in -15..=15 {
            let row: String = (-15..=15)
                .map(|x| {
                    let cell =
                        wire::p((q.x * 2.).round() + x as f32, (q.z * 2.).round() + z as f32) * 0.5;
                    if !site.clear(cell) {
                        '#'
                    } else if cell.dist(q) < 0.78 {
                        'X'
                    } else if ordinary.walk.iter().any(|p| p.dist(cell) < 0.25) {
                        'o'
                    } else {
                        '.'
                    }
                })
                .collect();
            println!("{row}");
        }
    }
    let diverted = watch(seed, Some(q));
    let nearest = diverted
        .walk
        .iter()
        .map(|at| at.dist(q))
        .fold(f32::INFINITY, f32::min);
    assert!(
        nearest > 0.59 && nearest.is_finite(),
        "nearest {nearest} at {q:?}"
    );
    let same = husbandry::site(seed);
    assert_eq!(stable, (same.rows, same.pasture, same.shelter, same.drink));
    println!("land {seed} occupied {q:?} nearest {nearest:.2} m");
    for (name, shift) in [("ordinary", ordinary), ("diverted", diverted)] {
        println!(
            "{name} walked {:.2} m, fed at {}, reaped at {}, home at {}",
            shift.work, shift.fed, shift.cut, shift.home
        );
    }
}
