//! Keep the network, decompression and child processes off the window thread.
use crate::{
    channel::{Release, Source},
    install::{Install, UpdateCheck},
    session::{Chart, Destination, Game},
};
use anyhow::{Context, Result, bail};
use std::{
    sync::mpsc::{self, Receiver, Sender},
    thread,
    time::Duration,
};

pub enum Action {
    Play(Destination),
    RollBack,
    Refresh,
    InvalidInvite,
}
pub enum Event {
    Working(String),
    Islands(Vec<u64>),
    Ready {
        status: String,
        online: bool,
        playable: bool,
    },
    Problem(String),
    Playing,
    Finished,
}
enum Boot {
    Game(Game),
    JoinRejected,
    Closed,
}

const CHECK_INTERVAL: Duration = Duration::from_secs(10 * 60);

/// The clock checks for updates while playing, but cannot activate them.
/// Dropping the receiver on exit is safe even during a download.
pub fn monitor(
    install: &mut Install,
    source: &impl Source,
    exit: Receiver<Result<()>>,
    interval: Duration,
) -> Result<()> {
    loop {
        match exit.recv_timeout(interval) {
            Ok(status) => return status,
            Err(mpsc::RecvTimeoutError::Timeout) => {
                if let Err(e) = install.refresh(source) {
                    eprintln!("Background update postponed ({e:#})");
                }
            }
            Err(_) => bail!("lost contact with game"),
        }
    }
}

/// A candidate must open a real room and render frames before it can replace
/// the working version. A rejected room join is retriable on the same build.
pub fn launch(
    install: &mut Install,
    source: &impl Source,
    live: Option<&Release>,
    destination: &Destination,
    progress: &impl Fn(Event) -> bool,
) -> Result<Option<Game>> {
    let online = if destination.online() {
        Some(live.context("Connect to the update service before joining a hosted room.")?)
    } else {
        None
    };
    for attempt in 0..2 {
        let release = match install.select(source, online) {
            Ok(release) => release,
            Err(e) if attempt == 0 && install.active().is_some() && install.staged().is_some() => {
                install.discard()?;
                eprintln!("Cannot activate staged build ({e:#})");
                continue;
            }
            Err(_)
                if attempt == 0
                    && install.previous()
                    && install
                        .active()
                        .is_some_and(|s| install.check(s.build, source).is_err()) =>
            {
                install.rollback(source)?;
                progress(Event::Working(
                    "Recovering from a damaged installation…".into(),
                ));
                continue;
            }
            Err(e) => return Err(e),
        };
        let chart = if let Destination::Island(seed) = *destination {
            if !progress(Event::Working("Preparing the island survey…".into())) {
                return Ok(None);
            }
            Some(Chart::prepare(install, release.id, seed, |stage| {
                progress(Event::Working(stage));
            })?)
        } else {
            None
        };
        // Closing the title during a survey can finish a reusable chart,
        // but must never open the game or leave an update on trial.
        if !progress(Event::Working(format!("Starting build {}…", release.id))) {
            return Ok(None);
        }
        let slot = install.begin_release(&release)?;
        let result = (|| -> Result<Boot> {
            if let Some(chart) = &chart {
                chart.bind(install, slot)?;
            }
            let mut game = Game::start(install, slot, destination)?;
            match game.wait_for_picture(install)? {
                None => Ok(Boot::Game(game)),
                Some(code) if code.success() => Ok(Boot::Closed),
                Some(code) if code.code() == Some(75) && destination.online() => {
                    Ok(Boot::JoinRejected)
                }
                Some(code) => bail!("Client stopped before its first playable frame ({code})."),
            }
        })();
        match result {
            Ok(Boot::Game(game)) => {
                install.confirm()?;
                if let Err(e) = install.prune() {
                    eprintln!("Old package retained ({e})");
                }
                return Ok(Some(game));
            }
            Ok(Boot::Closed) => {
                install.retry()?;
                return Ok(None);
            }
            Ok(Boot::JoinRejected) => {
                install.retry()?;
                bail!("Could not join. Check your invitation, connection and available seats.");
            }
            Err(error) if chart.is_some() => {
                // A particular saved expedition can be incompatible with a
                // build. Keep the build eligible for ordinary and other seeds.
                install.retry()?;
                bail!("Could not open this island. {error:#} Try another seed or Continue solo.");
            }
            Err(error) => {
                let fallback = install.testing() && install.active().is_some();
                install.reject()?;
                if !fallback {
                    return Err(error);
                }
                progress(Event::Working(
                    "Restoring the previous working version…".into(),
                ));
            }
        }
    }
    bail!("Neither version could start. Your saved expedition is intact.")
}

fn refresh(
    install: &mut Install,
    source: &impl Source,
    check: UpdateCheck,
    progress: &impl Fn(Event),
) -> Option<Release> {
    progress(Event::Working("Checking the latest signed build…".into()));
    match install.update(source, check, &|bytes| {
        progress(Event::Working(format!(
            "Downloading {:.1} MB…",
            bytes as f64 / 1e6
        )));
    }) {
        Ok(live) => {
            let id = install
                .staged()
                .or_else(|| install.active().map(|s| s.build));
            let online = id.is_some_and(|id| {
                id == live.id || install.check(id, source).is_ok_and(|r| live.compatible(&r))
            });
            let status = match id {
                Some(id) if id == live.id => format!("Ready   ·   {}", &live.revision[..8]),
                _ if install.failed_trial().is_some() => {
                    "Update failed. Select Check for updates to retry.".into()
                }
                Some(id) => format!("Build {id}   ·   Previous working version"),
                None => "This build could not start. Check for a new version.".into(),
            };
            progress(Event::Ready {
                status,
                online,
                playable: id.is_some(),
            });
            Some(live)
        }
        Err(e) => {
            eprintln!("Could not refresh the release ({e:#})");
            let playable = install.active().is_some() || install.staged().is_some();
            let status = if playable {
                "Update unavailable. Local play is still available."
            } else {
                "First launch needs a signed download. Check your connection and retry."
            };
            progress(Event::Ready {
                status: status.into(),
                online: false,
                playable,
            });
            None
        }
    }
}

pub fn run(
    mut install: Install,
    source: impl Source,
    commands: Receiver<Action>,
    events: Sender<Event>,
) -> Result<()> {
    let progress = |e| {
        let _ = events.send(e);
    };
    progress(Event::Islands(install.islands().unwrap_or_default()));
    let mut live = refresh(&mut install, &source, UpdateCheck::Foreground, &progress);
    loop {
        let destination = match commands.recv_timeout(CHECK_INTERVAL) {
            Ok(Action::Play(dest)) => dest,
            Ok(Action::InvalidInvite) => {
                progress(Event::Problem(
                    "Invalid invitation or seat file. Get a fresh one from the room page.".into(),
                ));
                continue;
            }
            Ok(Action::RollBack) => {
                if let Err(e) = install.rollback(&source) {
                    progress(Event::Problem(e.to_string()));
                    continue;
                }
                Destination::Local
            }
            Ok(Action::Refresh) => {
                live = refresh(&mut install, &source, UpdateCheck::Requested, &progress);
                continue;
            }
            Err(mpsc::RecvTimeoutError::Timeout) => {
                live = refresh(&mut install, &source, UpdateCheck::Foreground, &progress);
                continue;
            }
            Err(_) => return Ok(()),
        };
        // The launcher could have been sitting on the title screen during a deploy.
        if destination.online() {
            live = refresh(&mut install, &source, UpdateCheck::Foreground, &progress);
        }
        let mut game = match launch(
            &mut install,
            &source,
            live.as_ref(),
            &destination,
            &|event| events.send(event).is_ok(),
        ) {
            Ok(Some(child)) => child,
            Ok(None) => {
                progress(Event::Finished);
                return Ok(());
            }
            Err(e) => {
                progress(Event::Problem(e.to_string()));
                continue;
            }
        };
        progress(Event::Playing);
        let (send, exit) = mpsc::channel();
        thread::spawn(move || {
            let result = game.wait();
            drop(game);
            let _ = send.send(result);
        });
        crate::os::background();
        monitor(&mut install, &source, exit, CHECK_INTERVAL)?;
        progress(Event::Finished);
        return Ok(());
    }
}
