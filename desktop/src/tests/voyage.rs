//! Explicit end-to-end trial using two real native releases on a private display.
use super::*;
use std::time::Instant;

fn archive(dir: &Path, id: u64, snapshot: &Path, bad: bool) -> Result<Local> {
    fn assets(paths: &mut BTreeMap<String, PathBuf>, path: &Path, prefix: &str) -> Result<()> {
        for item in path.read_dir()? {
            let entry = item?;
            let name = format!("{prefix}/{}", entry.file_name().to_string_lossy());
            if entry.file_type()?.is_dir() {
                assets(paths, &entry.path(), &name)?;
            } else if name.ends_with(".wgsl")
                || name.ends_with(".glb")
                || name.ends_with("asset.json")
            {
                paths.insert(name, entry.path());
            }
        }
        Ok(())
    }
    let client = if bad {
        PathBuf::from("/bin/false")
    } else {
        snapshot.join("client")
    };
    let mut paths = BTreeMap::from([
        (binary("client"), client),
        (binary("server"), snapshot.join("server")),
        (binary("launcher"), std::env::current_exe()?),
    ]);
    assets(&mut paths, &snapshot.join("assets"), "client/assets")?;
    let version = if id == 1 {
        "LAB_TEST_V1_PROTOCOL"
    } else {
        "LAB_TEST_V2_PROTOCOL"
    };
    build(dir, id, std::env::var(version)?.parse()?, paths)
}

fn shutdown(mut game: crate::session::Game, install: &Install) -> Result<String> {
    let stop = install.root.join("stop");
    fs::write(&stop, b"end session")?;
    let start = Instant::now();
    game.wait()?;
    drop(game);
    ensure!(start.elapsed() < Duration::from_secs(10));
    fs::remove_file(stop)?;
    Ok(fs::read_to_string(install.root.join("session.log"))?)
}

fn coords(line: &str) -> Result<(u64, f32, f32)> {
    let mut fields = line
        .split_whitespace()
        .filter_map(|word| word.split_once('=').map(|pair| pair.1));
    Ok((
        fields.next().context("tick")?.parse()?,
        fields.next().context("x")?.parse()?,
        fields.next().context("z")?.parse()?,
    ))
}

#[test]
#[ignore = "Run desktop/trial.py with two native snapshots on the private Linux review display"]
fn installed_native_reconnect() -> Result<()> {
    let images =
        PathBuf::from(std::env::var_os("LAB_TEST_BUILDS").context("missing trial snapshots")?);
    let tmp = tempfile::tempdir_in(&images)?;
    let root = tmp.path().join("home");
    let mut store = Install::open(root.clone())?;
    let first = archive(tmp.path(), 1, &images.join("v1"), false)?;
    let second = archive(tmp.path(), 2, &images.join("v2"), false)?;
    let fails = archive(tmp.path(), 3, &images.join("v2"), true)?;
    let report = |event| {
        if let driver::Event::Working(text) = event {
            eprintln!("{text}");
        }
        true
    };
    let initial = store.refresh(&first)?;
    let one = &initial.native().files[&binary("client")];
    let release = channel::verify(&second.proof, &second)?;
    let two = &release.native().files[&binary("client")];
    ensure!(one != two, "Supply two distinct compiled clients");
    eprintln!("native client SHA-256 {} -> {}", one.sha256, two.sha256);
    fs::write(root.join("walk"), b"")?;
    let game = driver::launch(&mut store, &first, None, &Destination::Local, &report)?
        .context("first build closed")?;
    let first_slot = store.active().unwrap();
    let first_profile = store.profile(first_slot);
    let deadline = Instant::now() + Duration::from_secs(75);
    let (send, exit) = mpsc::channel();
    let observer = root.join("session.log");
    thread::spawn(move || {
        // Allow a periodic update check. Require travel beyond the 27 m
        // arrival and the pier, then two seconds at rest. A generated street
        // can lead in any direction and has no fixed completion tick.
        thread::sleep(Duration::from_secs(5));
        while Instant::now() < deadline {
            if fs::read_to_string(&observer).is_ok_and(|s| {
                let Some((_, x, z)) = s
                    .lines()
                    .find(|l| l.starts_with("joined at tick="))
                    .and_then(|line| coords(line).ok())
                else {
                    return false;
                };
                let mut walks = s
                    .lines()
                    .rev()
                    .filter(|l| l.starts_with("walk tick="))
                    .filter_map(|line| coords(line).ok());
                let Some((tick, a, b)) = walks.next() else {
                    return false;
                };
                tick >= 600
                    && (a - x).hypot(b - z) > 44.
                    && walks
                        .take_while(|&(_, u, v)| (a - u).hypot(b - v) < 0.05)
                        .any(|(t, _, _)| tick >= t + 60)
            }) {
                let _ = send.send(Ok(()));
                return;
            }
            thread::sleep(Duration::from_millis(50));
        }
        let _ = send.send(Err(anyhow::anyhow!(
            "automatic walk failed to reach the village"
        )));
    });
    driver::monitor(&mut store, &second, exit, Duration::from_secs(4))?;
    ensure!(store.active() == Some(first_slot) && store.staged() == Some(2));
    let log = shutdown(game, &store)?;
    fs::remove_file(root.join("walk"))?;
    let last = coords(
        log.lines()
            .rev()
            .find(|l| l.starts_with("walk tick="))
            .context("no last frame")?,
    )?;
    let start = coords(
        log.lines()
            .find(|l| l.starts_with("joined at tick="))
            .context("no arrival")?,
    )?;
    ensure!(last.0 >= 600 && (last.1 - start.1).hypot(last.2 - start.2) > 44.);
    let ticket = fs::read(first_profile.join("solo.ticket"))?;
    let checkpoint = fs::read(first_profile.join("island.save"))?;
    drop(store);
    let mut store = Install::open(root.clone())?;
    let game = driver::launch(&mut store, &second, None, &Destination::Local, &report)?
        .context("new build closed")?;
    let log = shutdown(game, &store)?;
    let joined = coords(
        log.lines()
            .find(|l| l.starts_with("joined at tick="))
            .context("no reconnect")?,
    )?;
    eprintln!("last walk (tick, x, z) {last:?}, joined {joined:?}");
    ensure!(joined.0 >= last.0 && joined.0 < last.0 + 60);
    ensure!((last.1 - joined.1).abs() < 0.15 && (last.2 - joined.2).abs() < 0.15);
    let healthy = store.active().unwrap();
    ensure!(healthy.build == 2 && healthy.profile != first_slot.profile);
    ensure!(fs::read(store.profile(healthy).join("solo.ticket"))? == ticket);
    ensure!(fs::read(first_profile.join("island.save"))? == checkpoint);
    store.refresh(&fails)?;
    let game = driver::launch(&mut store, &fails, None, &Destination::Local, &report)?
        .context("rollback closed")?;
    let log = shutdown(game, &store)?;
    let retried = coords(
        log.lines()
            .find(|l| l.starts_with("joined at tick="))
            .context("no recovered join")?,
    )?;
    eprintln!("failed-launch rollback rejoined {retried:?}");
    ensure!(retried.0 >= joined.0 && store.active() == Some(healthy));
    ensure!(store.staged().is_none());
    Ok(())
}
