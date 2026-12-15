//! Harvest planning, in metres and seconds. A scythe crew's unloaded walking
//! speed, slower laden return and time for work are shared estimates. The
//! actual villager still has to walk, use tools and deal with interruptions.
use crate::{DUSK, HZ};

pub const DAYLIGHT: f32 = (DUSK / HZ) as f32;
pub const FREE_SPEED: f32 = 1.08;
pub const BURDEN: f32 = 1.26;
pub const HANDLING: f32 = 45.;

pub fn seconds(walk: f32, loaded: f32) -> f32 {
    (walk + BURDEN * loaded) / FREE_SPEED + HANDLING
}
