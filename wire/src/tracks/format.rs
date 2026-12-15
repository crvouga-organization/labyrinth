//! Shared by the reader and the standalone compiler. All coordinates in metres.
use super::{P, p};

pub const FORMAT: &[u8; 8] = b"MILLr010";
pub const LIMIT: usize = 384_000;
pub const CELL: f32 = 12.;
pub const REACH: f32 = 25.;
pub const MAX_POINTS: usize = 512;
pub const MAX_PATHS: usize = 3;

pub fn cell(q: P) -> P {
    p((q.x / CELL).floor(), (q.z / CELL).floor())
}

pub fn project(q: P, a: P, b: P) -> (f32, f32) {
    let v = b - a;
    let t = ((q - a).dot(v) / v.dot(v)).clamp(0., 1.);
    let d = q - (a + v * t);
    (d.dot(d), t)
}
