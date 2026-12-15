//! A single baked kit with independent transforms for the moving parts.
use crate::paint::Paint;
use bincode::Options;
pub fn read() -> Result<[Paint; 6], String> {
    const LIMIT: usize = 3_800_000;
    let data = wire::content::read(
        "harbor",
        include_bytes!("../../content/current/harbor.pack"),
        b"MILLq002",
        LIMIT,
    )?;
    let (meshes, ink): ([Paint; 6], Vec<u32>) = bincode::DefaultOptions::new()
        .with_fixint_encoding()
        .with_limit(LIMIT as u64)
        .reject_trailing_bytes()
        .deserialize(&data)
        .map_err(|e| e.to_string())?;
    crate::shore::install(ink)?;
    for b in &meshes {
        if b.indices.is_empty()
            || !b.indices.len().is_multiple_of(3)
            || b.normals.len() != b.len()
            || b.colors.len() != b.len()
            || b.indices.iter().any(|&n| n as usize >= b.len())
            || b.points
                .iter()
                .chain(b.normals.iter())
                .flatten()
                .any(|f| !f.is_finite())
            || b.colors.iter().flatten().any(|f| !f.is_finite())
        {
            return Err("invalid geometry in harbor.pack".into());
        }
    }
    Ok(meshes)
}
