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
    let listen = |z, yaw| {
        let mut v = View::default();
        v.players[0].body.pos = p(0., z);
        let mut mixer = Mixer::default();
        mixer.update(&Layout::default(), &v, 0, yaw);
        mixer.synth.render();
        energy(&mixer.synth.render())
    };
    let [l, r] = listen(wire::WHEEL.z, 0.);
    let [back_l, back_r] = listen(wire::WHEEL.z, PI);
    let [far_l, far_r] = listen(0., 0.);
    assert!(l > r * 2. && back_r > back_l * 2.);
    assert!(l + r > 2. * (far_l + far_r));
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
    v.players[0].body.pos = wire::START;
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
    v.players[0].body.pos = wire::START;
    mix.update(&map, &v, 0, 0.);
    let sheltered = mix.synth.wind.target.0;
    v.clock = DUSK;
    mix.update(&map, &v, 0, 0.);
    assert!(mix.synth.bell.pan.target.1 > 1.);
    for pos in [
        p(25., wire::START.z),
        p(0., region::MILL_END + 5.),
        wire::harbor::boat(0) - p(0., 20.),
    ] {
        v.players[0].body.pos = pos;
        v.clock = 0;
        mix.update(&map, &v, 0, 0.);
        assert!(mix.synth.wind.target.0 > 2. * sheltered);
        assert_eq!(mix.synth.bell.pan.target.1, 0.);
        assert_eq!(mix.synth.water.target.0, 0.);
    }
    let portal = valley::gates(map.seed)[0];
    v.players[0].body.pos = portal.center + portal.outward * 5.;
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
fn shoe_material_tracks_path_verge_stone_and_scale() {
    let map = Layout {
        plate: p(-2.65, 35.),
        half_plate: 0.8,
        side: -1.,
        ..Layout::default()
    };
    assert!(Surface::at(&map, wire::village(0., 5.)) == Surface::Earth);
    assert!(Surface::at(&map, p(-2.65, 31.)) == Surface::Earth);
    assert!(Surface::at(&map, p(2.65, 31.)) == Surface::Grass);
    assert!(Surface::at(&map, p(4., 18.)) == Surface::Stone);
    assert!(Surface::at(&map, map.plate) == Surface::Planks);
    assert!(Surface::at(&map, p(0., -39.5 - COUNTRY)) == Surface::Planks);
    assert!(Surface::at(&map, p(0., -54. - COUNTRY)) == Surface::Stone);
    assert!(Surface::at(&map, p(wire::path_x(-22.), -22.)) == Surface::Earth);
    assert!(Surface::at(&map, p(6., -22.)) == Surface::Grass);
    for seed in 0..valley::PAGES as u64 {
        let world = Layout {
            seed,
            ..Layout::default()
        };
        assert!(Surface::at(&world, wire::haven::site(seed).farm) == Surface::Earth);
        for gate in valley::gates(seed) {
            assert!(Surface::at(&world, gate.center) == Surface::Stone);
            assert!(Surface::at(&world, gate.center - gate.outward * 9.) == Surface::Earth);
            let span = gate.center.z - region::MILL_END;
            for fraction in [0.22, 0.49, 0.72] {
                let z = region::MILL_END + fraction * span;
                let x = wire::country::path(seed, z);
                assert!(Surface::at(&world, p(x, z)) == Surface::Earth);
                assert!(
                    Surface::at(&world, p(x + 3., z)) == Surface::Grass,
                    "seed {seed} at {x},{z}"
                );
            }
        }
    }
    for pos in [p(0., -39.5), p(0., -54.)] {
        let expected = if valley::works(map.seed, pos) {
            Surface::Stone
        } else {
            Surface::Grass
        };
        assert!(Surface::at(&map, pos) == expected);
    }
    for pos in [p(84., 14.), p(0., 87.), p(-4., -500.)] {
        assert!(Surface::at(&map, pos) == Surface::Grass);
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
