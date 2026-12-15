//! Fit the CC0 MakeHuman HM08 facial relief to the local skull. The eye
//! socket, lips and nasal planes retain their relationships across builds.
//! See import_head.py and README.md for the projection and provenance.
use super::*;

#[derive(Clone, Copy)]
pub(super) struct Features {
    pub jaw: f32,
    pub bridge: f32,
    pub lid: f32,
    pub mouth: f32,
    pub arc: f32,
}

impl Features {
    pub fn new(seed: u64, index: usize) -> Self {
        let mut d = Dice(wire::stream(seed, 0x484d_3038 + index as u64));
        Self {
            jaw: d.between(-0.085, 0.11),
            bridge: d.between(-0.0035, 0.0045),
            lid: d.between(-0.0035, 0.0025),
            mouth: d.between(0.035, 0.043),
            arc: d.between(-0.003, 0.004),
        }
    }
}

fn relief(x: f32, y: f32) -> Option<f32> {
    const GRID: &[u8; 65 * 137 * 2] = include_bytes!("hm08-face.u16");
    let u = (x.abs() * 80.).min(63.99);
    let v = ((y - 6.125) * 80.).clamp(0., 135.99);
    let i = u as usize;
    let j = v as usize;
    let read = |i: usize, j: usize| {
        let at = 2 * (65 * j + i);
        let d = u16::from_le_bytes([GRID[at], GRID[at + 1]]);
        (d > 0).then_some(d as f32 * 0.0000153 - 0.106)
    };
    let row = |r| Some(read(i, r)? * (1. - u.fract()) + read(i + 1, r)? * u.fract());
    Some(row(j)? * (1. - v.fract()) + row(j + 1)? * v.fract())
}

/// Align chin, mouth, nose tip, eyes and brow before grading the planes.
pub(super) fn front(style: Cut, x: f32, y: f32, width: f32, original: f32) -> f32 {
    const LANDMARKS: [(f32, f32); 7] = [
        (1.404, 6.19),
        (1.431, 6.325),
        (1.471, 6.603),
        (1.503, 6.933),
        (1.546, 7.275),
        (1.575, 7.47),
        (1.62, 7.80),
    ];
    let k = LANDMARKS.partition_point(|&(h, _)| h <= y);
    if k == 0 || k == LANDMARKS.len() {
        return original;
    }
    let (a, low) = LANDMARKS[k - 1];
    let (e, high) = LANDMARKS[k];
    let source_y = low + (y - a) / (e - a) * (high - low);
    let scale = 0.155 + 0.055 * (style.build - 1.);
    let Some(z) = relief(x / scale, source_y) else {
        return original;
    };
    // Blend back into the jaw and temples before the ear, cap and hairline.
    let smooth = |d: f32| {
        let u = d.clamp(0., 1.);
        u * u * (3. - 2. * u)
    };
    let fade = smooth((y - 1.406) / 0.027)
        * smooth((1.62 - y) / 0.05)
        * smooth((0.86 - x.abs() / width) / 0.30);
    let nose = (-((y - 1.511) / 0.032).powi(2) - (x / 0.022).powi(2)).exp();
    let character = style.features.bridge + 0.004 * (style.age - 0.5);
    original + (0.72 * (z - original) + character * nose) * fade
}
