use super::*;
use wire::{HZ, Layout, harbor, inlet, p};

fn market() -> Surroundings {
    Surroundings::at(&Layout::default(), inlet::site(0).market)
}

fn field() -> Surroundings {
    let map = Layout::default();
    let road = wire::tracks::road(map.seed);
    Surroundings::at(&map, road[road.len() / 4])
}

fn threshold(metres: f32) -> Surroundings {
    let map = Layout::default();
    let portal = wire::valley::gates(map.seed)[0];
    Surroundings::at(&map, portal.along(metres))
}

// Only the inner gallery has a fixed north-south axis.
fn gallery(z: f32) -> Surroundings {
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
    score.follow(gallery(42.), &v, &v, true);
    assert!(score.answer.is_empty());
    assert!(score.entered && score.opened);
}

#[test]
fn the_field_and_forest_keep_their_place_when_pacing() {
    let mut score = Score::default();
    let v = View::default();
    let border = |depth| Surroundings {
        village: depth,
        ..market()
    };
    score.follow(market(), &v, &v, true);
    score.follow(border(0.), &v, &v, false);
    assert!(score.place == Place::Village);
    score.follow(border(-0.1), &v, &v, false);
    play(&mut score, HZ);
    let field_pulse = score.pulse;
    for location in [border(0.1), field(), threshold(-3.), threshold(-0.01)] {
        score.follow(location, &v, &v, false);
        assert!(score.place == Place::Field && field_pulse > 0 && score.pulse == field_pulse);
        assert!(score.answer.is_empty());
    }
    score.follow(threshold(0.), &v, &v, false);
    assert_eq!(score.answer.len(), THRESHOLD.len());
    play(&mut score, 6 * HZ);
    let forest = score.pulse;
    for here in [
        threshold(-0.2),
        threshold(0.),
        gallery(26.),
        gallery(37.),
        gallery(40.),
        gallery(48.),
    ] {
        score.follow(here, &v, &v, false);
        assert!(score.place == Place::Forest && forest > 0 && score.pulse == forest);
        assert!(score.answer.is_empty());
    }
    for here in [threshold(-2.), threshold(1.), field()] {
        score.follow(here, &v, &v, false);
        assert!(score.answer.is_empty());
    }
    assert!(score.place == Place::Field && score.entered);
    score.follow(border(1.), &v, &v, false);
    assert!(score.place == Place::Village && score.entered);
}

#[test]
fn all_generated_moorings_and_homes_share_the_appropriate_music() {
    use wire::{terrain::town, tracks, valley};
    for &seed in wire::worlds::installed() {
        let map = Layout {
            seed,
            ..Layout::default()
        };
        let here = |at| Surroundings::at(&map, at);
        let site = inlet::site(seed);
        let home = |at| {
            assert!(
                here(at).village > 1.,
                "music falls away in port {seed} at {at:?}"
            );
        };
        for tick in (0..=harbor::ARRIVAL).step_by(HZ as usize) {
            home(harbor::boat(seed, tick));
        }
        for q in [
            harbor::pier(seed).center,
            site.landing,
            site.bridge,
            town::stall(seed),
            town::well_side(seed),
        ] {
            home(q);
        }
        for i in 0..town::plots(seed).len() {
            home(town::door(seed, i));
        }
        let road = tracks::road(seed);
        let field = here(road[road.len() / 2]);
        assert!(
            field.village < 0. && field.interior < 0.,
            "no crossing on {seed}"
        );
        for gate in valley::gates(seed) {
            assert!(here(gate.along(-1.)).interior < 0., "approach on {seed}");
            assert!(here(gate.along(1.)).interior > 0., "entrance on {seed}");
            let sill = here(gate.center);
            assert!(
                sill.village < 0. && sill.interior >= 0.,
                "warmth at gate {seed}"
            );
        }
    }
}

#[test]
fn the_path_darkens_on_the_approach_to_the_gate() {
    let map = Layout::default();
    let mut score = Score::default();
    let v = View::default();
    let site = inlet::site(map.seed);
    score.follow(market(), &v, &v, true);
    assert!(score.place == Place::Village);

    for here in [
        Surroundings::at(&map, site.origin + p(inlet::HALF.x + 18., 0.)),
        Surroundings::at(&map, harbor::boat(map.seed, 0) - p(0., 12.)),
        Surroundings::at(&map, site.origin - p(inlet::HALF.x + 18., 0.)),
    ] {
        score.follow(here, &v, &v, false);
        assert!(score.place == Place::Field && score.target < 0.25);
    }
    for gate in wire::valley::gates(map.seed) {
        // The fraction of a winding track already walked says nothing
        // about the range to the gate. Sample actual exterior approaches.
        let road = wire::tracks::road(map.seed);
        let mut last = score.target;
        for range in [90., 55., 25.] {
            let point = road
                .iter()
                .copied()
                .min_by(|a, b| {
                    let error = |q| (gate.center.dist(q) - range).abs();
                    error(*a).total_cmp(&error(*b))
                })
                .unwrap();
            score.follow(Surroundings::at(&map, point), &v, &v, false);
            assert!(score.place == Place::Field && score.target > last);
            last = score.target;
        }
        let pos = gate.along(-3.);
        score.follow(Surroundings::at(&map, pos), &v, &v, false);
        assert!(score.place == Place::Field && score.target > 0.95);
        assert!(!score.entered && score.answer.is_empty());
        let beyond = gate.along(3.);
        let mut crossing = Score::default();
        crossing.follow(Surroundings::at(&map, beyond), &v, &v, false);
        assert!(crossing.place == Place::Forest && crossing.entered);
        assert_eq!(crossing.answer.len(), THRESHOLD.len());
    }
}

#[test]
fn remote_treasure_and_lift_do_not_play_a_cue_or_change_the_home_tune() {
    let mut score = Score::default();
    let v = View::default();
    score.follow(market(), &v, &v, true);
    let done = View {
        gate: 1.,
        found: true,
        ..View::default()
    };
    score.follow(market(), &done, &v, false);
    assert!(score.opened && !score.entered && score.answer.is_empty());
}

#[test]
fn the_lift_and_treasure_have_separate_one_shots() {
    let mut score = Score::default();
    let mut v = View {
        gate: 0.96,
        ..View::default()
    };
    score.follow(gallery(32.), &v, &v, true);
    let prev = v.clone();
    v.gate = 1.;
    score.follow(gallery(32.), &v, &prev, false);
    assert_eq!(score.answer.len(), LIFT.len());
    play(&mut score, 6 * HZ);
    score.follow(gallery(32.), &prev, &v, false);
    score.follow(gallery(32.), &v, &prev, false);
    assert!(score.answer.is_empty());
    let prev = v.clone();
    v.found = true;
    score.follow(gallery(46.), &v, &prev, false);
    assert_eq!(score.answer.len(), TREASURE.len());
    play(&mut score, 7 * HZ);
    score.follow(gallery(46.), &v, &v, false);
    assert!(score.answer.is_empty());
}

#[test]
fn only_securing_the_treasure_on_the_boat_resolves_the_theme() {
    let carrying = View {
        found: true,
        ..View::default()
    };
    let secured = View {
        won: true,
        ..carrying.clone()
    };
    let mut score = Score::default();
    let boat = Surroundings::at(&Layout::default(), harbor::boat(0, harbor::ARRIVAL));
    score.follow(gallery(46.), &carrying, &carrying, true);
    assert!(score.place == Place::Forest);
    score.follow(boat, &carrying, &carrying, false);
    assert!(score.answer.is_empty());
    score.follow(boat, &secured, &carrying, false);
    assert_eq!(score.answer.len(), HOMECOMING.len());
    score.follow(boat, &secured, &secured, false);
    assert_eq!(score.answer.len(), HOMECOMING.len());
}

#[test]
fn the_ratchet_answers_at_the_pan_once_but_cannot_give_away_a_distant_passage() {
    use crate::sound::Mixer;
    let map = Layout {
        seed: 7,
        ..Layout::default()
    };
    let site = wire::valley::lock::site(map.seed);
    for near in [true, false] {
        let mut mix = Mixer::default();
        let mut v = View::default();
        v.players[0].body.pos = if near {
            site.plate
        } else {
            // Stay beyond the 48 m attenuation limit of every source,
            // including a linked panel on the other side of the court.
            let east = site
                .plate
                .x
                .max(site.gate.center.x)
                .max(site.shortcut.center.x);
            p(east + 55., site.plate.z)
        };
        mix.update(&map, &v, 0, 0.);
        v.lock.lift = 0.88;
        v.tick += 1;
        mix.update(&map, &v, 0, 0.);
        assert!(mix.synth.music.answer.is_empty());
        v.lock.caught = true;
        v.lock.lift = wire::valley::lock::LIFT;
        v.tick += 1;
        mix.update(&map, &v, 0, 0.);
        let notes = if near { CATCH.len() } else { 0 };
        assert_eq!(mix.synth.music.answer.len(), notes);
        for _ in 0..3 {
            v.tick += 1;
            v.lock.shortcut_lift += 0.02;
            mix.update(&map, &v, 0, 0.);
            assert_eq!(mix.synth.music.answer.len(), notes);
        }
    }
}

#[test]
fn an_observer_at_the_shortcut_hears_the_answer_only_after_the_slab_moves() {
    use crate::sound::Mixer;
    let map = Layout {
        seed: 7,
        ..Layout::default()
    };
    let site = wire::valley::lock::site(map.seed);
    let mut mix = Mixer::default();
    let mut v = View::default();
    v.players[0].body.pos = site.shortcut.center - site.shortcut.outward;
    mix.update(&map, &v, 0, 0.);
    v.lock.caught = true;
    v.lock.lift = wire::valley::lock::LIFT;
    v.tick += 1;
    mix.update(&map, &v, 0, 0.);
    assert!(mix.synth.music.answer.is_empty());
    v.lock.shortcut_lift = 0.05;
    v.tick += 1;
    mix.update(&map, &v, 0, 0.);
    assert_eq!(mix.synth.music.answer.len(), CATCH.len());
    for lift in [0., 0.07, 0.75, 4.] {
        v.lock.shortcut_lift = lift;
        v.tick += 1;
        mix.update(&map, &v, 0, 0.);
        assert_eq!(mix.synth.music.answer.len(), CATCH.len());
    }
}

#[test]
fn local_instruments_rain_and_departure_keep_the_meter_and_ancient_score() {
    let v = View::default();
    let listen = |here, people, abandoned, rain| {
        let mut s = Score::default();
        s.settlement(people, abandoned, rain);
        s.follow(here, &v, &v, true);
        let energy = play(&mut s, HZ);
        assert!(s.answer.is_empty());
        (energy, (s.pulse, s.remaining))
    };
    let here = market();
    let (wood, beat) = listen(here, People::Linden, false, 0.);
    let (reed, same) = listen(here, People::Nacre, false, 0.);
    let (horn, third) = listen(here, People::Flint, false, 0.);
    assert!(wood != reed && wood != horn && reed != horn);
    assert_eq!(beat, same);
    assert_eq!(beat, third);
    let (storm, wet) = listen(here, People::Linden, false, 1.);
    let (empty, vacant) = listen(here, People::Linden, true, 0.);
    assert_eq!(beat, wet);
    assert_eq!(beat, vacant);
    assert_ne!(storm, wood);
    assert!(empty > 0. && empty < wood * 0.5);
    assert_eq!(
        listen(gallery(16.), People::Flint, true, 1.),
        listen(gallery(16.), People::Linden, false, 0.)
    );
}

#[test]
fn audible_work_leaves_space_in_the_reprise_without_restarting_it() {
    let mut busy = Score::default();
    let mut quiet = Score::default();
    let v = View::default();
    for score in [&mut quiet, &mut busy] {
        score.follow(market(), &v, &v, true);
        score.pulse = 12 * VILLAGE.len();
        score.remaining = 0;
    }
    let normal = quiet.target;
    busy.listen(1.);
    quiet.listen(0.);
    assert!(busy.target < normal * 0.6 && quiet.target == normal);
    // At the next packet the brief dip ends. The harp carries the rest
    // of the bar while the high melody stays out of the conversation.
    busy.follow(market(), &v, &v, false);
    assert_eq!(busy.target, quiet.target);
    let busy_energy = play(&mut busy, HZ);
    let full_energy = play(&mut quiet, HZ);
    assert!(busy_energy > 0. && busy_energy < full_energy * 0.55);
    assert_eq!(busy.pulse, quiet.pulse);
    assert_eq!(busy.remaining, quiet.remaining);
    assert!(busy.answer.is_empty());
    busy.follow(gallery(42.), &v, &v, false);
    let forest = busy.target;
    busy.listen(1.);
    assert_eq!(busy.target, forest);
    assert_eq!(busy.space, 0.);
}

#[test]
fn night_slows_the_phrase_and_voice_ducks_the_actual_samples() {
    let listen = |clock, voice, here| {
        let mut score = Score::default();
        let mut v = View {
            clock,
            ..View::default()
        };
        v.players[0].online = true;
        v.players[0].voice = voice;
        score.follow(here, &v, &v, true);
        (play(&mut score, 3 * HZ), score.pulse)
    };
    for here in [market(), threshold(-3.), gallery(16.)] {
        let (day, pulse) = listen(0, 0, here);
        let (night, slow) = listen(NIGHT, 0, here);
        let (ducked, same) = listen(0, 60, here);
        assert!(day > 0.0001 && night > 0.0001 && slow < pulse);
        assert!(ducked < day * 0.2 && same == pulse);
    }
}

#[test]
fn the_forest_and_its_events_never_call_the_village_players() {
    for phrase in [
        FIELD, INWARD, OUTWARD, FOREST, THRESHOLD, LIFT, CATCH, TREASURE,
    ] {
        for &(_, part, ..) in phrase {
            assert!(!matches!(part, Flute | Reed | Bow | Horn | Harp | Celesta));
        }
    }
}

#[test]
fn distance_changes_the_field_even_at_the_same_point_in_the_phrase() {
    let listen = |here| {
        let mut score = Score::default();
        let v = View::default();
        score.follow(here, &v, &v, true);
        play(&mut score, 11 * HZ)
    };

    assert!(listen(threshold(-1.)) > listen(field()) * 1.5);
}

#[test]
fn crossing_the_tree_line_changes_both_legs_of_the_return_without_a_win() {
    let listen = |here, visited| {
        let mut score = Score::default();
        let v = View::default();
        if visited {
            score.follow(gallery(8.), &v, &v, true);
        }
        score.follow(here, &v, &v, !visited);
        assert!(score.answer.is_empty());
        play(&mut score, 3 * HZ)
    };
    for here in [threshold(-3.), market()] {
        assert_ne!(listen(here, false), listen(here, true));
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
