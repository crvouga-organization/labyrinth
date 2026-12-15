//! Play through the retaining wall from the arriving boat. Only public
//! controls enter the authority. The separate footprint check deliberately
//! gives an explorer more freedom than the live world.
use scenario::{VOYAGE_TICKS, Walk};
use sim::Expedition;
use wire::{
    HZ, Input, MAX, P, View,
    harbor::Grip,
    p,
    valley::{self, Portal, lock},
};

#[path = "first_ring/survey.rs"]
mod survey;

fn toward(v: &View, id: usize, target: P) -> Input {
    let pl = v.players[id];
    let d = target - pl.body.pos;
    Input {
        seq: pl.ack + 1,
        yaw: d.yaw(),
        walk: d.unit() * (d.len() * 4.).min(1.),
        ..Default::default()
    }
}

/// Crossing the plane somewhere else along a hillside doesn't count.
fn crossed(door: Portal, before: P, after: P) -> bool {
    let (a, _) = door.offset(before);
    let (b, _) = door.offset(after);
    if (a < 0.) == (b < 0.) {
        return false;
    }
    let intercept = before + (after - before) * (a / (a - b));
    door.offset(intercept).1 < door.half_width - 0.31
}

fn carry_through(game: &mut Expedition, replay: &mut Expedition, door: Portal, side: f32) {
    let target = door.center + door.outward * (side * 2.5);
    let (mut through, mut item) = (false, false);
    for _ in 0..HZ * 5 {
        let pos = game.view().players[0].body.pos;
        if pos.dist(target) < 0.12 {
            assert!(through && item, "incomplete crossing at {:?}", door.center);
            assert_eq!(game.hash(), replay.hash());
            return;
        }
        let glass = game.view().cargo.item.pos;
        let input = [Some(toward(game.view(), 0, target)), None, None, None];
        game.step(input);
        replay.step(input);
        let v = game.view();
        assert!(v.lock.caught && v.lock.shortcut_lift > 1.76);
        assert!(v.cargo.grip.held_by(0) && !v.won);
        through |= crossed(door, pos, v.players[0].body.pos);
        item |= crossed(door, glass, v.cargo.item.pos);
    }
    panic!(
        "blocked at {:?} going to {target:?}",
        game.view().players[0].body.pos
    );
}

fn voyage(seed: u64) {
    let mut game = Expedition::new(seed);
    game.join(0);
    let mut route = Walk::route(game.map(), false);
    let site = lock::site(seed);
    let mut replay: Option<Expedition> = None;
    let mut pan = false;
    let mut clear = false;
    let mut returned = false;
    let mut doubled_back = false;
    while game.view().tick < u64::from(VOYAGE_TICKS) && !route.done() {
        let before = game.view().players[0].body.pos;
        let cmd = [Some(route.next(game.view(), 0)), None, None, None];
        game.step(cmd);
        if let Some(copy) = &mut replay {
            copy.step(cmd);
        }
        let v = game.view();
        let state = v.lock;
        let pos = v.players[0].body.pos;
        if !state.caught {
            assert!(state.shortcut_lift < 0.01);
            pan |= state.load > lock::PRELOAD_KG + lock::LIFT * lock::RATE
                && state.ballast.pos.dist(site.plate) < lock::PAN
                && pos.dist(site.plate) < lock::PAN;
        } else {
            assert!(pan, "catch without the combined load on seed {seed}");
            if replay.is_none() && (0.05..lock::LIFT - 0.05).contains(&state.shortcut_lift) {
                // Save with the second shutter still rising. Its inertia,
                // the tooth and the pressure contacts must all survive.
                replay = Some(Expedition::restore(&game.checkpoint()).unwrap());
            }
        }
        if crossed(site.gate, before, pos) {
            assert!(state.caught && state.lift > 1.76);
            clear = true;
        }
        if !returned && crossed(site.shortcut, before, pos) {
            assert!(clear && v.cargo.grip.held_by(0));
            returned = true;
        }
        if v.won {
            assert!(doubled_back, "reached the boat without using the shortcut");
            assert_eq!(v.cargo.grip, Grip::Secured);
            assert_eq!(game.hash(), replay.unwrap().hash());
            println!(
                "seed {seed} reloaded the moving shortcut, carried both ways and secured at tick {}",
                v.tick
            );
            return;
        }
        if returned && !doubled_back && site.shortcut.offset(pos).0 < -2.3 {
            let copy = replay.as_mut().expect("no mid-lift checkpoint");
            assert_eq!(game.hash(), copy.hash(), "seed {seed} on the return");
            // Walk back uphill with the same treasure, then down again.
            carry_through(&mut game, copy, site.shortcut, 1.);
            carry_through(&mut game, copy, site.shortcut, -1.);
            doubled_back = true;
        }
    }
    panic!(
        "seed {seed}: pressure {pan}, main {clear}, shortcut {returned}, stopped at {:?}",
        game.view().players[0].body.pos
    );
}

#[test]
#[ignore = "actual boat trip with a second simulation from the moving catch through stowing"]
fn the_loaded_shortcut_still_works_in_both_directions_after_reload() {
    for &seed in wire::worlds::installed() {
        voyage(seed);
    }
}

#[test]
#[ignore = "two real travellers walk from their boat seats to the scale"]
fn two_travellers_can_leave_the_sled_where_it_is() {
    let seed = 7;
    let mut game = Expedition::new(seed);
    game.join(0);
    game.join(1);
    let mut walks = [Walk::route(game.map(), false), Walk::escort(game.map(), 1)];
    let site = valley::lock::site(seed);
    let apron = site.gate.center - site.gate.outward * 4.;
    let mut arrived = [false; 2];
    let mut alone = 0;
    let mut paired = false;
    let mut across = false;
    let mut control = None;
    let mut compared = false;
    for _ in 0..VOYAGE_TICKS {
        let v = game.view();
        let before = v.players[0].body.pos;
        let mut commands = [None; MAX];
        for id in 0..2 {
            let pos = v.players[id].body.pos;
            arrived[id] |= pos.dist(apron) < 0.18;
            if !arrived[id] {
                commands[id] = Some(walks[id].next(v, id));
            } else if v.lock.caught {
                // Leave the entire scale empty before crossing.
                let target = if id == 1 {
                    site.plate - p(0., 3.)
                } else if pos.z < site.gate.center.z - 3.
                    && (pos.x - site.gate.center.x).abs() > 0.15
                {
                    apron
                } else {
                    site.gate.center + site.gate.outward * 2.5
                };
                commands[id] = Some(toward(v, id, target));
            } else if id == 0 || alone >= 6 * HZ {
                let east = (site.plate.x - site.gate.center.x).signum();
                let spot = site.plate + p(if id == 0 { east * 0.65 } else { -east * 0.65 }, 0.);
                commands[id] = Some(toward(v, id, spot));
            }
        }
        if arrived[1] && alone >= 6 * HZ && control.is_none() && !compared {
            control = Some(Expedition::restore(&game.checkpoint()).unwrap());
        }
        game.step(commands);
        let v = game.view();
        let state = v.lock;
        if let Some(single) = &mut control {
            // Change only whether the second traveller steps onto the pan.
            commands[1] = None;
            single.step(commands);
            let one = single.view().lock;
            assert!(!one.caught && one.shortcut_lift < 0.01);
            if state.caught {
                assert!(paired && (one.load - 72.).abs() < 0.02);
                assert!((one.lift - 1.).abs() < 0.1);
                compared = true;
                control = None;
            }
        }
        assert!(state.ballast.pos.dist(site.ballast) < 0.02);
        if alone < 6 * HZ {
            assert!(!state.caught && state.shortcut_lift < 0.01);
            if (state.load - 72.).abs() < 0.02 {
                alone += 1;
                if alone == 6 * HZ {
                    assert!((state.lift - 1.).abs() < 0.1);
                }
            }
        }
        paired |= (state.load - 144.).abs() < 0.02;
        across |= crossed(site.gate, before, v.players[0].body.pos);
        if across && state.load == 0. && state.shortcut_lift > lock::LIFT - 0.03 {
            assert!(compared && state.caught && state.lift > lock::LIFT - 0.03);
            return;
        }
    }
    panic!(
        "approach {arrived:?}, solo ticks {alone}, paired {paired}, crossed {across}, {:?}",
        game.view().lock
    );
}
