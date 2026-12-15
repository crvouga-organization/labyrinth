use sim::Expedition;
use wire::*;

#[test]
fn a_call_changes_a_nearby_workers_position_and_next_departure() {
    let mut scene = Expedition::fixture_at(7, 0, START, 0.31);
    scene.join(0);
    let origin = scene.view().players[0].body.pos;
    let (index, _) = scene
        .residents()
        .into_iter()
        .enumerate()
        .min_by(|(_, a), (_, b)| a.body.pos.dist(origin).total_cmp(&b.body.pos.dist(origin)))
        .unwrap();

    // Wait for a greeting to pass and for actual work to be underway.
    for _ in 0..5 * HZ {
        scene.step([None; MAX]);
        let worker = scene.residents()[index];
        if worker.job == Job::Tend && worker.phase > 0.25 {
            break;
        }
    }
    let worker = scene.residents()[index];
    assert_eq!(worker.job, Job::Tend);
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
