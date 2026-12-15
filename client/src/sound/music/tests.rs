use super::*;
use wire::{COUNTRY, HZ, Layout, p, region};

fn road(z: f32) -> Surroundings {
    Surroundings::at(&Layout::default(), p(0., z))
}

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
    score.follow(road(42.), &v, &v, true);
    assert!(score.answer.is_empty());
    assert!(score.entered && score.opened);
}

#[test]
fn the_field_and_forest_keep_their_place_when_pacing() {
    let mut score = Score::default();
    let v = View::default();
    score.follow(road(-46. - COUNTRY), &v, &v, true);
    score.follow(road(region::MILL_END), &v, &v, false);
    assert!(score.place == Place::Village);
    score.follow(road(region::MILL_END + 0.1), &v, &v, false);
    play(&mut score, HZ);
    let field = score.pulse;
    for z in [region::MILL_END - 0.1, -187., -34., 0., 7.99] {
        score.follow(road(z), &v, &v, false);
        assert!(score.place == Place::Field && field > 0 && score.pulse == field);
        assert!(score.answer.is_empty());
    }
    score.follow(road(8.), &v, &v, false);
    assert_eq!(score.answer.len(), THRESHOLD.len());
    play(&mut score, 6 * HZ);
    let forest = score.pulse;
    for z in [7.8, 8., 26., 37., 40., 48.] {
        score.follow(road(z), &v, &v, false);
        assert!(score.place == Place::Forest && forest > 0 && score.pulse == forest);
        assert!(score.answer.is_empty());
    }
    for z in [6., 9., -30.] {
        score.follow(road(z), &v, &v, false);
        assert!(score.answer.is_empty());
    }
    assert!(score.place == Place::Field && score.entered);
    score.follow(road(region::MILL_END - 1.), &v, &v, false);
    assert!(score.place == Place::Village && score.entered);
}

#[test]
fn all_four_approaches_darkly_announce_the_maze_before_entry() {
    let map = Layout::default();
    let mut score = Score::default();
    let v = View::default();
    score.follow(Surroundings::at(&map, wire::START), &v, &v, true);
    assert!(score.place == Place::Village);

    for pos in [
        p(26., wire::START.z),
        p(0., region::MILL_START - 12.),
        wire::country::OAK,
        p(220., -200.),
        p(0., -555.),
    ] {
        score.follow(Surroundings::at(&map, pos), &v, &v, false);
        assert!(score.place == Place::Field && score.target < 0.25);
    }
    for gate in wire::valley::PORTALS {
        let pos = gate.center - gate.outward * 4.;
        score.follow(Surroundings::at(&map, pos), &v, &v, false);
        assert!(score.place == Place::Field && score.target > 0.95);
        assert!(!score.entered && score.answer.is_empty());
        let beyond = gate.center + gate.outward * 4.;
        let mut crossing = Score::default();
        crossing.follow(Surroundings::at(&map, beyond), &v, &v, false);
        assert!(crossing.place == Place::Forest && crossing.entered);
        assert_eq!(crossing.answer.len(), THRESHOLD.len());
    }
}

#[test]
fn remote_success_does_not_play_a_cue_or_change_the_home_tune() {
    let mut score = Score::default();
    let v = View::default();
    score.follow(road(-42. - COUNTRY), &v, &v, true);
    let done = View {
        gate: 1.,
        won: true,
        ..View::default()
    };
    score.follow(road(-42. - COUNTRY), &done, &v, false);
    assert!(score.opened && !score.entered && score.answer.is_empty());
}

#[test]
fn the_lift_and_treasure_have_separate_one_shots() {
    let mut score = Score::default();
    let mut v = View {
        gate: 0.96,
        ..View::default()
    };
    score.follow(road(32.), &v, &v, true);
    let prev = v.clone();
    v.gate = 1.;
    score.follow(road(32.), &v, &prev, false);
    assert_eq!(score.answer.len(), LIFT.len());
    play(&mut score, 6 * HZ);
    score.follow(road(32.), &prev, &v, false);
    score.follow(road(32.), &v, &prev, false);
    assert!(score.answer.is_empty());
    let prev = v.clone();
    v.found = true;
    score.follow(road(46.), &v, &prev, false);
    assert_eq!(score.answer.len(), TREASURE.len());
    play(&mut score, 7 * HZ);
    score.follow(road(46.), &v, &v, false);
    assert!(score.answer.is_empty());
}

#[test]
fn only_escaping_resolves_the_theme_and_only_beyond_the_outer_wall() {
    let seal = View {
        found: true,
        ..View::default()
    };
    let escaped = View {
        won: true,
        ..found.clone()
    };
    let mut score = Score::default();
    let far = road(1000.);
    score.follow(road(210.), &seal, &seal, true);
    assert!(score.place == Place::Forest);
    score.follow(road(210.), &escaped, &seal, false);
    assert!(score.answer.is_empty());
    score.follow(far, &escaped, &seal, false);
    assert!(score.place == Place::Field);
    assert_eq!(score.answer.len(), ESCAPE.len());
    score.follow(far, &escaped, &escaped, false);
    assert_eq!(score.answer.len(), ESCAPE.len());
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
        score.follow(road(z), &v, &v, true);
        (play(&mut score, 3 * HZ), score.pulse)
    };
    for z in [-43. - COUNTRY, -14., 16.] {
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
        score.follow(road(z), &v, &v, true);
        play(&mut score, 11 * HZ)
    };
    assert!(listen(7.) > listen(-187.) * 1.5);
}

#[test]
fn crossing_the_tree_line_changes_both_legs_of_the_return_without_a_win() {
    let listen = |z, visited| {
        let mut score = Score::default();
        let v = View::default();
        if visited {
            score.follow(road(8.), &v, &v, true);
        }
        score.follow(road(z), &v, &v, !visited);
        assert!(score.answer.is_empty());
        play(&mut score, 3 * HZ)
    };
    for z in [-15., -43. - COUNTRY] {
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
