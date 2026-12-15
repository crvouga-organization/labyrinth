use super::*;
use crate::install::Slot;

fn activate(store: &mut Install, source: &Local) -> Result<Slot> {
    store.refresh(source)?;
    let slot = store.begin(source, None)?;
    fs::write(store.ready(), b"ready")?;
    store.confirm()?;
    Ok(slot)
}

#[test]
fn a_failed_retry_stays_blocked_until_verified_on_request() -> Result<()> {
    let tmp = tempfile::tempdir()?;
    let mut store = Install::open(tmp.path().join("home"))?;
    let first = small(tmp.path(), 1)?;
    let second = fixture(tmp.path(), 2, 1, b"test program 2")?;
    let active = activate(&mut store, &first)?;
    let live = store.refresh(&second)?;
    let trial = store.begin(&second, Some(&live))?;
    store.reject()?;
    let client = store.version(trial.build).join(binary("client"));
    fs::write(&client, b"damaged")?;
    let intact = fs::read(&second.archive)?;
    fs::write(&second.archive, b"incomplete")?;
    assert!(
        store
            .update(&second, UpdateCheck::Requested, &|_| {})
            .is_err()
    );
    store.refresh(&second)?;
    assert_eq!(store.active(), Some(active));
    assert_eq!(store.staged(), None);
    // The working client still matches this authority and may join.
    assert_eq!(store.begin(&second, Some(&live))?, active);
    fs::write(&second.archive, intact)?;
    store.update(&second, UpdateCheck::Requested, &|_| {})?;
    assert_eq!(fs::read(client)?, b"test program 2");
    let retry = store.begin(&second, Some(&live))?;
    assert_eq!(retry.build, trial.build);
    assert_ne!(retry.profile, trial.profile);
    assert_eq!(store.active(), Some(active));
    Ok(())
}

#[test]
fn checking_for_updates_respects_a_deliberate_rollback() -> Result<()> {
    let tmp = tempfile::tempdir()?;
    let mut store = Install::open(tmp.path().join("home"))?;
    let first = small(tmp.path(), 1)?;
    let second = small(tmp.path(), 2)?;
    activate(&mut store, &first)?;
    activate(&mut store, &second)?;
    store.rollback(&second)?;
    store.update(&second, UpdateCheck::Requested, &|_| {})?;
    assert_eq!(store.staged(), Some(1));
    let previous = activate(&mut store, &second)?;
    assert_eq!(previous.build, 1);
    let live = store.update(&second, UpdateCheck::Requested, &|_| {})?;
    assert_eq!(store.staged(), None);
    assert!(store.begin(&second, Some(&live)).is_err());
    assert_eq!(store.begin(&second, None)?, previous);
    store.refresh(&small(tmp.path(), 3)?)?;
    assert_eq!(store.staged(), Some(3));
    Ok(())
}

#[cfg(unix)]
#[test]
fn check_for_updates_retries_a_failed_trial_and_allows_hosted_play() -> Result<()> {
    let tmp = tempfile::tempdir()?;
    let root = tmp.path().join("home");
    let mut store = Install::open(root.clone())?;
    let first = small(tmp.path(), 1)?;
    let old = activate(&mut store, &first)?;
    let original = store.profile(old);
    fs::write(original.join("island.save"), b"saved expedition")?;
    fs::write(original.join("solo.ticket"), b"123")?;
    // This signed fixture checks the hosted launch arguments without opening a
    // socket or renderer. Its first start fails before the readiness signal.
    let second = fixture(
        tmp.path(),
        2,
        2,
        r#"#!/bin/sh
set -eu
test "$1" = "--online"
test "$LABYRINTH_JOIN" = "wss://labyrinth.chrisvouga.dev/rooms/test/join"
test -f "$LAB_STATE_DIR/recovered"
printf ready > "$LAB_READY_FILE"
"#,
    )?;
    let live = store.refresh(&second)?;
    let invite = Destination::parse("test")?;
    assert!(driver::launch(&mut store, &second, Some(&live), &invite, &|_| true).is_err());
    assert_eq!(store.failed_trial(), Some(2));
    assert_eq!(store.active(), Some(old));
    store.prune()?;
    drop(store);

    // Reuse the verified installation. Any forced download now fails.
    fs::remove_file(&second.archive)?;
    fs::write(root.join("recovered"), b"")?;
    let mut store = Install::open(root.clone())?;
    store.refresh(&second)?;
    assert_eq!(store.staged(), None);
    let (send, commands) = mpsc::channel();
    send.send(driver::Action::Refresh).unwrap();
    send.send(driver::Action::Play(invite)).unwrap();
    drop(send);
    let (events, receive) = mpsc::channel();
    driver::run(store, second, commands, events)?;
    let mut online = vec![];
    let mut playing = false;
    for event in receive {
        match event {
            driver::Event::Ready {
                online: can_join, ..
            } => online.push(can_join),
            driver::Event::Playing => playing = true,
            driver::Event::Problem(reason) => panic!("{reason}"),
            _ => {}
        }
    }
    // Startup, explicit check, then the mandatory pre-join check.
    assert_eq!(online, [false, true, true]);
    assert!(playing);
    let store = Install::open(root)?;
    let active = store.active().unwrap();
    assert_eq!(active.build, 2);
    assert_ne!(active.profile, old.profile);
    assert!(store.previous());
    for path in [original, store.profile(active)] {
        assert_eq!(fs::read(path.join("island.save"))?, b"saved expedition");
        assert_eq!(fs::read(path.join("solo.ticket"))?, b"123");
    }
    Ok(())
}
