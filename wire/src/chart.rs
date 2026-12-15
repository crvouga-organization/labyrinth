//! One immutable survey per room process. The compiler fills the same banks
//! the game reads. Art shared across worlds remains part of the signed build.
//! No reader may fall back to an unrelated landscape when a chart is active.
use crate::worlds::{self, Signature};
use std::{
    fs,
    io::{self, Read, Write},
    path::Path,
    sync::OnceLock,
};

const MAGIC: &[u8; 8] = b"MILLc101";
/// Increase for a change to the rules, ordering, source ingredients or units.
/// Compatible releases keep reading the cached survey instead of re-rolling it.
pub const GENERATION: u32 = 1;
pub const MAX_BYTES: usize = 64 * 1024 * 1024;
pub const FILE: &str = "island.pack";

// In dependency order. Format tags keep the offline and in-game compilers
// interchangeable. Each inner pack has its ordinary 32-byte BLAKE3 trailer.
const BANKS: &[(&str, &[u8; 8])] = &[
    ("worlds", b"MILLW001"),
    ("inlet", b"MILLi002"),
    ("biome", b"MILLB201"),
    ("reserve", b"MILLr102"),
    ("town", b"MILLt002"),
    ("basin", b"MILLb004"),
    ("millrace", b"MILLR001"),
    ("haven", b"MILLn003"),
    ("valley", b"MILLv008"),
    ("tracks", b"MILLr010"),
    ("grove", b"MILLg002"),
    ("lanes", b"MILLd002"),
    ("regrowth", b"MILLk002"),
    ("husbandry", b"MILLh004"),
    ("commerce", b"MILLC101"),
    ("daylight", b"MILLd102"),
    ("bedding", b"MILLD202"),
    ("climbers", b"MILLJ101"),
    ("cropland", b"MILLf002"),
    ("estuary", b"MILLE003"),
    ("harbor", b"MILLq005"),
    ("meadow", b"MILLm002"),
    ("mill", b"MILLU001"),
    ("winch", b"MILLW101"),
];

pub struct Chart {
    pub seed: u64,
    banks: [OnceLock<Box<[u8]>>; BANKS.len()],
    digest: OnceLock<[u8; 32]>,
}

static ACTIVE: OnceLock<Result<Option<Chart>, String>> = OnceLock::new();

/// Before the first gameplay lookup an unbound guest can still accept a
/// verified transfer from the authority. Looking up a bank fixes the selection.
pub fn selected() -> Result<Option<&'static Chart>, String> {
    if ACTIVE.get().is_none() && std::env::var_os("LAB_ISLAND").is_none() {
        return Ok(None);
    }
    active()
}

pub fn active() -> Result<Option<&'static Chart>, String> {
    ACTIVE
        .get_or_init(|| {
            let Some(root) = std::env::var_os("LAB_ISLAND") else {
                return Ok(None);
            };
            if std::env::var_os("LAB_CONTENT").is_some() {
                return Err("Select one island chart or a development release".into());
            }
            Chart::open(Path::new(&root)).map(Some)
        })
        .as_ref()
        .map(Option::as_ref)
        .map_err(Clone::clone)
}

pub fn bank(name: &str) -> Result<Option<&'static [u8]>, String> {
    let Some(chart) = active()? else {
        return Ok(None);
    };
    let Some(i) = BANKS.iter().position(|b| b.0 == name) else {
        return Ok(None);
    };
    chart.banks[i]
        .get()
        .map(|bytes| Some(&**bytes))
        .ok_or_else(|| format!("Missing {name} in the selected island chart"))
}

/// Call before touching any immutable geometry in this process.
pub fn mount(chart: Chart) -> Result<&'static Chart, String> {
    ACTIVE
        .set(Ok(Some(chart)))
        .map_err(|_| "A different world is already mounted")?;
    active()?.ok_or("Missing chart".into())
}

impl Chart {
    fn empty(seed: u64) -> Self {
        Self {
            seed,
            banks: [const { OnceLock::new() }; BANKS.len()],
            digest: OnceLock::new(),
        }
    }

    /// The next landfall is derived from the voyage seed. It is surveyed
    /// before departure so boarding the ship never synchronously generates terrain.
    fn ids(&self) -> [u64; 2] {
        let mut ids = [self.seed, self.seed.wrapping_add(1)];
        ids.sort_unstable();
        ids
    }

    pub fn begin(seed: u64) -> Result<&'static Self, String> {
        let chart = Self::empty(seed);
        chart.insert("worlds", worlds::format::encode(&chart.ids())?)?;
        mount(chart)
    }

    pub fn insert(&self, name: &str, bytes: Vec<u8>) -> Result<(), String> {
        let Some(i) = BANKS.iter().position(|b| b.0 == name) else {
            return Err(format!("Unknown survey {name}"));
        };
        if bytes.len() <= 40
            || bytes.len() > MAX_BYTES
            || !bytes.starts_with(BANKS[i].1)
            || blake3::hash(&bytes[..bytes.len() - 32]).as_bytes() != &bytes[bytes.len() - 32..]
        {
            return Err(format!("Invalid {name} in island chart"));
        }
        if name == "worlds" && bytes != worlds::format::encode(&self.ids())? {
            return Err("Island chart seed and catalogue disagree".into());
        }
        self.banks[i]
            .set(bytes.into_boxed_slice())
            .map_err(|_| format!("Duplicate {name} in island chart"))
    }

    pub fn encode(&self) -> Result<Vec<u8>, String> {
        let mut out = MAGIC.to_vec();
        out.extend(GENERATION.to_le_bytes());
        out.extend(self.seed.to_le_bytes());
        for ((name, _), bank) in BANKS.iter().zip(&self.banks) {
            let bytes = bank
                .get()
                .ok_or_else(|| format!("Missing {name} in island chart"))?;
            if out.len() + bytes.len() + 4 + 32 > MAX_BYTES {
                return Err("Island chart too large".into());
            }
            out.extend((bytes.len() as u32).to_le_bytes());
            out.extend_from_slice(bytes);
        }
        let digest = blake3::hash(&out);
        let _ = self.digest.set(*digest.as_bytes());
        out.extend_from_slice(digest.as_bytes());
        Ok(out)
    }

    pub fn open(dir: &Path) -> Result<Self, String> {
        let mut bytes = Vec::new();
        fs::File::open(dir.join(FILE))
            .and_then(|file| file.take(MAX_BYTES as u64 + 1).read_to_end(&mut bytes))
            .map_err(|e| format!("Could not read island chart. {e}"))?;
        Self::decode(&bytes)
    }

    pub fn decode(bytes: &[u8]) -> Result<Self, String> {
        if !(52..=MAX_BYTES).contains(&bytes.len()) || !bytes.starts_with(MAGIC) {
            return Err("Unrecognized island chart".into());
        }
        let (body, expected) = bytes.split_at(bytes.len() - 32);
        let digest = blake3::hash(body);
        if digest.as_bytes() != expected {
            return Err("Island chart failed its checksum".into());
        }
        let version = u32::from_le_bytes(body[8..12].try_into().unwrap());
        if version != GENERATION {
            return Err(format!("Unsupported island generator version {version}"));
        }
        let chart = Self::empty(u64::from_le_bytes(body[12..20].try_into().unwrap()));
        let mut cursor = &body[20..];
        for &(name, _) in BANKS {
            let len = u32::from_le_bytes(
                cursor
                    .split_off(..4)
                    .ok_or("Missing island section")?
                    .try_into()
                    .unwrap(),
            ) as usize;
            let row = cursor.split_off(..len).ok_or("Truncated island section")?;
            chart.insert(name, row.to_vec())?;
        }
        if !cursor.is_empty() {
            return Err("Trailing island data".into());
        }
        chart.digest.set(*digest.as_bytes()).unwrap();
        Ok(chart)
    }

    pub fn digest(&self) -> &[u8; 32] {
        self.digest.get().expect("incomplete island chart")
    }

    /// The room hello and checkpoint already carry 88 bytes. Bind the entire
    /// verified chart to those fields, keeping old catalogue saves byte-identical.
    pub fn signature(&self) -> Signature {
        let mut xof = blake3::Hasher::new_derive_key("Labyrinth generated voyage survey")
            .update(self.digest())
            .finalize_xof();
        std::array::from_fn(|_| {
            let mut word = [0; 8];
            xof.fill(&mut word);
            u64::from_le_bytes(word)
        })
    }
}

/// A killed process leaves at worst an ignored, incomplete temporary file.
/// A concurrent creator cannot replace a different voyage or its active save.
pub fn publish(dir: &Path, data: &[u8]) -> io::Result<()> {
    let path = dir.join(FILE);
    let temp = dir.join(format!(
        ".chart-{}-{}.partial",
        std::process::id(),
        std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .unwrap_or_default()
            .as_nanos()
    ));
    let mut file = fs::File::create_new(&temp)?;
    let publish = || -> io::Result<()> {
        file.write_all(data)?;
        file.sync_all()?;
        drop(file);
        match fs::hard_link(&temp, &path) {
            Err(e) if e.kind() == io::ErrorKind::AlreadyExists => {
                let cached = Chart::open(dir).map_err(io::Error::other)?;
                if cached.digest() != &data[data.len() - 32..] {
                    return Err(e);
                }
            }
            other => other?,
        }
        #[cfg(unix)]
        fs::File::open(dir)?.sync_all()?;
        Ok(())
    };
    let result = publish();
    let _ = fs::remove_file(&temp);
    result
}
