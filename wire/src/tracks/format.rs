//! Shared by the reader and the standalone compiler. All coordinates in metres.
use super::{P, p};

pub(super) const FORMAT: &[u8; 8] = b"MILLr010";
pub(super) const LIMIT: usize = 384_000;
pub(super) const CELL: f32 = 12.;
pub(super) const REACH: f32 = 25.;
pub(super) const MAX_POINTS: usize = 512;
pub(super) const MAX_PATHS: usize = 3;

pub(super) fn cell(q: P) -> P {
    p((q.x / CELL).floor(), (q.z / CELL).floor())
}

pub(super) fn project(q: P, a: P, b: P) -> (f32, f32) {
    let v = b - a;
    let t = ((q - a).dot(v) / v.dot(v)).clamp(0., 1.);
    let d = q - (a + v * t);
    (d.dot(d), t)
}
