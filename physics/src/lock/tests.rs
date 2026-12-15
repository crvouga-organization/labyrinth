use super::*;
use wire::{HZ, Layout, P, valley::lock::Site};

fn yard(seed: u64) -> (World, Site) {
    let map = Layout {
        seed,
        plate: p(0., 34.),
        half_plate: 1.18,
        barrel: p(4., 32.),
        den: p(8., 37.),
        prize: p(1., 48.),
        ..Layout::default()
    };
    let site = site(seed);
    for at in [site.ballast, site.plate, site.gate.center] {
        let ground = wire::region::height(seed, at.x, at.z);
        assert!(
            (ground - site.gate.base).abs() < 0.01,
            "seed {seed}, apron at {at:?} has height {ground}, sill {}. Rebuild basin before valley.",
            site.gate.base
        );
    }
    (World::new(&map, 0., 0.), site)
}

fn step(world: &mut World) -> State {
    world.step(36., 46);
    world.lock_state()
}

fn rest(world: &mut World, ticks: u32) -> State {
    for _ in 0..ticks {
        step(world);
    }
    world.lock_state()
}

fn walk(world: &mut World, id: usize, to: P) {
    for _ in 0..6 * HZ {
        let d = to - world.read(id, 0.).pos;
        if d.len() < 0.09 {
            world.drive(id, P::default());
            return;
        }
        world.drive(id, d.unit() * 4.);
        step(world);
    }
    panic!("blocked at {:?} heading for {to:?}", world.read(id, 0.));
}

fn push(world: &mut World, site: Site, side: f32) -> State {
    let end = if side > 0. { STOP } else { -RUN };
    for _ in 0..6 * HZ {
        world.drive(0, p(0., side * 4.));
        let state = step(world);
        let delta = state.ballast.pos - site.plate;
        assert!(delta.x.abs() < 0.01 && (-RUN - 0.02..=STOP + 0.02).contains(&delta.z));
        assert!((state.ballast.y - site.gate.base - PAN_TOP).abs() < 0.02);
        if (delta.z - end).abs() < 0.02 {
            world.drive(0, P::default());
            return state;
        }
    }
    panic!(
        "seed {}, stalled toward {end}, traveller {:?}, state {:?}",
        world.land.seed,
        world.read(0, 0.),
        world.lock_state()
    );
}

fn solo_crossing(seed: u64) {
    let (mut world, site) = yard(seed);
    let shortcut = site.shortcut;
    let end = shortcut.outward * 1.45;
    // An overbalanced door on an uneven sill must stay pinned, even with
    // the local terrain tile loaded and a traveller pushing against it.
    for side in [-1., 1.] {
        world.place(1, shortcut.center + end * side, true);
        for _ in 0..HZ {
            world.drive(1, shortcut.outward * (-side * 4.));
            assert!(step(&mut world).shortcut_lift < 0.01);
            let delta = world.read(1, 0.).pos - shortcut.center;
            assert!(delta.dot(shortcut.outward) * side > 0.34, "seed {seed}");
        }
        world.place(1, shortcut.center + end * side, false);
    }
    let q = site.plate;
    world.place(0, site.ballast - p(0., 1.35), true);
    let mut state = push(&mut world, site, 1.);
    // A hard impact can unload the runner briefly. Require the full weight
    // continuously from settlement until the rising door releases the pin.
    let mut loaded = 0;
    for tick in 0..6 * HZ {
        let pinned = !state.caught;
        state = step(&mut world);
        if tick >= HZ / 3 {
            assert_eq!(state.load, MASS + 72., "seed {seed}, {state:?}");
            loaded += 1;
        }
        if pinned {
            assert!(state.shortcut_lift < 0.01, "seed {seed}: {state:?}");
        } else if state.shortcut_lift > 0.03 {
            break;
        }
    }
    assert!(loaded >= HZ);
    assert!(
        state.caught && (state.lift - LIFT).abs() < 0.015,
        "seed {seed}: {state:?}"
    );
    assert!(
        (0.03..0.12).contains(&state.shortcut_lift),
        "seed {seed}: {state:?}"
    );
    // Recover the actual guide limits in mid-travel. Go around the sled
    // and shove it from the other end, leaving no pressure on the scale.
    world.lock = None;
    world.resume(seed);
    assert!(world.lock_state().caught);
    assert_eq!(state.shortcut_lift, world.lock_state().shortcut_lift);
    let side = (site.gate.center.x - q.x).signum() * 1.28;
    walk(&mut world, 0, q + p(side, -0.9));
    walk(&mut world, 0, q + p(side, 2.25));
    walk(&mut world, 0, q + p(0., 2.25));
    push(&mut world, site, -1.);
    let empty = rest(&mut world, 3 * HZ);
    assert_eq!(empty.load, 0.);
    assert!(empty.caught && empty.lift > LIFT - 0.01);
    assert!(empty.shortcut_lift > LIFT - 0.01);
    let gate = site.gate.center;
    walk(&mut world, 0, gate - p(0., 3.));
    walk(&mut world, 0, gate + p(0., 2.));
    walk(&mut world, 0, gate - p(0., 2.));
    world.place(1, shortcut.center - end, true);
    walk(&mut world, 1, shortcut.center + end);
    walk(&mut world, 1, shortcut.center - end);
}

#[test]
fn solo_push_and_return_survive_emptying_the_scale() {
    solo_crossing(7);
}

#[test]
#[ignore = "all high district approaches and return passages"]
fn lock_sweep() {
    for seed in 0..wire::valley::PAGES as u64 {
        solo_crossing(seed);
    }
}

#[test]
fn the_spring_exposes_a_partial_lift_and_unloading_reverses_it() {
    let (mut world, site) = yard(7);
    world.place(0, site.plate, true);
    let solo = rest(&mut world, 6 * HZ);
    assert_eq!(solo.load, 72.);
    assert!(!solo.caught && (solo.lift - 1.).abs() < 0.06, "{solo:?}");
    let gate = site.gate.center;
    world.place(1, gate - p(0., 1.5), true);
    for _ in 0..HZ {
        world.drive(1, p(0., 4.));
        step(&mut world);
        assert!(world.read(1, 0.).pos.z < gate.z - 0.35);
    }

    let (mut world, site) = yard(7);
    world.place(0, site.ballast - p(0., 1.35), true);
    let both = push(&mut world, site, 1.);
    assert!(both.lift > 0. && !both.caught);
    walk(&mut world, 0, site.plate - p(0., PAN + 0.8));
    let single = rest(&mut world, 5 * HZ);
    assert_eq!(single.load, MASS);
    assert!(
        single.lift < 0.01 && !single.caught && single.shortcut_lift < 0.01,
        "{single:?}"
    );
}

#[test]
fn two_travellers_lift_a_shutter_and_a_body_can_interrupt_its_fall() {
    let (mut world, site) = yard(7);
    let gate = site.gate.center;
    for i in 0..2 {
        world.place(i, site.plate + p(i as f32 - 0.5, 0.), true);
    }
    world.place(2, gate - p(0., 0.65), true);
    for _ in 0..3 * HZ {
        if step(&mut world).lift > 2. {
            break;
        }
    }
    assert_eq!(world.lock_state().load, 144.);
    // Start stepping off as the traveller enters. Leaving both helpers
    // on the pan longer gives the gate enough momentum to catch.
    world.drive(1, p(0., 4.));
    walk(&mut world, 2, gate);
    assert!(!world.lock_state().caught);
    walk(&mut world, 1, site.plate + p(0.5, PAN + 0.8));
    let blocked = rest(&mut world, 5 * HZ);
    assert!(
        !blocked.caught && (1.69..1.81).contains(&blocked.lift),
        "{blocked:?}"
    );
    walk(&mut world, 2, gate + p(0., 1.5));
    assert!((rest(&mut world, 5 * HZ).lift - 1.).abs() < 0.06);
    walk(&mut world, 1, site.plate + p(0.5, 0.));
    assert!(rest(&mut world, 4 * HZ).caught);
}
