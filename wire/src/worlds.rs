//! Exact world identities shared by the authority, presentation and compilers.
//! Page indices are storage offsets. Never persist, advertise or hash them
//! as world seeds. Only new-room selection turns entropy into an ID.
pub mod format;
use std::sync::OnceLock;

const BUNDLED: &[u8] = include_bytes!("../../content/current/worlds.pack");
pub const COUNT: usize = (BUNDLED.len() - 40) / 8;

/// Eight bytes of each spatial bank's BLAKE3 footer. Detect mismatched
/// client/server geometry before allocating a seat. Authentication belongs
/// to the signed desktop release. Shader- and audio-only updates can mix.
pub type Signature = [u64; 11];
pub fn signature() -> Signature {
    if let Some(chart) = crate::chart::selected().expect("invalid island chart") {
        return chart.signature();
    }
    bundled_signature()
}

pub fn bundled_signature() -> Signature {
    // Read the same static slices as the decoders. A second include_bytes!
    // per tag makes rustc serialize entire banks into crate metadata again.
    fn tag(bytes: &[u8]) -> u64 {
        u64::from_le_bytes(bytes[bytes.len() - 32..][..8].try_into().unwrap())
    }
    // Keep the v12 hello length so older peers receive an explicit
    // incompatible protocol response. Each derived bank extends its
    // source tag. These are consistency checks, never authentication.
    [
        tag(BUNDLED),
        tag(crate::inlet::BUNDLED) ^ tag(crate::biome::BUNDLED),
        tag(crate::terrain::town::BUNDLED) ^ tag(crate::commerce::BUNDLED),
        tag(crate::basin::BUNDLED),
        tag(crate::haven::BUNDLED),
        tag(crate::valley::BUNDLED),
        tag(crate::tracks::BUNDLED),
        tag(crate::grove::BUNDLED),
        tag(crate::regrowth::BUNDLED),
        tag(crate::lanes::BUNDLED) ^ tag(crate::husbandry::BUNDLED),
        tag(crate::port::current::BUNDLED),
    ]
}

fn decode(bytes: &[u8]) -> Result<Vec<u64>, String> {
    if !bytes.len().is_multiple_of(8) {
        return Err("partial world ID in catalogue".into());
    }
    let ids: Vec<_> = bytes
        .chunks_exact(8)
        .map(|id| u64::from_le_bytes(id.try_into().unwrap()))
        .collect();
    format::validate(&ids)?;
    Ok(ids)
}

pub fn catalog() -> Result<&'static [u64], String> {
    static IDS: OnceLock<Result<Vec<u64>, String>> = OnceLock::new();
    IDS.get_or_init(|| {
        let bytes = crate::content::read("worlds", BUNDLED, format::MAGIC, 40 + 8 * format::MAX)?;
        if !crate::content::compatible("worlds", &bytes, BUNDLED) {
            return Err("world IDs differ from installed geometry, update this client".into());
        }
        decode(&bytes)
    })
    .as_ref()
    .map(|ids| &ids[..])
    .map_err(Clone::clone)
}

pub fn installed() -> &'static [u64] {
    catalog().expect("invalid world catalog, verify the content release")
}

/// Validate player input, saves and handshakes before touching spatial data.
pub fn try_slot(seed: u64) -> Result<usize, String> {
    let ids = catalog()?;
    // The leading consecutive IDs are common in terrain vertex loops.
    // An exact comparison is essential for sparse, reordered catalogues.
    let candidate = seed as usize;
    if ids.get(candidate) == Some(&seed) {
        return Ok(candidate);
    }
    ids.binary_search(&seed)
        .map_err(|_| format!("World {seed} is unavailable in this release. Installed IDs: {ids:?}"))
}

#[track_caller]
pub fn slot(seed: u64) -> usize {
    try_slot(seed).unwrap_or_else(|message| panic!("{message}"))
}

pub fn id(index: usize) -> u64 {
    installed()[index]
}

/// An entropy sample for a new room is distinct from an explicit ID.
pub fn choose(entropy: u64) -> u64 {
    id(((u128::from(entropy) * installed().len() as u128) >> 64) as usize)
}

/// A new voyage draws from all the *other* installed islands.
pub fn next(previous: u64, run: u64) -> u64 {
    let skip = slot(previous);
    let count = installed().len();
    if count == 1 {
        return previous;
    }
    let toss = crate::stream(previous, run.wrapping_add(99));
    let i = ((u128::from(toss) * (count - 1) as u128) >> 64) as usize;
    id(i + usize::from(i >= skip))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn no_slot_alias_and_no_accidental_repeat() {
        for (index, &seed) in installed().iter().enumerate() {
            assert_eq!(slot(seed), index);
            if COUNT > 1 {
                assert_ne!(next(seed, 13), seed);
            }
        }
        let absent = (0..=COUNT as u64)
            .find(|s| !installed().contains(s))
            .unwrap();
        assert!(try_slot(absent).unwrap_err().contains("unavailable"));
        assert_eq!(choose(0), id(0));
        assert_eq!(choose(u64::MAX), id(COUNT - 1));
        assert!(decode(&[0; 7]).is_err());
        if COUNT > 1 {
            assert!(decode(&[0; COUNT * 8]).is_err());
        }
    }
}
