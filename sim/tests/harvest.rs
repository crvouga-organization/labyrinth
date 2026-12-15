//! Only the observer's starting position is supplied. No input, calendar
//! override or resident instructions after the room begins.
use sim::Expedition;
use wire::{DAY, DUSK, HZ, Job, MAX, haven, lanes, p};

#[test]
fn an_idle_observer_can_see_a_harvest_and_resume_it() {
    let seed = 7;
    let farm = haven::site(seed).farm;
    // Stand beside the final approach, clear of a worker coming from
    // whichever shore the settlement occupies.
    let track = lanes::streets(seed);
    let approach = (farm - track.trail(track.trail_len() - 2)).unit();
    let observer = farm + p(approach.z, -approach.x) * 4.4;
    let mut game = Expedition::fixture_at(seed, 0, observer, (farm - observer).yaw());
    game.join(0);
    let mut mid = None;
    let mut harvested = false;
    for tick in 1..DUSK {
        let old = game.view().crop;
        game.step([None; MAX]);
        if let Some(other) = &mut mid {
            let other: &mut Expedition = other;
            other.step([None; MAX]);
            assert_eq!(other.view().crop, game.view().crop);
        }
        let now = game.view().crop;
        if now < old {
            assert!(
                game.residents()
                    .iter()
                    .any(|r| r.job == Job::Tend && r.body.pos.dist(farm) < 1.)
            );
            if old == DAY as u16 {
                println!("first cut at {:.1} s", tick as f32 / HZ as f32);
            }
            if now < DAY as u16 / 2 && mid.is_none() {
                mid = Some(Expedition::restore(&game.checkpoint()).unwrap());
            }
        }
        if now == 0 && !harvested {
            harvested = true;
            println!("stubble at {:.1} s", tick as f32 / HZ as f32);
            assert_eq!(game.hash(), mid.as_ref().unwrap().hash());
        }
        if harvested
            && now >= HZ as u16
            && game.residents().iter().all(|r| r.body.pos.dist(farm) > 5.)
        {
            assert_eq!(game.hash(), mid.as_ref().unwrap().hash());
            return;
        }
    }
    panic!(
        "no complete harvest at {farm:?} with miller {:?}, crop {}",
        game.residents()[3],
        game.view().crop
    );
}
