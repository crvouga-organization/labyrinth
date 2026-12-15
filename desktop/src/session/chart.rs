//! Charting runs in the signed server, outside the launch trial. The
//! immutable pack survives updates. Every private checkpoint travels with
//! the digest of its own chart, even if that chart has to be recovered.
use super::{Install, Slot, program};
use crate::install::private;
use anyhow::{Context, Result, bail, ensure};
use std::{
    fs::{self, File},
    io::{BufRead, BufReader, Read, Seek, SeekFrom, Write},
    path::PathBuf,
    process::Stdio,
    thread,
};

pub(super) fn directory(install: &Install, seed: u64) -> PathBuf {
    install
        .root
        .join("islands")
        .join(seed.to_string())
        .join("cartography")
}

pub struct Chart {
    seed: u64,
    digest: [u8; 32],
}

impl Chart {
    pub fn prepare(
        install: &Install,
        build: u64,
        seed: u64,
        progress: impl Fn(String),
    ) -> Result<Self> {
        let dir = directory(install, seed);
        private(dir.parent().unwrap())?;
        let mut child = program(&install.version(build), "server")
            .arg("--create-world")
            .arg(seed.to_string())
            .arg(&dir)
            .stdout(Stdio::piped())
            .stderr(Stdio::piped())
            .spawn()
            .context("Could not start the island survey. Check for updates and try again.")?;
        let stages = BufReader::new(child.stdout.take().unwrap());
        // Drain diagnostics concurrently so even a long explanation cannot
        // block the compiler while the title is waiting for its next stage.
        let finished = thread::spawn(move || child.wait_with_output());
        let reported = stages.lines().try_for_each(|line| -> std::io::Result<()> {
            let line = line?;
            if !line.trim().is_empty() {
                progress(line);
            }
            Ok(())
        });
        let output = finished
            .join()
            .ok()
            .context("Island survey interrupted.")??;
        if !output.status.success() {
            let reason = String::from_utf8_lossy(&output.stderr);
            let reason = reason.trim();
            if reason.is_empty() {
                bail!("Could not chart seed {seed}. Check for updates or try another seed.");
            }
            bail!("Could not chart seed {seed}. {reason}");
        }
        reported?;
        // The server verifies the BLAKE3 footer on every cache hit. Read
        // only that footer, never a second in-memory copy of the island.
        let mut pack = File::open(dir.join("island.pack"))
            .context("The island chart is missing. Please try the survey again.")?;
        let mut digest = [0; 32];
        pack.seek(SeekFrom::End(-32))
            .context("Incomplete island chart.")?;
        pack.read_exact(&mut digest)?;
        if let Some(slot) = install.active() {
            let saved = install.island(slot, seed);
            if saved.join("island.save").try_exists()? {
                ensure!(
                    fs::read(saved.join("chart.digest")).is_ok_and(|d| d == digest),
                    "Seed {seed} has a different saved chart. Restore the original chart and save together or choose another seed."
                );
            }
        }
        Ok(Self { seed, digest })
    }

    pub fn bind(&self, install: &Install, slot: Slot) -> Result<()> {
        let profile = install.island(slot, self.seed);
        private(&profile)?;
        let stamp = profile.join("chart.digest");
        if fs::read(&stamp).is_ok_and(|d| d == self.digest) {
            return Ok(());
        }
        ensure!(
            !profile.join("island.save").try_exists()?,
            "The saved chart has changed."
        );
        let mut file = tempfile::NamedTempFile::new_in(&profile)?;
        file.write_all(&self.digest)?;
        file.as_file().sync_all()?;
        file.persist(&stamp)?;
        #[cfg(unix)]
        File::open(&profile)?.sync_all()?;
        Ok(())
    }
}
