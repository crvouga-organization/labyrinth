//! Compile a player's voyage at world creation, outside simulation, rendering
//! and the startup timeout. Only this command links the CPU recipe entry points.
//! A complete chart can be copied to another machine without regenerating floats.
use lab_paint::{horizon as field, meadow as atlas};
use std::{fs, path::Path};
use wire::chart::{self, Chart};
mod recipes;
mod worker;
pub use worker::survey;

/// The client and room each start in their own process with a stable cartography
/// directory. The launcher verifies the profile before touching an old save.
pub fn create(
    seed: u64,
    dir: &Path,
    check: impl FnOnce() -> Result<(), String>,
) -> Result<(), String> {
    if std::env::var_os("LAB_CONTENT").is_some() || std::env::var_os("LAB_ISLAND").is_some() {
        return Err("Start creation outside a running room or a content override".into());
    }
    let target = dir.join(chart::FILE);
    if target.try_exists().map_err(|e| e.to_string())? {
        println!("Reopening your island");
        let cached = Chart::open(dir)?;
        if cached.seed != seed {
            return Err(format!("This chart belongs to seed {}.", cached.seed));
        }
        chart::mount(cached)?;
        return check();
    }

    fs::create_dir_all(dir).map_err(|e| e.to_string())?;
    let data = worker::generate(seed, |line| println!("{line}"))?;
    println!("Checking the harbor and saving your chart");
    check()?;
    chart::publish(dir, &data).map_err(|e| format!("Could not save this island. {e}"))?;
    Ok(())
}

pub fn generate(seed: u64) -> Result<Vec<u8>, String> {
    worker::generate(seed, |_| {})
}
