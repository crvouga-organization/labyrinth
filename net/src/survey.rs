//! Pre-seat exchange for generated rooms. Only the authority compiles geometry.
//! Clients acknowledge the digest before taking a place or starting physics.
//! Requests remain below the original 256-byte cap. Room frames stay at 64 KiB.
use super::Socket;
use flate2::{Compression, read::DeflateDecoder, write::DeflateEncoder};
use std::{
    fs,
    io::{Read, Write},
    path::PathBuf,
    sync::OnceLock,
};
use wire::{
    Hello, Reply, Result, VERSION,
    chart::{self, Chart},
    worlds,
};

const CHUNK: usize = 32 * 1024;
const MAX_WIRE: usize = chart::MAX_BYTES + 1024 * 1024;
// Bound queued data in the room relay even when the player receives slowly.
const WINDOW: usize = 32;

impl Socket {
    pub fn room_greeting(&mut self) -> Result<Hello> {
        let mut hello: Hello = self.recv()?;
        if hello.version == VERSION
            && hello.survey == worlds::bundled_signature()
            && let Some(chart) = chart::active()?
        {
            self.send(&Reply::Chart {
                seed: chart.seed,
                generation: chart::GENERATION,
                digest: *chart.digest(),
            })?;
            if self.recv::<bool>()? {
                static BUFFER: OnceLock<std::result::Result<Vec<u8>, String>> = OnceLock::new();
                let bytes = BUFFER
                    .get_or_init(|| compress(chart).map_err(|e| e.to_string()))
                    .as_ref()
                    .map_err(Clone::clone)?;
                self.send(&(bytes.len() as u32))?;
                for (i, chunk) in bytes.chunks(CHUNK).enumerate() {
                    self.send(&chunk)?;
                    if (i + 1) % WINDOW == 0 && self.recv::<u32>()? != (i + 1) as u32 {
                        return Err("island transfer interrupted".into());
                    }
                }
            }
            hello.survey = self.recv()?;
        }
        Ok(hello)
    }
}

fn compress(chart: &Chart) -> Result<Vec<u8>> {
    let mut encoder = DeflateEncoder::new(Vec::new(), Compression::fast());
    encoder.write_all(&chart.encode()?)?;
    let bytes = encoder.finish()?;
    if bytes.len() > MAX_WIRE {
        return Err("island exceeds transfer size".into());
    }
    Ok(bytes)
}

fn expand(bytes: &[u8], seed: u64, digest: &[u8; 32]) -> Result<(Chart, Vec<u8>)> {
    let mut output = Vec::new();
    let mut decoder = DeflateDecoder::new(bytes);
    decoder
        .by_ref()
        .take(chart::MAX_BYTES as u64 + 1)
        .read_to_end(&mut output)?;
    if decoder.total_in() != bytes.len() as u64 {
        return Err("invalid trailing chart data".into());
    }
    let chart = Chart::decode(&output)?;
    if chart.seed != seed || chart.digest() != digest {
        return Err("different island received".into());
    }
    Ok((chart, output))
}

fn cache_dir(digest: [u8; 32]) -> Option<PathBuf> {
    // A digest is the key. Never take a file path or a room name from the server.
    let root = std::env::var_os("LAB_STATE_DIR")?;
    let id: String = digest.iter().map(|b| format!("{b:02x}")).collect();
    Some(PathBuf::from(root).join("charts").join(id))
}

pub(super) fn receive(
    socket: &mut Socket,
    seed: u64,
    digest: [u8; 32],
    generation: u32,
) -> Result<()> {
    if generation != chart::GENERATION
        || chart::selected()?.is_some()
        || std::env::var_os("LAB_CONTENT").is_some()
    {
        return Err("incompatible island survey, update Labyrinth before joining".into());
    }
    let cache = cache_dir(digest);
    let existing = cache
        .as_ref()
        .and_then(|dir| Chart::open(dir).ok())
        .filter(|chart| chart.seed == seed && *chart.digest() == digest);
    socket.send(&existing.is_none())?;
    let selected = if let Some(chart) = existing {
        chart
    } else {
        let size = socket.recv::<u32>()? as usize;
        if !(1..=MAX_WIRE).contains(&size) {
            return Err("invalid chart length".into());
        }
        let mut bytes = Vec::new();
        for i in 1..=size.div_ceil(CHUNK) {
            let next: Vec<u8> = socket.recv()?;
            if next.len() != CHUNK.min(size - bytes.len()) {
                return Err("invalid island chunk".into());
            }
            bytes.extend_from_slice(&next);
            if i % WINDOW == 0 {
                socket.send(&(i as u32))?;
            }
        }
        let (chart, data) = expand(&bytes, seed, &digest)?;
        if let Some(dir) = cache {
            // A read-only cache must not prevent play. The authority retains
            // the permanent copy along with the saved expedition.
            if let Err(e) = fs::create_dir_all(&dir).and_then(|_| chart::publish(&dir, &data)) {
                eprintln!("Island cache unavailable, using the verified room copy ({e})");
            }
        }
        chart
    };
    let mounted = chart::mount(selected)?;
    socket.send(&mounted.signature())?;
    Ok(())
}

#[cfg(test)]
mod tests {
    #[test]
    fn incomplete_chart_is_never_accepted() {
        for data in [&[][..], &[0, 1, 2, 3], b"MILLc101"] {
            assert!(super::expand(data, 99, &[0; 32]).is_err());
        }
    }
}
