//! The plan is part of the release, never a prescribed itinerary. One byte
//! per bay stores open edges. +Z goes into the works. Coordinates are metres.
use crate::{P, p};
pub const SPAN: f32 = 8.;
pub const WIDTH: usize = 59;
pub const ROWS: usize = 37;
pub const BAYS: usize = WIDTH * ROWS;
pub const ACTIVE: u8 = 0x10;
pub const SOUTH: f32 = -174.;
pub const WEST: f32 = -0.5 * (WIDTH as f32) * SPAN;
pub const EAST: f32 = -WEST;
pub const NORTH: f32 = SOUTH + ROWS as f32 * SPAN;
pub const EDGES: [(i32, i32); 4] = [(1, 0), (0, 1), (-1, 0), (0, -1)];
pub const SAMPLES: usize = 104;
pub const FORMAT: &[u8; 8] = b"MILLv006";
pub const MAX_RUNS: usize = 3200;
pub fn centre(i: usize) -> P {
    p(
        WEST + (i % WIDTH) as f32 * SPAN + SPAN * 0.5,
        SOUTH + (i / WIDTH) as f32 * SPAN + SPAN * 0.5,
    )
}
pub fn index(q: P) -> Option<usize> {
    if !(WEST..EAST).contains(&q.x) || !(SOUTH..NORTH).contains(&q.z) {
        return None;
    }
    Some(((q.z - SOUTH) / SPAN) as usize * WIDTH + ((q.x - WEST) / SPAN) as usize)
}
pub fn step(i: usize, d: usize) -> Option<usize> {
    let (dx, dz) = EDGES[d];
    let x = (i % WIDTH).checked_add_signed(dx as isize)?;
    let z = (i / WIDTH).checked_add_signed(dz as isize)?;
    (x < WIDTH && z < ROWS).then_some(z * WIDTH + x)
}
pub fn inside_yard(q: P) -> bool {
    (q.x.abs() < 28. && (-38. ..8.).contains(&q.z))
        || (q.x.abs() < 16. && (8. ..56.).contains(&q.z))
}
