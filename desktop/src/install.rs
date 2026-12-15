//! Durable release state. A trial gets a copy of the local profile; network
//! tickets live outside both versions. Only a live rendered client can commit.
use crate::{
    channel::{self, Release, Source},
    package,
};
use anyhow::{Context, Result, bail, ensure};
use serde::{Deserialize, Serialize};
use std::{
    fs::{self, File},
    io::Write,
    path::{Path, PathBuf},
};

#[derive(Clone, Copy, PartialEq, Eq, Debug, Serialize, Deserialize)]
pub struct Slot {
    pub build: u64,
    pub profile: u64,
}

#[derive(Default, Serialize, Deserialize)]
struct State {
    active: Option<Slot>,
    previous: Option<Slot>,
    staged: Option<u64>,
    testing: Option<Slot>,
    blocked: Option<u64>,
    high: u64,
    digest: String,
    sequence: u64,
}

pub struct Install {
    pub root: PathBuf,
    state: State,
    _lock: File,
}

pub fn private(path: &Path) -> Result<()> {
    let mut dir = fs::DirBuilder::new();
    dir.recursive(true);
    #[cfg(unix)]
    std::os::unix::fs::DirBuilderExt::mode(&mut dir, 0o700);
    dir.create(path)?;
    ensure!(
        path.symlink_metadata()?.is_dir(),
        "invalid application directory"
    );
    Ok(())
}

impl Install {
    pub fn open(root: PathBuf) -> Result<Self> {
        private(&root)?;
        let lock = File::options()
            .write(true)
            .create(true)
            .truncate(false)
            .open(root.join("session.lock"))?;
        lock.try_lock()
            .context("Labyrinth is already running. Finish that session first.")?;
        let versions = root.join("versions");
        private(&versions)?;
        for entry in versions.read_dir()? {
            let entry = entry?;
            if entry.file_type()?.is_dir()
                && entry.file_name().to_string_lossy().starts_with("staging-")
            {
                fs::remove_dir_all(entry.path())?;
            }
        }
        let state = match fs::read(root.join("state.json")) {
            Ok(bytes) => serde_json::from_slice(&bytes)?,
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => State::default(),
            Err(e) => return Err(e.into()),
        };
        let mut this = Self {
            root,
            state,
            _lock: lock,
        };
        if this.state.testing.is_some() {
            // A power loss between the readiness signal and the pointer swap
            // must not discard a healthy session's progress.
            if this.started() {
                this.confirm()?;
            } else {
                this.reject()?;
            }
        }
        Ok(this)
    }

    fn save(&self) -> Result<()> {
        let mut file = tempfile::NamedTempFile::new_in(&self.root)?;
        file.write_all(&serde_json::to_vec(&self.state)?)?;
        file.as_file().sync_all()?;
        file.persist(self.root.join("state.json"))?;
        #[cfg(unix)]
        File::open(&self.root)?.sync_all()?;
        Ok(())
    }

    pub fn version(&self, build: u64) -> PathBuf {
        self.root.join("versions").join(build.to_string())
    }

    pub fn profile(&self, slot: Slot) -> PathBuf {
        self.root.join("saves").join(slot.profile.to_string())
    }

    pub fn ready(&self) -> PathBuf {
        self.root.join("ready")
    }
    pub fn started(&self) -> bool {
        fs::read(self.ready()).is_ok_and(|b| b == b"ready")
    }
    pub fn active(&self) -> Option<Slot> {
        self.state.active
    }
    pub fn previous(&self) -> bool {
        self.state.previous.is_some()
    }
    pub fn staged(&self) -> Option<u64> {
        self.state.staged
    }
    pub fn testing(&self) -> bool {
        self.state.testing.is_some()
    }

    pub fn check(&self, id: u64, source: &impl Source) -> Result<Release> {
        package::installed(&self.version(id), id, source)
    }

    /// Download and verify a new build without touching the active directory.
    /// Periodic checks can run concurrently with the child game processes.
    pub fn refresh(&mut self, source: &impl Source) -> Result<Release> {
        self.update(source, None)
    }

    // A periodic check has no right to repair a running client. It may only
    // put a newer version beside it. Validate every proposal again at boot.
    // A foreground operation can verify and repair a damaged installation.
    pub fn update(
        &mut self,
        source: &impl Source,
        before_download: Option<&dyn Fn(u64)>,
    ) -> Result<Release> {
        let bytes = source.channel()?;
        let release = channel::verify(&bytes, source)?;
        let id = release.id;
        let digest = channel::Blob::measure(bytes.as_slice())?.sha256;
        ensure!(
            id > self.state.high || (id == self.state.high && digest == self.state.digest),
            "refused an older or conflicting release"
        );
        if id > self.state.high {
            self.state.high = id;
            self.state.digest = digest;
            self.state.staged = None;
            self.save()?;
        }
        let active = self.active().is_some_and(|s| s.build == id);
        if Some(id) == self.state.blocked
            || (before_download.is_none() && (active || self.staged() == Some(id)))
        {
            return Ok(release);
        }
        if self.check(id, source).is_err() {
            if let Some(show) = before_download {
                show(release.native().archive.bytes);
            }
            eprintln!(
                "Downloading desktop build {id} ({:.1} MB)",
                release.native().archive.bytes as f64 / 1e6
            );
            package::stage(
                &self.root.join("versions"),
                &release,
                &bytes,
                source.download(id)?,
            )?;
        }
        if !active && self.state.staged != Some(id) {
            self.state.staged = Some(id);
            self.save()?;
        }
        Ok(release)
    }

    pub fn allow_retry(&mut self) -> Result<()> {
        // A failed first launch has no fallback. Explicit retries are useful
        // once the user has resolved a missing driver or full disk.
        if self.state.active.is_none() && self.state.blocked.take().is_some() {
            self.save()?;
        }
        Ok(())
    }

    pub fn rollback(&mut self, source: &impl Source) -> Result<()> {
        let prior = self.state.previous.context("no previous working build")?;
        self.check(prior.build, source)?;
        self.state.blocked = self.active().map(|s| s.build);
        self.state.staged = Some(prior.build);
        self.save()
    }

    pub fn begin(&mut self, source: &impl Source, online: Option<&Release>) -> Result<Slot> {
        ensure!(!self.testing(), "unfinished launch");
        let _ = fs::remove_file(self.ready());
        ensure!(
            !self.ready().try_exists()?,
            "cannot clear the previous launch signal"
        );
        let id = self
            .staged()
            .or_else(|| self.active().map(|s| s.build))
            .context("first launch requires a verified download")?;
        let release = self.check(id, source)?;
        if online.is_some_and(|live| !live.compatible(&release)) {
            bail!("the room service needs a compatible update. Please try again after delivery");
        }
        if let Some(current) = self.active()
            && current.build == id
        {
            return Ok(current);
        }
        let trial = loop {
            self.state.sequence += 1;
            let candidate = Slot {
                build: id,
                profile: self.state.sequence,
            };
            if !self.profile(candidate).try_exists()? {
                break candidate;
            }
        };
        let next = self.profile(trial);
        private(&next)?;
        if let Some(old) = self.active() {
            for name in ["island.save", "solo.ticket"] {
                let original = self.profile(old).join(name);
                if original.try_exists()? {
                    let copy = next.join(name);
                    fs::copy(original, &copy)?;
                    File::options().write(true).open(copy)?.sync_all()?;
                }
            }
        }
        #[cfg(unix)]
        {
            File::open(&next)?.sync_all()?;
            File::open(next.parent().unwrap())?.sync_all()?;
        }
        self.state.testing = Some(trial);
        self.save()?;
        Ok(trial)
    }

    pub fn confirm(&mut self) -> Result<()> {
        ensure!(self.started(), "the desktop has not reported readiness");
        if let Some(slot) = self.state.testing.take() {
            self.state.previous = self.state.active.replace(slot);
            self.state.staged = None;
            self.save()?;
        }
        Ok(())
    }

    pub fn retry(&mut self) -> Result<()> {
        self.state.testing = None;
        self.save()
    }

    pub fn discard(&mut self) -> Result<()> {
        self.state.staged = None;
        self.save()
    }

    pub fn reject(&mut self) -> Result<()> {
        if let Some(trial) = self.state.testing.take() {
            self.state.blocked = Some(trial.build);
            self.state.staged = None;
            self.save()?;
        }
        Ok(())
    }

    pub fn prune(&self) -> Result<()> {
        // Keep the previous package. Never prune player files here.
        let keep = [
            self.state.active.map(|s| s.build),
            self.state.previous.map(|s| s.build),
            self.state.staged,
            self.state.testing.map(|s| s.build),
        ];
        for entry in self.root.join("versions").read_dir()? {
            let entry = entry?;
            if let Ok(id) = entry.file_name().to_string_lossy().parse::<u64>()
                && !keep.contains(&Some(id))
                && entry.file_type()?.is_dir()
            {
                fs::remove_dir_all(entry.path())?;
            }
        }
        Ok(())
    }
}
