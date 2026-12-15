#![cfg_attr(all(windows, not(debug_assertions)), windows_subsystem = "windows")]

mod channel;
mod driver;
mod install;
mod os;
mod package;
mod session;
#[cfg(test)]
mod tests;
mod window;

use anyhow::{Context, Result, ensure};
use channel::Production;
use std::{
    env,
    ffi::OsString,
    fs::{self, File},
    io::Read,
    path::Path,
    sync::mpsc,
    thread,
};

/// Exercise the exact shipping trust policy, archive extraction and installed
/// file validation in CI. This path never activates code or writes player data.
fn verify_channel(file: &Path, archive: Option<&Path>) -> Result<()> {
    let mut bytes = vec![];
    File::open(file)?
        .take(channel::PROOF_LIMIT + 1)
        .read_to_end(&mut bytes)?;
    let release = channel::verify(&bytes, &Production)?;
    if let Some(path) = archive {
        let scratch = tempfile::tempdir()?;
        let staged = package::stage(scratch.path(), &release, &bytes, File::open(path)?)?;
        package::installed(&staged, release.id, &Production)?;
    }
    println!(
        "Verified {} desktop build {} at {}",
        channel::platform(),
        release.id,
        release.revision
    );
    Ok(())
}

fn main() -> Result<()> {
    let args: Vec<OsString> = env::args_os().skip(1).collect();
    if args.first().is_some_and(|s| s == "--check-build") {
        let stamp = option_env!("LAB_LAUNCHER_BUILD").context("unstamped launcher")?;
        ensure!(
            args.get(1).is_some_and(|s| s == stamp),
            "different launcher build"
        );
        ensure!(
            args.get(2).is_some_and(|s| s == channel::platform()),
            "different platform"
        );
        return Ok(());
    }
    if args.first().is_some_and(|s| s == "--verify-channel") {
        ensure!(
            (2..=3).contains(&args.len()),
            "usage: --verify-channel FILE [ARCHIVE]"
        );
        return verify_channel(Path::new(&args[1]), args.get(2).map(Path::new));
    }
    ensure!(args.len() <= 1, "Pass one invitation or private ticket.");
    let root = os::data()?;
    let exe = fs::canonicalize(env::current_exe()?)?;
    os::installed_entry(&root, &exe)?;
    let mut store = match install::Install::open(root.clone()) {
        Ok(store) => store,
        Err(error) => return window::notice(&error.to_string()),
    };
    // The stable starter authenticates its active driver before delegation.
    // There is no option to supply a path, public key, host or channel.
    if !exe.starts_with(root.join("versions")) {
        if let Err(e) = os::register(&root, &exe) {
            eprintln!(
                "Could not register desktop invitations. You can still paste one here ({e:#})."
            );
        }
        if let Some(current) = store.active()
            && store.check(current.build, &Production).is_ok()
        {
            let path = store
                .version(current.build)
                .join(package::binary("launcher"));
            if channel::Blob::measure(File::open(&exe)?)?
                != channel::Blob::measure(File::open(&path)?)?
            {
                drop(store);
                if std::process::Command::new(path)
                    .args(&args)
                    .status()
                    .is_ok_and(|e| e.success())
                {
                    return Ok(());
                }
                store = install::Install::open(root)?;
            }
        }
    }
    let resume = store
        .active()
        .is_some_and(|slot| store.profile(slot).join("island.save").is_file());
    let previous = store.previous();
    let (send, commands) = mpsc::channel();
    let (events, display) = mpsc::channel();
    if let Some(input) = args.first() {
        let action = match session::Destination::argument(input) {
            Ok(dest) => driver::Action::Play(dest),
            Err(_) => driver::Action::InvalidInvite,
        };
        let _ = send.send(action);
    }
    let worker = thread::spawn(move || {
        let result = driver::run(store, Production, commands, events.clone());
        if let Err(e) = &result {
            let _ = events.send(driver::Event::Problem(e.to_string()));
        }
        result
    });
    // A running game has no launcher window, graphics context or redraw loop.
    window::show(display, send, resume, previous)?;
    worker
        .join()
        .ok()
        .context("The desktop updater stopped unexpectedly.")?
}
