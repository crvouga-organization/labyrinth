//! One pre-settlement habitat census per installed island. A district
//! inherits a shared culture. A person's occupation and body are separate.
use crate::worlds;
use std::sync::OnceLock;

pub mod format;
pub use format::{Biome, Island, People};
mod climate;
pub use climate::{Climate, Season, Setting};

/// Local tree potential in the original survey. The same woody portion
/// of a cell contributes to the island census and to this forest layer.
pub fn jungle_at(seed: u64, q: crate::P) -> f32 {
    use crate::{harbor, inlet};
    if inlet::height(seed, q).is_none_or(|h| h <= harbor::SEA) || inlet::water(seed, q).is_some() {
        return 0.;
    }
    island(seed).jungle_suitability(inlet::soil(seed, q))
}

pub(crate) static BUNDLED: &[u8] = include_bytes!("../../content/current/biome.pack");

pub fn island(seed: u64) -> &'static Island {
    static BANK: OnceLock<Vec<Island>> = OnceLock::new();
    let idx = worlds::slot(seed);
    &BANK.get_or_init(|| {
        let data = crate::content::read("biome", BUNDLED, format::MAGIC, format::LIMIT)
            .expect("load the habitat census with the matching inlet");
        assert!(
            crate::content::compatible("biome", &data, BUNDLED),
            "incompatible habitat census"
        );
        format::read(&data, worlds::installed()).expect("invalid habitat census")
    })[idx]
}
