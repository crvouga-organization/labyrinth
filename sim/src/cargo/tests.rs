//! The setup gives players an initial pose. All grips, contacts, handoffs,
//! survival, rewards and recovery use normal simulation steps.
use super::*;
mod wicket;

fn put(w: &mut Expedition, i: usize, at: P) {
    w.join(i);
    w.bodies.place(i, at, true);
    w.view.players[i].body = w.bodies.read(i, 0.);
}

fn act(w: &mut Expedition, i: usize, action: Action, target: P) {
    let pl = w.view.players[i];
    let mut inputs = [None; MAX];
    inputs[i] = Some(Input {
        seq: pl.ack + 1,
        yaw: (target - pl.body.pos).yaw(),
        action,
        ..Default::default()
    });
    w.step(inputs);
}

fn wait(w: &mut Expedition, ticks: u32) {
    for _ in 0..ticks {
        w.step([None; MAX]);
    }
}

#[test]
fn pass_then_lose_connection_releases_the_same_body_with_no_award() {
    let mut w = Expedition::new(9);
    let q = w.map.prize;
    put(&mut w, 0, q - p(0., 1.1));
    put(&mut w, 1, q + p(1.05, -0.25));
    act(&mut w, 0, Action::Use, q);
    wait(&mut w, u32::from(voyage::OPEN));
    act(&mut w, 0, Action::Use, q);
    wait(&mut w, HZ);
    assert_eq!(w.view.cargo.grip, Grip::Player(0));
    let prior = w.view.cargo.item;
    act(&mut w, 1, Action::None, q);
    let friend = w.view.players[1].body.pos;
    act(&mut w, 0, Action::Use, friend);
    assert_eq!(w.view.cargo.grip, Grip::Player(1));
    assert!(w.view.cargo.item.pos.dist(prior.pos) < 0.28);
    wait(&mut w, HZ);
    assert_eq!(w.view.cargo.grip, Grip::Player(1));
    let dropped = w.view.cargo.item.pos;
    w.leave(1);
    assert_eq!(w.view.cargo.grip, Grip::Free);
    let mut w = Expedition::restore(&w.checkpoint()).unwrap();
    wait(&mut w, HZ);
    assert!(w.view.cargo.item.pos.dist(dropped) < 0.24);
    let at = w.view.cargo.item.pos;
    act(&mut w, 0, Action::Use, at);
    w.join(1);
    assert_eq!(w.view.cargo.grip, Grip::Player(0));
    act(&mut w, 0, Action::Drop, at);
    wait(&mut w, HZ);
    assert_eq!(w.view.cargo.grip, Grip::Free);
    assert!(w.view.found && !w.view.won && w.view.players.iter().all(|p| !p.trophy));
}

#[test]
fn hunter_downs_carrier_and_a_genuine_wipe_blocks_any_win() {
    let mut w = Expedition::new(7);
    let q = w.map.den;
    w.bodies.recover_cargo(q + p(0., 1.96));
    w.view.cargo.item = w.bodies.cargo();
    put(&mut w, 0, q + p(0., 0.98));
    let helper = q + p(w.map.side * 1.34, 1.94);
    put(&mut w, 1, helper);
    act(&mut w, 0, Action::Use, q + p(0., 2.));
    assert_eq!(w.view.cargo.grip, Grip::Player(0));
    w.view.clock = NIGHT - 1;
    wait(&mut w, 1);
    assert_eq!(w.view.players[0].life, Life::Down);
    assert_eq!(w.view.cargo.grip, Grip::Free);
    let mut solo = Expedition::restore(&w.checkpoint()).unwrap();
    solo.forget(1);
    wait(&mut solo, 21 * HZ);
    assert!(solo.view.wipe && !solo.view.won && !solo.view.players[0].trophy);
    act(&mut solo, 0, Action::New, q);
    assert!(!solo.view.wipe && !solo.view.found && !solo.view.won);
    assert_eq!(solo.view.cargo.item.pos, solo.map.prize);

    let dropped = w.view.cargo.item.pos;
    act(&mut w, 1, Action::Use, dropped);
    assert_eq!(w.view.cargo.grip, Grip::Player(1));
    assert_eq!(w.view.players[0].life, Life::Down);
    assert!(!w.view.won && !w.view.wipe);
}

#[test]
fn a_deceased_crew_member_receives_the_payoff_and_a_late_joiner_does_not() {
    let mut w = Expedition::new(wire::worlds::id(10));
    let q = w.map.den;
    put(&mut w, 0, q + p(0., 0.94));
    w.join(1);
    w.view.clock = NIGHT - 1;
    wait(&mut w, HZ * 21);
    assert_eq!(w.view.players[0].life, Life::Dead);
    assert!(!w.view.wipe);
    let seat = harbor::cradle(w.map.seed, w.view.tick);
    // Retrieve an unsecured prize on deck and guide it into the mount.
    let edge = seat + p(-0.18, 1.16);
    let on_deck = seat + p(-1.03, 0.83);
    w.bodies.recover_cargo(edge);
    put(&mut w, 1, on_deck);
    wait(&mut w, 4 * HZ);
    act(&mut w, 1, Action::Use, edge);
    assert_eq!(w.view.cargo.grip, Grip::Player(1));
    wait(&mut w, HZ);
    act(&mut w, 1, Action::None, seat);
    wait(&mut w, HZ);
    assert!(!w.view.won);
    assert!(
        w.view.players[1].body.pos.dist(on_deck) < 0.34,
        "turning with the relic must not shove the carrier past the socket"
    );
    assert_eq!(
        w.view.handling(&w.map, 1),
        Some(Handling::Land),
        "actor {:?} object {:?} seat {seat:?}",
        w.view.players[1],
        w.view.cargo
    );
    act(&mut w, 1, Action::Use, seat);
    assert_eq!(w.view.cargo.grip, Grip::Stowing(1));
    assert!(!w.view.won);
    let mut w = Expedition::restore(&w.checkpoint()).unwrap();
    wait(&mut w, HZ);
    assert!(w.view.won && w.view.players[0].trophy && w.view.players[1].trophy);
    assert_eq!(w.view.players[0].life, Life::Dead);
    w.join(2);
    assert!(!w.view.players[2].trophy);
    assert_eq!(w.view.cargo.grip, Grip::Secured);
}
