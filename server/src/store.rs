//! Persistence stays outside the simulation. The leading generation,
//! accounts and expedition bytes are identical to the original file format.
mod http;
#[cfg(test)]
mod tests;

use super::{Account, Room};
use bincode::Options;
use http::{Http, MAX_SAVE};
use serde::{Deserialize, Serialize};
use sim::Expedition;
use std::{
    fs,
    io::{Cursor, Write},
    path::PathBuf,
};
use wire::{MAX, Result};

const MAX_GENERATION: u64 = (1 << 53) - 1;
const CLAIM_TAG: &[u8] = b"CLM1";

#[derive(Serialize, Deserialize)]
pub(super) struct Claim {
    run: u32,
    ticket: u128,
}

pub(super) enum Storage {
    Memory,
    // Keep the OS lease across atomic renames for the authority's lifetime.
    Local { path: PathBuf, _lease: fs::File },
    Private(Http),
}

impl Room {
    pub fn open(seed: u64, save: Option<PathBuf>) -> Result<Self> {
        let Some(path) = save else {
            return Ok(Self::fixture(Expedition::try_new(seed)?));
        };
        if let Some(dir) = path.parent() {
            fs::create_dir_all(dir)?;
        }
        let lock = fs::OpenOptions::new()
            .create(true)
            .write(true)
            .truncate(false)
            .open(path.with_extension("lease"))?;
        lock.try_lock().map_err(|e| {
            format!(
                "cannot acquire {} (close any other copy of this room): {e}",
                path.display()
            )
        })?;
        let mut room = match fs::read(&path) {
            Ok(bytes) => Self::decode(&bytes)?,
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => {
                Self::fixture(Expedition::try_new(seed)?)
            }
            Err(e) => return Err(e.into()),
        };
        room.storage = Storage::Local { path, _lease: lock };
        Ok(room)
    }

    /// A named room keeps the exact survey independently of short, frequent
    /// checkpoints. Never regenerate underneath a live crew or an old save.
    pub fn seeded(seed: u64, url: &str) -> Result<Self> {
        let http = Http::new(url)?;
        match http.chart()? {
            Some(bytes) => {
                let cached = wire::chart::Chart::decode(&bytes)?;
                if cached.seed != seed {
                    return Err("room seed disagrees with stored survey".into());
                }
                wire::chart::mount(cached)?;
            }
            None => {
                if http.load()?.is_some() {
                    return Err("saved room has lost its original survey".into());
                }
                let data = cartography::generate(seed)?;
                Self::verify_chart()?;
                if !http.write("PUT", "/chart", &data)? {
                    return Err("failed to persist the room survey".into());
                }
            }
        }
        Self::hosted(seed, url)
    }

    pub fn verify_chart() -> Result<()> {
        for &id in wire::worlds::installed() {
            let game = Expedition::try_new(id)?;
            Expedition::restore(&game.checkpoint())?;
        }
        Ok(())
    }

    pub fn hosted(seed: u64, url: &str) -> Result<Self> {
        let http = Http::new(url)?;
        let mut room = match http.load()? {
            None => Self::fixture(Expedition::try_new(seed)?),
            Some(bytes) => Self::decode(&bytes).map_err(|_| "invalid private checkpoint")?,
        };
        room.storage = Storage::Private(http);
        room.deliver_claims()?;
        Ok(room)
    }

    fn decode(bytes: &[u8]) -> Result<Self> {
        let mut cursor = Cursor::new(bytes);
        let (generation, accounts, checkpoint): (u64, [Account; MAX], Vec<u8>) = bincode::options()
            .with_fixint_encoding()
            .with_limit(bytes.len() as u64)
            .deserialize_from(&mut cursor)?;
        if !(1..=MAX_GENERATION).contains(&generation) {
            return Err("invalid checkpoint generation".into());
        }
        let mut room = Self::fixture(Expedition::restore(&checkpoint)?);
        room.generation = generation;
        room.accounts = accounts;
        let tail = &bytes[cursor.position() as usize..];
        if !tail.is_empty() {
            let data = tail
                .strip_prefix(CLAIM_TAG)
                .ok_or("unknown server checkpoint extension")?;
            room.claims = bincode::options()
                .with_fixint_encoding()
                .with_limit(data.len() as u64)
                .reject_trailing_bytes()
                .deserialize(data)?;
            if room
                .claims
                .iter()
                .any(|c| c.ticket == 0 || c.run > room.game.view().run)
            {
                return Err("invalid saved claim".into());
            }
        }
        for i in 0..MAX {
            if room.game.view().players[i].online {
                room.leave(i);
            }
        }
        Ok(room)
    }

    pub(super) fn advance(&mut self, inputs: sim::Commands, dirty: bool) -> Result<()> {
        let before = self.game.view();
        let (run, won, tick) = (before.run, before.won, before.tick);
        self.game.step(inputs);
        let after = self.game.view();
        if matches!(self.storage, Storage::Private(_)) && !won && after.won {
            // Freeze the winning identities now. Tickets and even run numbers
            // can change while an earlier trophy still awaits D1 delivery.
            for (i, account) in self.accounts.iter().enumerate() {
                if self.game.participated(i) && account.token != 0 {
                    self.claims.push(Claim {
                        run: after.run,
                        ticket: account.token,
                    });
                }
            }
        }
        if dirty
            || run != after.run
            || won != after.won
            || (tick != after.tick && after.tick.is_multiple_of(150))
        {
            self.save()?;
        }
        Ok(())
    }

    pub(super) fn save(&mut self) -> Result<()> {
        if matches!(self.storage, Storage::Memory) {
            return Ok(());
        }
        if self.generation >= MAX_GENERATION {
            return Err("checkpoint generations exhausted".into());
        }
        let generation = self.generation + 1;
        let mut bytes = Vec::new();
        bincode::serialize_into(
            &mut bytes,
            &(generation, self.accounts, self.game.checkpoint()),
        )?;
        if !self.claims.is_empty() {
            bytes.extend_from_slice(CLAIM_TAG);
            bincode::serialize_into(&mut bytes, &self.claims)?;
        }
        match &self.storage {
            Storage::Local { path, .. } => {
                let tmp = path.with_extension("tmp");
                let mut pending = fs::File::create(&tmp)?;
                pending.write_all(&bytes)?;
                pending.sync_all()?;
                drop(pending);
                fs::rename(tmp, path)?;
            }
            Storage::Private(http) => {
                if bytes.len() > MAX_SAVE {
                    return Err("private checkpoint exceeds 1 MiB".into());
                }
                if !http.write("PUT", "/checkpoint", &bytes)? {
                    return Err("checkpoint acknowledgment lost, stopping writer".into());
                }
            }
            Storage::Memory => unreachable!(),
        }
        self.generation = generation;
        self.deliver_claims()
    }

    fn deliver_claims(&mut self) -> Result<()> {
        let Storage::Private(http) = &self.storage else {
            return Ok(());
        };
        // The next ordinary save retires acknowledged claims. A crash before
        // then repeats the same (room, run, ticket), which D1 deduplicates.
        while let Some(c) = self.claims.last() {
            if !http.write(
                "POST",
                &format!("/claim/{}", c.run),
                &c.ticket.to_le_bytes(),
            )? {
                eprintln!("Trophy service unavailable. Pending claims retained in checkpoint.");
                break;
            }
            self.claims.pop();
        }
        Ok(())
    }
}
