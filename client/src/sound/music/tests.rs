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
fn a_late_join_starts_inside_without_a_cue() {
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
fn the_field_and_forest_keep_their_place_when_pacing() {
    let mut score = Score::default();
    let v = View::default();
    score.follow(-46., &v, &v, true);
    score.follow(-35., &v, &v, false);
    assert!(score.place == Place::Village);
    score.follow(-34.9, &v, &v, false);
    play(&mut score, HZ);
    let field = score.pulse;
    for z in [-35.1, -34., 0., 7.99] {
        score.follow(z, &v, &v, false);
        assert!(score.place == Place::Field && field > 0 && score.pulse == field);
        assert!(score.answer.is_empty());
    }
    score.follow(8., &v, &v, false);
    assert_eq!(score.answer.len(), THRESHOLD.len());
    play(&mut score, 6 * HZ);
    let forest = score.pulse;
    for z in [7.8, 8., 26., 37., 40., 48.] {
        score.follow(z, &v, &v, false);
        assert!(score.place == Place::Forest && forest > 0 && score.pulse == forest);
        assert!(score.answer.is_empty());
    }
    for z in [6., 9., -30.] {
        score.follow(z, &v, &v, false);
        assert!(score.answer.is_empty());
    }
    assert!(score.place == Place::Field && score.entered);
    score.follow(-36., &v, &v, false);
    assert!(score.place == Place::Village && score.entered);
}

#[test]
fn remote_success_does_not_play_a_cue_or_change_the_home_tune() {
    let mut score = Score::default();
    let v = View::default();
    score.follow(-42., &v, &v, true);
    let done = View {
        gate: 1.,
        won: true,
        ..View::default()
    };
    score.follow(-42., &done, &v, false);
    assert!(score.opened && !score.entered && score.answer.is_empty());
}

#[test]
fn the_lift_and_treasure_have_separate_one_shots() {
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
    play(&mut score, 6 * HZ);
    score.follow(32., &prev, &v, false);
    score.follow(32., &v, &prev, false);
    assert!(score.answer.is_empty());
    let prev = v.clone();
    v.won = true;
    score.follow(46., &v, &prev, false);
    assert_eq!(score.answer.len(), TREASURE.len());
    play(&mut score, 7 * HZ);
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
    for z in [-43., -14., 16.] {
        let (day, pulse) = listen(0, 0, z);
        let (night, slow) = listen(NIGHT, 0, z);
        let (ducked, same) = listen(0, 60, z);
        assert!(day > 0.0001 && night > 0.0001 && slow < pulse);
        assert!(ducked < day * 0.2 && same == pulse);
    }
}

#[test]
fn the_forest_and_its_events_never_call_the_village_players() {
    for phrase in [FIELD, INWARD, OUTWARD, FOREST, THRESHOLD, LIFT, TREASURE] {
        for &(_, part, ..) in phrase {
            assert!(!matches!(part, Flute | Reed | Bow | Horn | Harp | Celesta));
        }
    }
}

#[test]
fn distance_changes_the_field_even_at_the_same_point_in_the_phrase() {
    let listen = |z| {
        let mut score = Score::default();
        let v = View::default();
        score.follow(z, &v, &v, true);
        play(&mut score, 11 * HZ)
    };
    assert!(listen(7.) > listen(-34.) * 1.5);
}

#[test]
fn crossing_the_tree_line_changes_both_legs_of_the_return_without_a_win() {
    let listen = |z, visited| {
        let mut score = Score::default();
        let v = View::default();
        if visited {
            score.follow(8., &v, &v, true);
        }
        score.follow(z, &v, &v, !visited);
        assert!(score.answer.is_empty());
        play(&mut score, 3 * HZ)
    };
    for z in [-15., -43.] {
        assert_ne!(listen(z, false), listen(z, true));
    }
}

#[test]
fn score_bars_fit_the_meter_and_leave_breaths() {
    for section in [VILLAGE, HOME] {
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
