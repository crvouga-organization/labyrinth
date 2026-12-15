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

#[derive(Clone, Copy, PartialEq, Eq)]
pub enum UpdateCheck {
    Background,
    Foreground,
    Requested,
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

    pub fn island(&self, slot: Slot, seed: u64) -> PathBuf {
        self.profile(slot).join("islands").join(seed.to_string())
    }

    /// Only canonical decimal names belong to a seeded expedition. List
    /// saves without opening their charts, which can be large or offline.
    pub fn islands(&self) -> Result<Vec<u64>> {
        let Some(slot) = self.active() else {
            return Ok(Vec::new());
        };
        let path = self.profile(slot).join("islands");
        if !path.try_exists()? {
            return Ok(Vec::new());
        }
        let mut seeds = Vec::new();
        for entry in path.read_dir()? {
            let entry = entry?;
            if entry.file_type()?.is_dir()
                && let Ok(seed) = entry.file_name().to_string_lossy().parse::<u64>()
                && entry.file_name() == seed.to_string().as_str()
                && entry.path().join("island.save").is_file()
            {
                seeds.push(seed);
            }
        }
        seeds.sort_unstable();
        Ok(seeds)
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
        self.update(source, UpdateCheck::Background, &|_| {})
    }

    // A rollback blocks a working build. It is active while the rollback is
    // pending and previous once confirmed. A rejected update owns neither slot.
    pub fn failed_trial(&self) -> Option<u64> {
        self.state.blocked.filter(|&id| {
            id == self.state.high
                && ![self.state.active, self.state.previous]
                    .into_iter()
                    .flatten()
                    .any(|slot| slot.build == id)
        })
    }

    // A periodic check has no right to repair a running client. It may only
    // put a newer version beside it. Validate every proposal again at boot.
    // A foreground operation can verify and repair a damaged installation.
    pub fn update(
        &mut self,
        source: &impl Source,
        check: UpdateCheck,
        before_download: &dyn Fn(u64),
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
        let retry = check == UpdateCheck::Requested && self.failed_trial() == Some(id);
        if (Some(id) == self.state.blocked && !retry)
            || (check == UpdateCheck::Background && (active || self.staged() == Some(id)))
        {
            return Ok(release);
        }
        if self.check(id, source).is_err() {
            before_download(release.native().archive.bytes);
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
            // A failed check or download must leave automatic retries blocked.
            if retry {
                self.state.blocked = None;
            }
            self.state.staged = Some(id);
            self.save()?;
        }
        Ok(release)
    }

    pub fn rollback(&mut self, source: &impl Source) -> Result<()> {
        let prior = self.state.previous.context("no previous working build")?;
        self.check(prior.build, source)?;
        self.state.blocked = self.active().map(|s| s.build);
        self.state.staged = Some(prior.build);
        self.save()
    }

    #[cfg(test)]
    pub fn begin(&mut self, source: &impl Source, online: Option<&Release>) -> Result<Slot> {
        let release = self.select(source, online)?;
        self.begin_release(&release)
    }

    /// Authenticate the exact server before it can prepare an island.
    /// No trial is in progress while a player waits for the survey.
    pub fn select(&self, source: &impl Source, online: Option<&Release>) -> Result<Release> {
        ensure!(!self.testing(), "unfinished launch");
        let id = self
            .staged()
            .or_else(|| self.active().map(|s| s.build))
            .context("first launch requires a verified download")?;
        let release = self.check(id, source)?;
        if online.is_some_and(|live| !live.compatible(&release)) {
            if self.failed_trial().is_some() {
                bail!("Update failed. Select Check for updates to retry.");
            }
            bail!("the room service needs a compatible update. Please try again after delivery");
        }
        Ok(release)
    }

    pub fn begin_release(&mut self, release: &Release) -> Result<Slot> {
        let id = release.id;
        let _ = fs::remove_file(self.ready());
        ensure!(
            !self.ready().try_exists()?,
            "cannot clear the previous launch signal"
        );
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
            copy_save(&self.profile(old), &next)?;
            // One private snapshot per expedition. Immutable charts live
            // outside the trial and never get duplicated by an update.
            for seed in self.islands()? {
                let dest = self.island(trial, seed);
                private(&dest)?;
                copy_save(&self.island(old, seed), &dest)?;
                #[cfg(unix)]
                File::open(&dest)?.sync_all()?;
            }
        }
        #[cfg(unix)]
        {
            if next.join("islands").is_dir() {
                File::open(next.join("islands"))?.sync_all()?;
            }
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
            self.failed_trial(),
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

fn copy_save(from: &Path, to: &Path) -> Result<()> {
    for name in ["island.save", "solo.ticket", "chart.digest"] {
        let original = from.join(name);
        if original.try_exists()? {
            let copy = to.join(name);
            fs::copy(original, &copy)?;
            File::options().write(true).open(copy)?.sync_all()?;
        }
    }
    Ok(())
}
