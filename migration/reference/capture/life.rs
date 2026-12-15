//! Measure the first farmer's route, then fork a shift before the walk to pasture.
use super::*;
use wire::{DAY, Job, NIGHT, P, husbandry, lanes, stock};

const SEED: u64 = 7;

fn obstacle() -> (P, u64) {
    let farm = husbandry::site(SEED);
    let mut game = Expedition::new(SEED);
    game.join(1);
    let mut path = Vec::new();
    let mut start = None;
    for _ in 0..DAY {
        game.step([None; MAX]);
        let farmer = game.residents()[farm.farmer];
        if farmer.job == Job::Tend && farmer.body.pos.dist(farm.rows[0]) < 0.5 {
            start.get_or_insert(game.view().tick);
        }
        if game.fodder_grams() > 0 {
            break;
        }
        if start.is_some() && farmer.load_kg == 0 && farmer.job == Job::Walk {
            path.push(farmer.body.pos);
        }
    }
    assert!(path.len() > HZ as usize);
    (path[path.len() / 2], start.unwrap())
}

fn day(root: &Path, path: P, fork: u64, blocked: bool) -> Value {
    let farm = husbandry::site(SEED);
    let home = lanes::dwelling(SEED, farm.farmer);
    // An offline reserve seat at the measured location changes no live contacts.
    // Only the interrupted run connects it, after the shared checkpoint.
    let mut game = Expedition::fixture_at(SEED, 0, path, (farm.rows[0] - path).yaw());
    game.join(1);
    let mut previous = game.residents()[farm.farmer];
    let mut distance = 0_f32;
    let mut nearest = f32::INFINITY;
    let mut fed = None;
    let mut harvest = None;
    let mut sleep = None;
    let mut sheltered = [None; stock::COUNT];
    let mut at_fork = None;
    let mut loaded = None;
    let mut witness: Option<Expedition> = None;
    let mut verified = None;
    let mut beds = [None; wire::RESIDENTS];
    assert!(home.at_home(previous.body.pos));
    for tick in 1..=4 * u64::from(DAY) {
        game.step([None; MAX]);
        assert_eq!(game.view().tick, tick);
        if tick == fork {
            let save = game.checkpoint();
            at_fork = Some(game.hash());
            if blocked {
                assert_eq!(fs::read(root.join("before-walk.bin")).unwrap(), save);
            } else {
                fs::write(root.join("before-walk.bin"), &save).unwrap();
            }
            game = Expedition::restore(&save).unwrap();
            if blocked {
                game.join(0);
            }
        }
        if let Some(replayed) = witness.as_mut() {
            replayed.step([None; MAX]);
            if tick == loaded.unwrap() + 2 * u64::from(HZ) {
                assert_eq!(game.checkpoint(), replayed.checkpoint());
                verified = Some(tick);
                witness = None;
            }
        }
        let residents = game.residents();
        let r = residents[farm.farmer];
        let at = r.body.pos;
        let step = previous.body.pos.dist(at);
        assert!(step * (HZ as f32) < 1.76);
        distance += step;
        if tick > fork && fed.is_none() && r.load_kg == 0 && r.job == Job::Walk {
            nearest = nearest.min(at.dist(path));
        }
        if r.load_kg == 1 && loaded.is_none() {
            let save = game.checkpoint();
            let name = if blocked {
                "blocked-load"
            } else {
                "ordinary-load"
            };
            fs::write(root.join(format!("{name}.bin")), &save).unwrap();
            witness = Some(Expedition::restore(&save).unwrap());
            loaded = Some(tick);
        }
        if game.fodder_grams() > 0 && fed.is_none() {
            assert!(at.dist(farm.shelter) <= stock::FEED_REACH);
            fed = Some(tick);
        }
        if game.view().crop < DAY as u16 && harvest.is_none() {
            assert!(at.dist(farm.rows[1]) < 0.5);
            harvest = Some(tick);
        }
        if tick > fork && r.job == Job::Sleep && sleep.is_none() {
            assert!(home.at_home(at) && at.dist(home.bed) < 0.07);
            sleep = Some(tick);
        }
        if tick > fork {
            for (id, person) in residents.into_iter().enumerate() {
                if person.job == Job::Sleep && lanes::dwelling(SEED, id).at_home(person.body.pos) {
                    beds[id].get_or_insert(tick);
                }
            }
            for (id, ewe) in game.sheep().into_iter().enumerate() {
                let bed = stock::bed(farm.shelter, farm.outward, id);
                if ewe.pose == stock::Pose::Rest && ewe.pos.dist(bed) < 0.15 {
                    sheltered[id].get_or_insert(tick);
                }
            }
        }
        previous = r;
        if tick > u64::from(NIGHT) && game.view().clock == 0 {
            break;
        }
    }
    assert_eq!(game.view().clock, 0);
    assert!(nearest.is_finite() && (!blocked || nearest > 0.59));
    assert!(fed.is_some() && harvest.is_some() && sleep.is_some() && verified.is_some());
    assert!(sheltered.iter().all(Option::is_some));
    json!({
        "checkpoint_blake3": at_fork, "fed_tick":fed, "harvest_tick":harvest, "home_tick":sleep,
        "load_tick":loaded, "replay_verified_tick":verified, "sheep_rest_ticks":sheltered,
        "residents_in_bed_ticks":beds, "walk_m":distance, "passing_m":nearest,
        "next_dawn_tick":game.view().tick,
    })
}

pub fn record(root: &Path) {
    let farm = husbandry::site(SEED);
    let fixed = (farm.rows, farm.pasture, farm.shelter, farm.drink);
    let (path, fork) = obstacle();
    let ordinary = day(root, path, fork, false);
    let blocked = day(root, path, fork, true);
    let same = husbandry::site(SEED);
    assert_eq!(fixed, (same.rows, same.pasture, same.shelter, same.drink));
    assert_eq!(ordinary["checkpoint_blake3"], blocked["checkpoint_blake3"]);
    assert_eq!(ordinary["next_dawn_tick"], blocked["next_dawn_tick"]);
    write(
        root,
        "life-v1.json",
        json!({
            "schema":1, "base":BASE, "seed":SEED.to_string(), "hz":HZ,
            "farmer":farm.farmer,"obstacle_m":path, "fork_tick":fork,
            "rows_m":farm.rows, "pasture_m":farm.pasture,"shelter_m":farm.shelter,"drink_m":farm.drink,
            "ordinary":ordinary, "blocked":blocked,
        }),
    );
}
