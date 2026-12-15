use super::*;
use crate::session::world_seed;

#[test]
fn full_decimal_ids_are_separate_from_numeric_invitations() -> Result<()> {
    for seed in [0, 1, 32, 33, 9_007_199_254_740_993, u64::MAX] {
        assert_eq!(world_seed(&format!(" {seed} "))?, seed);
        assert!(Destination::parse(&seed.to_string())?.online());
        assert!(!Destination::Island(seed).online());
    }
    assert_eq!(world_seed("0007")?, 7);
    for value in [
        "",
        " ",
        "+1",
        "-1",
        "3.5",
        "1/2",
        "7e2",
        "0x7",
        "18446744073709551616",
    ] {
        assert!(world_seed(value).is_err());
    }
    Ok(())
}

#[test]
fn upgrades_copy_every_seed_checkpoint_and_leave_the_prior_profile_intact() -> Result<()> {
    let tmp = tempfile::tempdir()?;
    let mut store = Install::open(tmp.path().join("home"))?;
    let first = small(tmp.path(), 1)?;
    let second = small(tmp.path(), 2)?;
    store.refresh(&first)?;
    let old = store.begin(&first, None)?;
    fs::write(store.profile(old).join("island.save"), b"ordinary voyage")?;
    let seeds = [0, 1, 32, 33, u64::MAX];
    for seed in seeds {
        let save = store.island(old, seed);
        fs::create_dir_all(&save)?;
        fs::write(save.join("island.save"), seed.to_le_bytes())?;
        fs::write(save.join("solo.ticket"), seed.to_string())?;
        fs::write(save.join("chart.digest"), [seed as u8; 32])?;
    }
    fs::write(store.ready(), b"ready")?;
    store.confirm()?;
    assert_eq!(store.islands()?, seeds);
    store.refresh(&second)?;
    let trial = store.begin(&second, None)?;
    for seed in seeds {
        for file in ["island.save", "solo.ticket", "chart.digest"] {
            let original = store.island(old, seed).join(file);
            let copy = store.island(trial, seed).join(file);
            assert_eq!(fs::read(&original)?, fs::read(&copy)?);
            fs::write(&copy, b"changed on trial")?;
            assert_ne!(fs::read(original)?, fs::read(copy)?);
        }
    }
    store.reject()?;
    assert_eq!(store.active(), Some(old));
    assert_eq!(
        fs::read(store.profile(old).join("island.save"))?,
        b"ordinary voyage"
    );
    Ok(())
}

#[cfg(unix)]
#[test]
fn a_rejected_survey_never_enters_a_launch_trial() -> Result<()> {
    let tmp = tempfile::tempdir()?;
    let root = tmp.path().join("home");
    let mut store = Install::open(root.clone())?;
    let first = small(tmp.path(), 1)?;
    store.refresh(&first)?;
    let old = store.begin(&first, None)?;
    fs::write(store.profile(old).join("island.save"), b"unchanged")?;
    fs::write(store.ready(), b"ready")?;
    store.confirm()?;
    let second = fixture(
        tmp.path(),
        2,
        1,
        r#"#!/bin/sh
set -eu
test "$1" = "--create-world"
test "$2" = "18446744073709551615"
printf '2/24  Shaping the coast and rivers\n'
printf '%90000s' '' >&2
printf 'No navigable landing. Try another seed.\n' >&2
exit 1
"#,
    )?;
    store.refresh(&second)?;
    let progress = std::cell::RefCell::new(Vec::new());
    let error = driver::launch(
        &mut store,
        &second,
        None,
        &Destination::Island(u64::MAX),
        &|event| {
            if let driver::Event::Working(line) = event {
                let state: Value =
                    serde_json::from_slice(&fs::read(root.join("state.json")).unwrap()).unwrap();
                assert!(state["testing"].is_null());
                progress.borrow_mut().push(line);
            }
            true
        },
    )
    .err()
    .context("expected a rejected survey")?;
    assert!(error.to_string().contains("No navigable landing."));
    assert!(
        progress
            .borrow()
            .iter()
            .any(|s| s == "2/24  Shaping the coast and rivers")
    );
    drop(store);
    let store = Install::open(root)?;
    assert_eq!(store.active(), Some(old));
    assert_eq!(store.staged(), Some(2));
    assert_eq!(store.failed_trial(), None);
    assert!(!store.testing());
    assert_eq!(
        fs::read(store.profile(old).join("island.save"))?,
        b"unchanged"
    );
    Ok(())
}

// Three tiny signed stand-ins exercise the exact packaged command and
// progress pipes without a socket, renderer, audio device or network.
#[cfg(unix)]
#[test]
fn generated_world_reopens_offline_and_refuses_a_different_chart() -> Result<()> {
    let tmp = tempfile::tempdir()?;
    let root = tmp.path().join("profile with spaces");
    let mut store = Install::open(root.clone())?;
    let source = fixture(
        tmp.path(),
        1,
        1,
        r#"#!/bin/sh
set -eu
id=18446744073709551615
case "$1" in
--create-world)
    test "$2" = "$id"
    test "$#" = 3
    if test -f "$3/island.pack"; then
        echo 'Reopening your island'
    else
        mkdir -p "$3"
        printf 'chart0123456789abcdef0123456789abcdef' > "$3/island.pack"
        echo 'Chart ready'
    fi ;;
127.0.0.1:0)
    test "$LAB_DESKTOP_PIPE" = 1
    test "$LAB_DESKTOP_WORLD_ID" = 1
    test "$2" = "$id"
    test -f "$LAB_ISLAND/island.pack"
    printf '%s\n' "$LAB_ISLAND" >> "$3"
    echo 127.0.0.1:4242
    cat >/dev/null ;;
127.0.0.1:4242)
    test "$LAB_OFFSCREEN" = 1
    test "$LAB_CAPTURE_ONLY" = 1
    test "$LAB_ISLAND" = "$LAB_STATE_DIR/islands/$id/cartography"
    printf 'private\n' >> "$3"
    printf ready > "$LAB_READY_FILE" ;;
*) exit 1 ;;
esac
"#,
    )?;
    store.refresh(&source)?;
    let seed = u64::MAX;
    let dest = Destination::Island(seed);
    let dir = root
        .join("islands")
        .join(seed.to_string())
        .join("cartography");
    // A closed title leaves only a verified cache, never an unseen game.
    assert!(
        driver::launch(&mut store, &source, None, &dest, &|event| {
            !matches!(event, driver::Event::Working(s) if s.starts_with("Starting build"))
        })?
        .is_none()
    );
    assert!(!store.testing() && store.active().is_none());
    assert!(dir.join("island.pack").is_file());
    for n in 1..=2 {
        let reopened = std::cell::Cell::new(false);
        let mut game = driver::launch(&mut store, &source, None, &dest, &|event| {
            if matches!(event, driver::Event::Working(s) if s == "Reopening your island") {
                reopened.set(true);
            }
            true
        })?
        .context("the fixture never became ready")?;
        game.wait()?;
        drop(game);
        assert!(reopened.get());
        let slot = store.active().unwrap();
        let save = store.island(slot, seed);
        assert_eq!(
            fs::read_to_string(save.join("island.save"))?,
            format!("{}\n", dir.display()).repeat(n)
        );
        assert_eq!(
            fs::read_to_string(save.join("solo.ticket"))?,
            "private\n".repeat(n)
        );
        assert!(!store.profile(slot).join("island.save").exists());
    }
    fs::write(dir.join("island.pack"), [0; 64])?;
    let error = driver::launch(&mut store, &source, None, &dest, &|_| true)
        .err()
        .context("a different chart must not open the save")?;
    assert!(error.to_string().contains("different saved chart"));
    assert_eq!(store.islands()?, [seed]);
    assert_eq!(store.failed_trial(), None);
    Ok(())
}
