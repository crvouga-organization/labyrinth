//! A single baked kit with independent transforms for the moving parts.
use crate::paint::Paint;
use bincode::Options;
use lab_paint::tide;

pub fn read() -> Result<[Paint; 6], String> {
    for_seed(0)
}

pub fn for_seed(seed: u64) -> Result<[Paint; 6], String> {
    let data = wire::content::read(
        "harbor",
        include_bytes!("../../content/current/harbor.pack"),
        tide::MAGIC,
        tide::LIMIT,
    )?;
    let mut bank = data.as_ref();
    let codec = bincode::DefaultOptions::new()
        .with_fixint_encoding()
        .with_limit(tide::LIMIT as u64)
        .reject_trailing_bytes();
    let (meshes, ink): ([Paint; 5], Vec<u32>) = codec
        .deserialize_from(&mut bank)
        .map_err(|e| e.to_string())?;
    let page = tide::select(bank, seed).ok_or("invalid harbor page directory")?;
    let sea: tide::Tide = codec.deserialize(page).map_err(|e| e.to_string())?;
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
    let [pier, boat, light, relic, clasp] = meshes;
    let water = sea.paint().ok_or("invalid water geometry in harbor.pack")?;
    crate::shore::install(ink)?;
    crate::shore::install_shingle(sea.shingle);
    Ok([pier, boat, light, relic, clasp, water])
}
