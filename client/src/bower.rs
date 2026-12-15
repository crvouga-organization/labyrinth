//! Reuse each pair of meshes across all sites. The placement owner supplies
//! the surveyed root, yaw, uniform scale and viewing range.
mod format;

pub use format::{Kind, Plant};

// Isolated workshop bootstrap. Replace with include_bytes!("../../content/current/bower.pack")
// when the release owner assembles the first bank. LAB_CONTENT works independently.
const BUNDLED: &[u8] = b"MILLB001";

pub fn load() -> Vec<Plant> {
    format::load(BUNDLED)
}
