//! Shared local kit. The survey places it once per harbour. The four
//! mounts, individual voyage seals and tally are selected from live loot.
use crate::Paint;
use bincode::Options;
use wire::{P, flagship::GALLERY, p};

pub const MAGIC: &[u8; 8] = b"MILLF001";
pub const LIMIT: usize = 6_000_000;
pub const FIXED: usize = 5;
pub const GLASS: usize = FIXED;
pub const SEALS: usize = GLASS + 1;
pub const VARIANTS: usize = 6;
pub const NUMERALS: usize = SEALS + VARIANTS;
pub const PARTS: usize = NUMERALS + 10;
pub const TROPHIES: usize = 4;
pub const SHELF: f32 = 0.767;
pub const TALLY: f32 = 0.423;

pub fn mount(index: usize) -> P {
    GALLERY.center + p(0., (index as f32 - 1.5) * 0.926)
}

pub fn read(mut bytes: &[u8]) -> Result<[Paint; PARTS], String> {
    let codec = bincode::DefaultOptions::new()
        .with_fixint_encoding()
        .with_limit(LIMIT as u64)
        .reject_trailing_bytes();
    let mut kit: [Paint; PARTS] = codec
        .deserialize_from(&mut bytes)
        .map_err(|e| e.to_string())?;
    for mesh in &mut kit {
        mesh.detail = codec
            .deserialize_from(&mut bytes)
            .map_err(|e| e.to_string())?;
        let n = mesh.len();
        if n == 0
            || n > 100_000
            || mesh.normals.len() != n
            || mesh.colors.len() != n
            || !(mesh.detail.is_empty() || mesh.detail.len() == n)
            || mesh.indices.is_empty()
            || !mesh.indices.len().is_multiple_of(3)
            || mesh.indices.iter().any(|&index| index as usize >= n)
            || mesh
                .points
                .iter()
                .flatten()
                .any(|v| !v.is_finite() || v.abs() > 18.)
            || mesh
                .normals
                .iter()
                .flatten()
                .chain(mesh.colors.iter().flatten())
                .chain(mesh.detail.iter().flatten())
                .any(|v| !v.is_finite())
        {
            return Err("invalid flagship geometry".into());
        }
    }
    if !bytes.is_empty() {
        return Err("unexpected data after flagship kit".into());
    }
    Ok(kit)
}
