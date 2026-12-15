//! A session owns a single child client and (for solo play) its authority.
//! No branch, development directory, raw endpoint or ticket is accepted in a URL.
use crate::{
    install::{Install, Slot},
    package::binary,
};
use anyhow::{Context, Result, bail, ensure};
use serde::Deserialize;
use std::{
    ffi::OsStr,
    fs,
    io::{BufRead, BufReader, Write},
    net::SocketAddr,
    path::Path,
    process::{Child, Command, ExitStatus, Stdio},
    sync::mpsc,
    thread,
    time::{Duration, Instant},
};

#[derive(Default)]
pub enum Destination {
    #[default]
    Local,
    Island(u64),
    Hosted {
        room: String,
        ticket: Option<u128>,
    },
}

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Seat {
    room: String,
    ticket: String,
}

fn room_name(name: &str) -> Result<String> {
    ensure!(
        (1..=32).contains(&name.len())
            && name
                .bytes()
                .all(|c| c.is_ascii_lowercase() || c.is_ascii_digit() || c == b'-' || c == b'_'),
        "Paste a Labyrinth invitation or room code."
    );
    Ok(name.into())
}

impl Destination {
    pub fn parse(value: &str) -> Result<Self> {
        let text = value.trim();
        let room = text
            .strip_prefix("labyrinth://join/")
            .or_else(|| text.strip_prefix("https://labyrinth.chrisvouga.dev/#"))
            .unwrap_or(text);
        Ok(Self::Hosted {
            room: room_name(room)?,
            ticket: None,
        })
    }

    pub fn argument(value: &OsStr) -> Result<Self> {
        let file;
        let path = if let Some(text) = value.to_str().filter(|s| s.starts_with("file:")) {
            let uri = url::Url::parse(text)?;
            ensure!(
                uri.host_str().is_none() && uri.query().is_none() && uri.fragment().is_none(),
                "Only local seat files are supported."
            );
            file = uri
                .to_file_path()
                .map_err(|_| anyhow::anyhow!("Invalid seat file."))?;
            &file
        } else {
            Path::new(value)
        };
        if path.extension() == Some(OsStr::new("labyrinth")) {
            ensure!(
                path.is_absolute()
                    && !path.to_string_lossy().starts_with("\\")
                    && !path.to_string_lossy().starts_with("//"),
                "Open a local seat file."
            );
            let info = path.symlink_metadata()?;
            ensure!(info.is_file() && info.len() <= 256, "Invalid seat file.");
            let seat: Seat =
                serde_json::from_slice(&fs::read(path)?).context("Invalid seat file.")?;
            let ticket: u128 = seat.ticket.parse().context("Invalid return ticket.")?;
            ensure!(
                ticket != 0 && seat.ticket == ticket.to_string(),
                "Invalid ticket number."
            );
            return Ok(Self::Hosted {
                room: room_name(&seat.room)?,
                ticket: Some(ticket),
            });
        }
        Self::parse(value.to_str().context("Invalid invitation.")?)
    }

    pub fn online(&self) -> bool {
        matches!(self, Self::Hosted { .. })
    }
}

fn program(root: &Path, name: &str) -> Command {
    let mut cmd = Command::new(root.join(binary(name)));
    cmd.current_dir(root).stdin(Stdio::null());
    // Keep tests, private store settings and development content overrides
    // from bleeding into an installed game.
    for (key, _) in std::env::vars_os() {
        let name = key.to_string_lossy();
        if name.starts_with("LAB_") || name.starts_with("LABYRINTH_") {
            cmd.env_remove(key);
        }
    }
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        cmd.creation_flags(0x08000000);
    }
    cmd
}

mod chart;
pub use chart::Chart;

struct Authority(Child);
impl Authority {
    fn address(&mut self) -> Result<SocketAddr> {
        let stdout = self.0.stdout.take().context("No local room output.")?;
        let (send, receive) = mpsc::channel();
        thread::spawn(move || {
            let mut address = String::new();
            let result = BufReader::new(stdout)
                .read_line(&mut address)
                .map(|_| address);
            let _ = send.send(result);
        });
        let raw = receive
            .recv_timeout(Duration::from_secs(30))
            .context("The local room did not start in time.")??;
        let address: SocketAddr = raw
            .trim()
            .parse()
            .context("The local room could not start.")?;
        ensure!(address.ip().is_loopback(), "Invalid local room address.");
        Ok(address)
    }
}
impl Drop for Authority {
    fn drop(&mut self) {
        // Closing the ownership pipe flushes the latest save before rollback.
        drop(self.0.stdin.take());
        let deadline = Instant::now() + Duration::from_secs(15);
        while matches!(self.0.try_wait(), Ok(None)) {
            if Instant::now() >= deadline {
                // The local room is private to the child that already exited.
                // Its checkpoints use atomic replacements.
                let _ = self.0.kill();
                break;
            }
            thread::sleep(Duration::from_millis(20));
        }
        let _ = self.0.wait();
    }
}

pub struct Game {
    client: Child,
    _authority: Option<Authority>,
}

impl Game {
    pub fn start(install: &Install, slot: Slot, destination: &Destination) -> Result<Self> {
        let version = install.version(slot.build);
        let mut client = program(&version, "client");
        client
            .env("LAB_READY_FILE", install.ready())
            .env("LAB_STATE_DIR", &install.root);
        #[cfg(test)]
        client
            .env("LAB_OFFSCREEN", "1")
            .env("LAB_CAPTURE_ONLY", "1")
            .env("LAB_STOP", install.root.join("stop"))
            .stdout(fs::File::create(install.root.join("session.log"))?);
        let mut authority = None;
        let mut credential = None;
        match destination {
            Destination::Hosted { room, ticket } => {
                client.arg("--online").env(
                    "LABYRINTH_JOIN",
                    format!("wss://labyrinth.chrisvouga.dev/rooms/{room}/join"),
                );
                if ticket.is_some() {
                    credential = *ticket;
                    client.stdin(Stdio::piped()).env("LAB_TICKET_STDIN", "1");
                }
            }
            Destination::Local | Destination::Island(_) => {
                let mut server = program(&version, "server");
                let (profile, world) = if let Destination::Island(seed) = *destination {
                    let chart = chart::directory(install, seed);
                    server
                        .env("LAB_ISLAND", &chart)
                        .env("LAB_DESKTOP_WORLD_ID", "1");
                    client.env("LAB_ISLAND", chart);
                    (install.island(slot, seed), seed)
                } else {
                    (install.profile(slot), world_entropy()?)
                };
                let mut room = Authority(
                    server
                        .args(["127.0.0.1:0", &world.to_string()])
                        .arg(profile.join("island.save"))
                        .stdin(Stdio::piped())
                        .stdout(Stdio::piped())
                        .env("LAB_DESKTOP_PIPE", "1")
                        .spawn()?,
                );
                let addr = room.address()?;
                #[cfg(test)]
                let mode = if install.root.join("walk").is_file() {
                    "walk-watch-film"
                } else {
                    ""
                };
                #[cfg(not(test))]
                let mode = "";
                client
                    .arg(addr.to_string())
                    .arg(mode)
                    .arg(profile.join("solo.ticket"));
                authority = Some(room);
            }
        }
        let mut child = client
            .spawn()
            .context("The desktop client failed to start.")?;
        if let Some(token) = credential {
            child
                .stdin
                .take()
                .unwrap()
                .write_all(&token.to_le_bytes())?;
        }
        Ok(Self {
            client: child,
            _authority: authority,
        })
    }

    pub fn wait_for_picture(&mut self, install: &Install) -> Result<Option<ExitStatus>> {
        while !install.started() {
            if let Some(exit) = self.client.try_wait()? {
                if install.started() {
                    break;
                }
                return Ok(Some(exit));
            }
            std::thread::sleep(Duration::from_millis(45));
        }
        Ok(None)
    }

    pub fn wait(&mut self) -> Result<()> {
        if !self.client.wait()?.success() {
            bail!("Game closed unexpectedly. Your progress is saved separately.");
        }
        Ok(())
    }
}

/// Numeric invitations still use the hosted parser. Accept the complete
/// decimal u64 here without rounding, reducing or truncating the value.
pub fn world_seed(text: &str) -> Result<u64> {
    let digits = text.trim();
    ensure!(
        !digits.is_empty() && digits.bytes().all(|b| b.is_ascii_digit()),
        "Enter a whole number from 0 to {}.",
        u64::MAX
    );
    digits
        .parse()
        .with_context(|| format!("The largest seed is {}.", u64::MAX))
}

// Play solo asks the paired authority to choose a catalogue entry. Random
// in the seed editor instead gives the player the complete unsigned number.
pub fn world_entropy() -> Result<u64> {
    let mut bytes = [0; 8];
    getrandom::fill(&mut bytes).map_err(|_| anyhow::anyhow!("No OS randomness"))?;
    Ok(u64::from_le_bytes(bytes))
}
