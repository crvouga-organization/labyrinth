use super::*;
use wire::HZ;

fn play(score: &mut Score, ticks: u32) -> f32 {
    let mut energy = 0.;
    for _ in 0..ticks {
        let mut block = [Stereo::default(); FRAMES];
        score.render(&mut block);
        for Stereo(l, r) in block {
            assert!(l.abs() < 0.8 && r.abs() < 0.8);
            energy += l * l + r * r;
        }
    }
    energy / (ticks as usize * FRAMES * 2) as f32
}

#[test]
fn a_late_join_has_no_celebration() {
    let mut score = Score::default();
    let v = View {
        won: true,
        gate: 1.,
        ..View::default()
    };
    score.follow(42., &v, &v, true);
    assert!(score.answer.is_empty());
    assert!(score.entered && score.opened);
}

#[test]
fn thresholds_do_not_restart_phrases_or_repeat_the_discovery() {
    let mut score = Score::default();
    let v = View::default();
    score.follow(0., &v, &v, true);
    score.follow(9., &v, &v, false);
    play(&mut score, HZ);
    let pulse = score.pulse;
    score.follow(7.8, &v, &v, false);
    assert!(pulse > 0 && score.pulse == pulse);
    score.follow(26., &v, &v, false);
    assert_eq!(score.answer.len(), DISCOVERY.len());
    play(&mut score, 2 * HZ);
    for z in [25., 22., 26., 6.] {
        score.follow(z, &v, &v, false);
        assert!(score.answer.is_empty());
    }
    assert!(score.entered && score.place == Place::Village);
}

#[test]
fn full_travel_and_reward_have_separate_one_shots() {
    let mut score = Score::default();
    let mut v = View {
        gate: 0.96,
        ..View::default()
    };
    score.follow(32., &v, &v, true);
    let prev = v.clone();
    v.gate = 1.;
    score.follow(32., &v, &prev, false);
    assert_eq!(score.answer.len(), LIFT.len());
    play(&mut score, 2 * HZ);
    score.follow(32., &prev, &v, false);
    score.follow(32., &v, &prev, false);
    assert!(score.answer.is_empty());
    let prev = v.clone();
    v.won = true;
    score.follow(46., &v, &prev, false);
    assert_eq!(score.answer.len(), REWARD.len());
    play(&mut score, 3 * HZ);
    score.follow(46., &v, &v, false);
    assert!(score.answer.is_empty());
}

#[test]
fn night_slows_the_phrase_and_voice_ducks_the_actual_samples() {
    let listen = |clock, voice, z| {
        let mut score = Score::default();
        let mut v = View {
            clock,
            ..View::default()
        };
        v.players[0].online = true;
        v.players[0].voice = voice;
        score.follow(z, &v, &v, true);
        (play(&mut score, 3 * HZ), score.pulse)
    };
    let (day, pulse) = listen(0, 0, 0.);
    let (night, slow) = listen(NIGHT, 0, 0.);
    let (ducked, same) = listen(0, 60, 0.);
    let (hush, _) = listen(0, 0, 16.);
    assert!(day > 0.001 && night > 0.0001 && slow < pulse);
    assert!(ducked < day * 0.2 && same == pulse);
    assert!(hush < day * 0.4 && hush > 0.00001);
}

#[test]
fn score_bars_fit_the_meter_and_leave_breaths() {
    for section in [VILLAGE, PASSAGE, MILL, HOME] {
        let mut rests = 0;
        for Bar(_, notes) in section {
            let mut end = 0;
            for &(at, length, _) in *notes {
                assert!(at >= end && length > 0 && at + length <= 12);
                end = at + length;
            }
            rests += 12 - end;
        }
        assert!(rests > 0);
    }
}
