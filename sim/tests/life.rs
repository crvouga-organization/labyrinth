use sim::Expedition;
use wire::*;

#[test]
fn a_call_changes_a_nearby_workers_position_and_next_departure() {
    let streets = lanes::streets(7);
    let site = streets.destination(lanes::MARKET);
    // Stand on the stall side so the interrupted worker has a free
    // backward step into the court. Wait for whoever actually unloads.
    let lookout = site + (inlet::site(7).market - site).unit() * 0.24;
    let mut scene = Expedition::fixture_at(7, 0, lookout, 0.31);
    scene.join(0);
    let mut unloading = None;
    let mut prior = scene.residents();
    for _ in 0..120 * HZ {
        scene.step([None; MAX]);
        let eye = scene.view().players[0].body.pos;
        let current = scene.residents();
        unloading = current.into_iter().enumerate().find(|(i, r)| {
            let away = (r.body.pos - eye).unit();
            r.job == Job::Tend
                && prior[*i].job == Job::Walk
                && r.load_kg > 0
                && r.body.pos.dist(eye) < 2.2
                && streets.clear(r.body.pos + away * 0.64)
        });
        if unloading.is_some() {
            break;
        }
        prior = current;
    }
    let (index, worker) = unloading.expect("no working carrier in the market");
    let checkpoint = scene.checkpoint();
    let mut watch = Expedition::restore(&checkpoint).unwrap();
    let mut call = Expedition::restore(&checkpoint).unwrap();
    let player = scene.view().players[0];
    let input = Input {
        seq: player.ack + 1,
        yaw: player.body.yaw,
        pitch: player.pitch,
        ..Input::default()
    };
    watch.step([Some(input), None, None, None]);
    call.step([
        Some(Input {
            action: Action::Call,
            ..input
        }),
        None,
        None,
        None,
    ]);
    assert_eq!(watch.residents()[index].job, Job::Tend);
    assert_eq!(call.residents()[index].job, Job::Startled);

    let mut peak_extra_space = 0_f32;
    let mut resumed = None;
    let mut departures = [None; 2];
    for elapsed in 1..15 * HZ {
        let quiet = watch.residents()[index];
        let loud = call.residents()[index];
        let eye = watch.view().players[0].body.pos;
        assert_eq!(eye, call.view().players[0].body.pos);
        if resumed.is_none() {
            assert_eq!(quiet.job, Job::Tend);
            peak_extra_space =
                peak_extra_space.max(loud.body.pos.dist(eye) - quiet.body.pos.dist(eye));
            if loud.job == Job::Tend && loud.phase > 0.1 {
                assert!(loud.body.pos.dist(worker.body.pos) < 0.1);
                resumed = Some(elapsed);
            }
        } else {
            for (departure, person) in departures.iter_mut().zip([quiet, loud]) {
                if person.job == Job::Walk && person.body.pos.dist(worker.body.pos) > 0.2 {
                    departure.get_or_insert(elapsed);
                }
            }
            if departures.iter().all(Option::is_some) {
                break;
            }
        }
        watch.step([None; MAX]);
        call.step([None; MAX]);
    }
    let resumed = resumed.expect("the worker must return and resume work");
    let [quiet, loud] = departures.map(|t| t.expect("the next delivery must still happen"));
    println!(
        "seed 7, checkpoint tick {}, resident {index}, {HZ} Hz: call added {peak_extra_space:.2} m of space, work resumed after {resumed} ticks, departure after {quiet} ticks watching vs {loud} calling",
        scene.view().tick
    );
    assert!(peak_extra_space > 0.25);
    assert!(loud > quiet + HZ / 2);
}
