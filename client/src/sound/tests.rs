use super::*;
use std::f32::consts::PI;
use wire::Block;

fn energy(pcm: &Pcm) -> [f32; 2] {
    [0, 2].map(|i| {
        pcm.as_chunks::<4>()
            .0
            .iter()
            .map(|f| (i16::from_le_bytes([f[i], f[i + 1]]) as f32 / 32768.).powi(2))
            .sum::<f32>()
            / FRAMES as f32
    })
}

#[test]
fn wheel_follows_the_camera_and_fades_across_the_map() {
    let map = Layout {
        blocks: wire::port::buildings(0),
        ..Layout::default()
    };
    let listen = |pos, yaw| {
        let mut v = View::default();
        v.players[0].body.pos = pos;
        let mut mixer = Mixer::default();
        mixer.update(&map, &v, 0, yaw);
        mixer.synth.render();
        energy(&mixer.synth.render())
    };
    let wheel = wire::port::wheel(0);
    let bank = wheel.center + p(wheel.half.x + 1., 0.);
    let [l, r] = listen(bank, 0.);
    let [back_l, back_r] = listen(bank, PI);
    let [far_l, far_r] = listen(valley::gates(0)[0].center, 0.);
    assert!(l > r * 2. && back_r > back_l * 2.);
    assert!(l + r > 2. * (far_l + far_r));
}

#[test]
fn housings_pass_their_own_sound_but_walls_still_muffle_it() {
    let seed = 0;
    let wheel = wire::port::wheel(seed);
    let pos = wheel.center + p(wheel.half.x + 2., 0.);
    let listen = |map: &Layout| {
        let mut v = View::default();
        v.players[0].body.pos = pos;
        let mut mixer = Mixer::default();
        mixer.update(map, &v, 0, 0.);
        mixer.synth.water.target.0
    };
    let mut map = Layout::default();
    let full = listen(&map);
    assert!(full > 1.);
    map.blocks = wire::port::buildings(seed);
    assert_eq!(listen(&map), full);
    map.blocks.push(Block {
        center: pos - p(1., 0.),
        half: p(0.3, 0.3),
        top: wheel.top + 6.,
    });
    assert!(listen(&map) < 0.3 * full);
}

#[test]
fn both_stone_and_the_lowered_gate_muffle_a_source() {
    let mut map = Layout::default();
    let source = p(0., GATE + 2.);
    let level = |map: &Layout, gate| {
        Ears {
            map,
            pos: p(0., GATE - 2.),
            right: p(1., 0.),
            gate,
            doors: [valley::LIFT; valley::DRIVES],
            wickets: Default::default(),
            lock: Default::default(),
        }
        .at(source, 6.)
        .0
    };
    let open = level(&map, 1.);
    assert!(level(&map, 0.) < open / 3.);
    map.blocks.push(Block {
        center: p(0., GATE + 1.),
        half: p(2., 0.3),
        top: region::height(map.seed, 0., GATE + 1.) + 6.,
    });
    assert!(level(&map, 1.) < open / 3.);
}

#[test]
fn the_same_slab_slips_for_listeners_facing_opposite_directions() {
    let map = Layout {
        seed: 7,
        ..Default::default()
    };
    let mut v = View::default();
    let mut mix = Mixer::default();
    // Discover the first joint by listening on every third tick.
    v.players[0].body.pos = p(0., 5.);
    for tick in (0..13 * HZ as u64).step_by(3) {
        v.tick = tick;
        mix.update(&map, &v, 0, 0.);
        if mix.synth.stone.active() {
            break;
        }
    }
    assert!(mix.synth.stone.active());
    let Stereo(l, r) = mix.synth.stone.pan.target;
    assert!((l - r).abs() > 0.5);
    mix.update(&map, &v, 0, PI);
    let Stereo(back_l, back_r) = mix.synth.stone.pan.target;
    assert!((l - back_r).abs() < 1e-5 && (r - back_l).abs() < 1e-5);
    for _ in 0..5 * HZ {
        mix.synth.render();
    }
    mix.update(&map, &v, 0, 0.);
    assert!(
        !mix.synth.stone.active(),
        "duplicate packet retriggered slip"
    );
    let mut late = Mixer::default();
    late.update(&map, &v, 0, 0.);
    assert!(!late.synth.stone.active());
}

#[test]
fn village_sounds_fall_away_at_the_cut_and_slips_cannot_reach_home() {
    let mut v = View::default();
    let mut mix = Mixer::default();
    let map = Layout::default();
    v.players[0].body.pos = town::stall(map.seed);
    mix.update(&map, &v, 0, 0.);
    mix.synth.stone.strike();
    mix.update(&map, &v, 0, 0.);
    let Stereo(l, r) = mix.synth.stone.pan.target;
    assert_eq!((l, r), (0., 0.));
    v.players[0].body.pos = p(0., 9.);
    mix.update(&map, &v, 0, 0.);
    let Stereo(l, r) = mix.synth.water.target;
    assert_eq!((l, r), (0., 0.));
}

#[test]
fn the_bell_fades_outside_the_yards_on_all_sides() {
    let mut mix = Mixer::default();
    let mut v = View::default();
    let map = Layout::default();
    let site = wire::inlet::site(map.seed);
    let road = wire::tracks::road(map.seed);
    let habitat = wire::haven::site(map.seed);
    v.players[0].body.pos = site.market - p(2., 0.);
    mix.update(&map, &v, 0, 0.);
    let sheltered = mix.synth.wind.target.0;
    v.clock = DUSK;
    mix.update(&map, &v, 0, 0.);
    assert!(mix.synth.bell.pan.target.1 > 1.);
    let edge = p(wire::inlet::HALF.x + 20., 0.);
    for pos in [
        site.origin + edge,
        site.origin - edge,
        road[road.len() / 2],
        habitat.plain,
        habitat.forest,
        harbor::boat(map.seed, 0) - p(0., 20.),
    ] {
        v.players[0].body.pos = pos;
        v.clock = 0;
        mix.update(&map, &v, 0, 0.);
        // The road can pass through a wood. Its trees shelter an ear
        // without bringing the port's wheel or market bell any closer.
        let wind = mix.synth.wind.target.0;
        assert!(wind > sheltered, "still air outside town at {pos:?}");
        let cover = habitat.forest(pos);
        if cover == 0. {
            assert!(wind > 2. * sheltered, "missing open wind at {pos:?}");
        } else if cover > 0.9 {
            assert!(wind < 2. * sheltered, "missing canopy shelter at {pos:?}");
        }
        assert_eq!(mix.synth.bell.pan.target.1, 0.);
        assert_eq!(mix.synth.water.target.0, 0.);
    }
    let portal = valley::gates(map.seed)[0];
    v.players[0].body.pos = portal.along(3.);
    mix.update(&map, &v, 0, 0.);
    assert!(mix.synth.wind.target.0 < sheltered);
    assert_eq!(mix.synth.bell.pan.target.1, 0.);
}

#[test]
fn bell_requires_a_crossing_in_the_same_expedition() {
    let mut mixer = Mixer::default();
    let mut v = View {
        clock: DUSK + 3,
        ..View::default()
    };
    let map = Layout::default();
    mixer.update(&map, &v, 0, 0.);
    assert!(!mixer.synth.bell.active());
    v.clock = DUSK - 1;
    mixer.update(&map, &v, 0, 0.);
    v.clock += 3;
    mixer.update(&map, &v, 0, 0.);
    assert!(mixer.synth.bell.active());
    for _ in 0..6 * HZ {
        mixer.synth.render();
    }
    mixer.update(&map, &v, 0, 0.);
    assert!(!mixer.synth.bell.active());
    v.clock = 0;
    mixer.update(&map, &v, 0, 0.);
    v.run += 1;
    v.clock = DUSK;
    mixer.update(&map, &v, 0, 0.);
    assert!(!mixer.synth.bell.active());
}

#[test]
fn rope_tracks_travel_and_copper_sounds_once_at_each_stop() {
    let map = Layout::default();
    let mut v = View::default();
    v.players[0].body.pos = p(0., GATE - 2.);
    let mut mixer = Mixer::default();
    mixer.update(&map, &v, 0, 0.);
    for end in [1., 0.] {
        v.gate = 0.5;
        mixer.update(&map, &v, 0, 0.);
        assert!(mixer.synth.rope.target.0 > 0. && mixer.synth.timber.target.0 > 0.);
        assert!(!mixer.synth.knock.active());
        v.gate = end;
        mixer.update(&map, &v, 0, 0.);
        assert_eq!(mixer.synth.rope.target.0, 0.);
        assert!(mixer.synth.knock.active());
        for _ in 0..HZ / 2 {
            mixer.synth.render();
        }
        mixer.update(&map, &v, 0, 0.);
        assert!(!mixer.synth.knock.active());
    }
}

#[test]
fn goat_reacts_to_changes_only() {
    let mut mixer = Mixer::default();
    let mut v = View::default();
    let map = Layout::default();
    v.goat.alive = true;
    mixer.update(&map, &v, 0, 0.);
    v.feeding = true;
    mixer.update(&map, &v, 0, 0.);
    assert!(mixer.synth.crunch.active());
    v.feeding = false;
    v.scared = true;
    mixer.update(&map, &v, 0, 0.);
    assert!(mixer.synth.bleat.active());
    for _ in 0..HZ {
        mixer.synth.render();
    }
    mixer.update(&map, &v, 0, 0.);
    assert!(!mixer.synth.bleat.active() && !mixer.synth.crunch.active());
}

#[test]
fn a_seated_passenger_does_not_walk_the_length_of_the_arrival() {
    for seed in [0, 1, 7] {
        let map = Layout {
            seed,
            ..Layout::default()
        };
        let mut v = View::default();
        let mut mixer = Mixer::default();
        v.players[0].online = true;
        v.players[0].body.y = harbor::DECK;
        v.players[0].body.moving = true;
        for tick in 0..=2 * harbor::ARRIVAL {
            v.tick = tick;
            if tick > 0 {
                v.crossing.advance(tick == 1 || tick == harbor::ARRIVAL + 1);
            }
            v.players[0].body.pos = harbor::seat(seed, 0, v.crossing.station());
            mixer.update(&map, &v, 0, 0.);
            assert!(
                !mixer.synth.steps[0].hit.active(),
                "deck drift counted as a step on {seed} at {tick}"
            );
        }
        for _ in 0..3 {
            v.tick += 1;
            v.players[0].body.pos.z += 0.5;
            mixer.update(&map, &v, 0, 0.);
        }
        assert!(mixer.synth.steps[0].hit.active());
        assert!(mixer.synth.steps[0].surface == Surface::Planks);
    }
}

#[test]
fn steps_are_driven_by_distance_and_skip_teleports() {
    let map = Layout::default();
    let mut mixer = Mixer::default();
    let mut v = View::default();
    v.players[0].online = true;
    v.players[0].body.moving = true;
    for z in [0., 0., 12., 12.5, 13.] {
        v.players[0].body.pos.z = z;
        mixer.update(&map, &v, 0, 0.);
        assert!(!mixer.synth.steps[0].hit.active());
    }
    v.players[0].body.pos.z = 13.5;
    mixer.update(&map, &v, 0, 0.);
    assert!(mixer.synth.steps[0].hit.active() && mixer.synth.steps[0].surface == Surface::Stone);
}

#[test]
fn shoe_material_tracks_the_survey_across_all_layouts() {
    for &seed in wire::worlds::installed() {
        let world = Layout {
            seed,
            plate: p(-2.65, 35.),
            half_plate: 0.8,
            ..Layout::default()
        };
        let here = |pos| Surface::at(&world, pos);
        let site = wire::inlet::site(seed);
        for q in [harbor::pier(seed).center, site.bridge, world.plate] {
            assert!(here(q) == Surface::Planks, "{seed} board at {q:?}");
        }
        let works = lock::site(seed);
        for q in [
            site.well,
            works.plate,
            works.plate - p(0., lock::RUN),
            works.gate.center,
            works.shortcut.center,
        ] {
            assert!(here(q) == Surface::Stone, "{seed} stone at {q:?}");
        }
        for w in wicket::sites(seed) {
            assert!(here(w.center) == Surface::Stone);
        }
        for gate in valley::gates(seed) {
            for m in [-2.9, 0., 2.9] {
                assert!(here(gate.along(m)) == Surface::Stone, "{seed} sill at {m}");
            }
        }
        assert!(here(wire::haven::site(seed).farm) == Surface::Earth);
        let road = wire::tracks::road(seed);
        let mut verges = 0;
        for span in road[road.len() / 4..road.len() * 3 / 4].windows(3) {
            let q = span[1];
            let tangent = (span[2] - span[0]).unit();
            assert!(here(q) == Surface::Earth, "{seed} road at {q:?}");
            for side in [-4., 4.] {
                let verge = q + p(tangent.z, -tangent.x) * side;
                if wire::tracks::distance(seed, verge) > 3.
                    && !wire::haven::site(seed).field(verge)
                    && !valley::works(seed, verge)
                    && !town::inside(seed, verge)
                {
                    assert!(here(verge) == Surface::Grass, "{seed} verge at {verge:?}");
                    verges += 1;
                }
            }
        }
        assert!(verges > 0, "no open verge on page {seed}");
    }
}

#[test]
fn the_soft_shoulder_is_heard_beside_the_worn_centres_in_every_maze() {
    use valley::grid;
    for &seed in wire::worlds::installed() {
        let world = Layout {
            seed,
            ..Layout::default()
        };
        let mut grass = 0;
        for (bay, cell) in valley::bays(seed).iter().enumerate() {
            let at = grid::centre(bay);
            if cell & grid::ACTIVE == 0 || grid::inside_yard(at) {
                continue;
            }
            assert!(
                Surface::at(&world, at) == Surface::Stone,
                "centre {at:?} on {seed}"
            );
            let verge = at + p(2., 2.);
            if Surface::at(&world, verge) == Surface::Grass {
                assert!(valley::tread(seed, verge) >= 1.35);
                grass += 1;
            }
        }
        assert!(grass > 0, "no soft shoulder in maze {seed}");
    }
}

#[test]
fn hoofbeats_follow_motion_and_the_scale_knocks_only_on_contact() {
    let mut mixer = Mixer::default();
    let map = Layout::default();
    let mut v = View::default();
    v.goat.alive = true;
    v.goat.moving = true;
    mixer.update(&map, &v, 0, 0.);
    v.goat.pos.z = 1.5;
    mixer.update(&map, &v, 0, 0.);
    assert!(!mixer.synth.hooves.active());
    v.goat.pos.z = 2.3;
    v.load = 30.;
    mixer.update(&map, &v, 0, 0.);
    assert!(mixer.synth.hooves.active() && mixer.synth.plate.active());
    for _ in 0..HZ / 2 {
        mixer.synth.render();
    }
    mixer.update(&map, &v, 0, 0.);
    assert!(!mixer.synth.hooves.active() && !mixer.synth.plate.active());
}
