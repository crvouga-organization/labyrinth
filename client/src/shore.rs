//! Two terrain resolutions share the same half-metre coastal pigment atlas.
use lab_paint::littoral::*;
use std::sync::OnceLock;

static INK: OnceLock<Vec<u32>> = OnceLock::new();

pub fn install(ink: Vec<u32>) -> Result<(), String> {
    if ink.len() != WIDTH * DEPTH || ink.iter().any(|&c| c > 0xffffff) {
        return Err("harbor.pack has an invalid coastal survey".into());
    }
    let _ = INK.set(ink);
    Ok(())
}

pub fn colour(x: f32, z: f32, _: f32) -> Option<u32> {
    if !(-HALF..=HALF).contains(&x) || !(SOUTH..=NORTH).contains(&z) {
        return None;
    }
    let column = ((x + HALF) * 2.).round() as usize;
    let row = ((z - SOUTH) * 2.).round() as usize;
    let pigment = INK.get()?[row * WIDTH + column];
    (pigment != 0).then_some(pigment)
}
