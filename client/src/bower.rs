//! Reuse each pair of meshes across all sites. The placement owner supplies
//! the surveyed root, yaw, uniform scale and viewing range.
use lab_paint::bower as format;

pub use format::{Kind, Plant};

const BUNDLED: &[u8] = include_bytes!("../../content/current/bower.pack");

pub fn load() -> Vec<Plant> {
    format::load(BUNDLED)
}
