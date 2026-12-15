//! A common half-metre port survey and the active page's wave-cut shelf.
use lab_paint::littoral::*;
use std::sync::{OnceLock, RwLock};
use wire::{basin, harbor::SEA, region};

static INK: OnceLock<Vec<u32>> = OnceLock::new();
static SHINGLE: RwLock<Vec<(u32, u32)>> = RwLock::new(Vec::new());

pub fn install(ink: Vec<u32>) -> Result<(), String> {
    if ink.len() != WIDTH * DEPTH || ink.iter().any(|&c| c > 0xffffff) {
        return Err("harbor.pack has an invalid coastal survey".into());
    }
    let _ = INK.set(ink);
    Ok(())
}

pub fn install_shingle(points: Vec<(u32, u32)>) {
    *SHINGLE.write().expect("coastal pigment bank") = points;
}

pub fn colour(x: f32, z: f32, y: f32) -> Option<u32> {
    if !region::site(x, z) {
        if !(-0.8..=2.1).contains(&(y - SEA)) || x % region::STEP != 0. || z % region::STEP != 0. {
            return None;
        }
        let i = ((x - basin::WEST) / region::STEP) as usize;
        let j = ((z - basin::SOUTH) / region::STEP) as usize;
        let index = (j * basin::WIDTH + i) as u32;
        let bank = SHINGLE.read().ok()?;
        return bank
            .binary_search_by_key(&index, |p| p.0)
            .ok()
            .map(|k| bank[k].1);
    }
    if !(-HALF..=HALF).contains(&x) || !(SOUTH..=NORTH).contains(&z) {
        return None;
    }
    let column = ((x + HALF) * 2.).round() as usize;
    let row = ((z - SOUTH) * 2.).round() as usize;
    let pigment = INK.get()?[row * WIDTH + column];
    (pigment != 0).then_some(pigment)
}
