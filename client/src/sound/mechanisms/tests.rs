use super::*;
use crate::sound::{FRAMES, Mixer};
use wire::{Layout, P};

fn at_listener(mix: &mut Mixer, map: &Layout, view: &mut View, q: P, yaw: f32) {
    view.players[0].body.pos = q;
    mix.update(map, view, 0, yaw);
}

fn listen(mix: &mut Mixer, ticks: usize) -> [f32; 2] {
    let mut energy = [0.; 2];
    for _ in 0..ticks * FRAMES {
        let mut frame = Stereo::default();
        mix.synth.works.play(&mut frame, 0., 0.);
        for (channel, s) in energy.iter_mut().zip([frame.0, frame.1]) {
            assert!(s.abs() < 0.92, "mechanism peak {s}");
            *channel += s * s;
        }
    }
    energy
}

#[test]
fn push_unload_stall_and_release_have_different_sound() {
    let map = Layout::default();
    let site = lock::site(map.seed);
    let mut view = View::default();
    let mut mix = Mixer::default();
    let q = site.plate;
    view.lock.ballast.pos = site.ballast;
    view.lock.ballast.alive = true;
    at_listener(&mut mix, &map, &mut view, q, 0.);
    assert_eq!(listen(&mut mix, 1), [0.; 2]);
    view.lock.ballast.pos.z += 0.04;
    view.tick += 1;
    at_listener(&mut mix, &map, &mut view, q, 0.);
    assert!(mix.synth.works.ballast.velocity > 0.);
    assert!(listen(&mut mix, 1)[0] > 0.001);
    view.tick += 1;
    view.lock.load = 72.;
    view.lock.lift = 0.55;
    at_listener(&mut mix, &map, &mut view, q, 0.);
    assert!(mix.synth.works.gate.velocity > 0. && mix.synth.works.change > 0.);
    view.tick += 1;
    at_listener(&mut mix, &map, &mut view, q, 0.);
    let w = &mix.synth.works;
    assert!(w.gate.knock.active() && !w.gate.seated && !w.catch.active());
    assert_eq!(w.gate.rub.target.0, 0.);
    listen(&mut mix, 22);
    assert_eq!(listen(&mut mix, 1), [0.; 2]);
    view.lock.lift = 0.49;
    view.lock.load = 0.;
    view.tick += 1;
    at_listener(&mut mix, &map, &mut view, q, 0.);
    assert!(mix.synth.works.gate.velocity < 0. && mix.synth.works.change < 0.);
    assert!(!mix.synth.works.catch.active());
}

#[test]
fn ratchet_reaches_the_pan_and_the_link_follows_its_own_motion() {
    for seed in 0..wire::valley::PAGES as u64 {
        let map = Layout {
            seed,
            ..Layout::default()
        };
        let site = lock::site(seed);
        let q = site.plate;
        let mut view = View::default();
        let mut mix = Mixer::default();
        view.lock.lift = lock::LIFT - 0.01;
        at_listener(&mut mix, &map, &mut view, q, 0.);
        view.lock.caught = true;
        view.lock.lift = lock::LIFT;
        view.tick += 1;
        at_listener(&mut mix, &map, &mut view, q, 0.);
        assert!(mix.synth.works.catch.active());
        assert_eq!(mix.synth.works.shortcut.velocity, 0.);
        let hear = listen(&mut mix, 2);
        assert!(hear[0] + hear[1] > 0.08, "seed {seed} at pan {hear:?}");
        let near = site.shortcut.center - site.shortcut.outward * 2.;
        view.tick += 1;
        view.lock.shortcut_lift = 0.05;
        at_listener(&mut mix, &map, &mut view, near, 0.);
        assert!(mix.synth.works.shortcut.velocity > 0.);
        assert!(listen(&mut mix, 1)[0] > 0.01);
    }
}

#[test]
fn both_independent_wings_squeak_on_the_correct_side_and_ring_only_at_the_stop() {
    let map = Layout {
        seed: 7,
        ..Layout::default()
    };
    for (site, w) in wicket::sites(map.seed).iter().enumerate() {
        for i in 0..2 {
            let mut view = View::default();
            let mut mix = Mixer::default();
            let q = w.center - w.outward * 1.15;
            let yaw = w.outward.x.atan2(w.outward.z);
            at_listener(&mut mix, &map, &mut view, q, yaw);
            view.wickets[site][i] = 0.039;
            view.tick += 1;
            at_listener(&mut mix, &map, &mut view, q, yaw);
            assert!(mix.synth.works.wings[site][i].velocity > 0.);
            assert_eq!(mix.synth.works.wings[site][1 - i].velocity, 0.);
            let levels = listen(&mut mix, 1);
            assert!(
                levels[i] > levels[1 - i] * 1.5 && levels[i] > 0.005,
                "{site} leaf {i} {levels:?}"
            );
            view.tick += 1;
            at_listener(&mut mix, &map, &mut view, q, yaw);
            let stopped = &mix.synth.works.wings[site][i];
            assert!(stopped.knock.active() && !stopped.seated);
            view.wickets[site][i] = 0.;
            view.tick += 1;
            at_listener(&mut mix, &map, &mut view, q, yaw);
            assert!(mix.synth.works.wings[site][i].seated);
            assert!(listen(&mut mix, 3)[i] > 0.05);
        }
    }
}

#[test]
fn a_remote_listener_hears_less_and_the_panel_filters_sounds_behind_it() {
    let map = Layout {
        seed: 7,
        ..Layout::default()
    };
    let site = lock::site(map.seed);
    let hit = |q| {
        let mut mix = Mixer::default();
        let mut view = View::default();
        at_listener(&mut mix, &map, &mut view, q, 0.);
        view.tick += 1;
        view.lock.caught = true;
        view.lock.lift = lock::LIFT;
        at_listener(&mut mix, &map, &mut view, q, 0.);
        let [l, r] = listen(&mut mix, 3);
        l + r
    };
    let near = hit(site.plate);
    let remote = hit(site.plate - site.gate.outward * 30.);
    assert!(
        near > 4. * remote && remote > 0.,
        "pan {near}, remote {remote}"
    );
    assert_eq!(hit(site.plate - site.gate.outward * 60.), 0.);
    for door in [site.gate, site.shortcut] {
        let mut ears = Ears {
            map: &map,
            pos: door.center - door.outward,
            right: p(1., 0.),
            gate: 1.,
            doors: [wire::valley::LIFT; wire::valley::DRIVES],
            lock: Default::default(),
            wickets: Default::default(),
        };
        let source = door.center + door.outward;
        let closed = ears.at(source, 5.);
        ears.lock.lift = lock::LIFT;
        ears.lock.shortcut_lift = lock::LIFT;
        let open = ears.at(source, 5.);
        assert!(open.0 + open.1 > 3. * (closed.0 + closed.1));
    }
}

#[test]
fn joining_after_the_solve_and_missing_an_old_catch_stay_quiet() {
    let map = Layout::default();
    let pos = lock::site(0).plate;
    let mut view = View::default();
    let mut mix = Mixer::default();
    view.lock.caught = true;
    view.lock.lift = lock::LIFT;
    view.lock.shortcut_lift = lock::LIFT;
    at_listener(&mut mix, &map, &mut view, pos, 0.);
    assert_eq!(listen(&mut mix, 2), [0.; 2]);
    view.run += 1;
    view.lock = Default::default();
    at_listener(&mut mix, &map, &mut view, pos, 0.);
    view.tick += u64::from(HZ);
    view.lock.caught = true;
    at_listener(&mut mix, &map, &mut view, pos, 0.);
    assert_eq!(listen(&mut mix, 2), [0.; 2]);
}
