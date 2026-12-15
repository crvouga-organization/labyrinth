//! Sunward horizon and diffuse visibility on the folded stone shelf.
//! See Stewart, Fast Horizon Computation at All Points of a Terrain.
//! https://research.cs.queensu.ca/home/jstewart/papers/tvcg97.html
//! The map is small enough to trace fixed directions directly at bake time.
use crate::field::*;
use std::f32::consts::TAU;
use wire::{P, p, region, valley};

fn location(i: usize) -> P {
    p(
        (i % WIDTH) as f32 + WEST as f32,
        (i / WIDTH) as f32 + SOUTH as f32,
    )
}

fn index(q: P) -> Option<usize> {
    let x = (q.x.round() as i32 - WEST) as usize;
    let z = (q.z.round() as i32 - SOUTH) as usize;
    (x < WIDTH && z < ROWS).then(|| z * WIDTH + x)
}

fn sample(seed: u64) -> Vec<u8> {
    let terrain: Vec<_> = (0..WIDTH * ROWS)
        .map(|i| {
            let q = location(i);
            region::height(seed, q.x, q.z)
        })
        .collect();
    let mut solid = terrain.clone();
    // Capture the true edge of each projection. At a metre per sample, a
    // naive raster of the full block overstates a 1.6 m wall by up to 1.4 m.
    let mut direct = vec![0_f32; terrain.len()];
    let sun = p(SUN[0], SUN[2]) * (-1. / SUN[1]);
    for w in valley::walls(seed) {
        let min = w.center - w.half;
        let max = w.center + w.half;
        let span = w.top - region::height(seed, w.center.x, w.center.z);
        let reach = max + sun * (span + 13.);
        let column = |x: f32| (x as i32 - WEST).clamp(0, WIDTH as i32 - 1) as usize;
        let row = |z: f32| (z as i32 - SOUTH).clamp(0, ROWS as i32 - 1) as usize;
        for z in row(min.z.floor())..=row(reach.z.ceil()) {
            for x in column(min.x.floor())..=column(reach.x.ceil()) {
                let i = z * WIDTH + x;
                let q = location(i);
                if w.contains(q, 0.) {
                    solid[i] = solid[i].max(w.top);
                }
                let enter = ((q.x - max.x) / sun.x).max((q.z - max.z) / sun.z).max(0.);
                let leave = ((q.x - min.x) / sun.x).min((q.z - min.z) / sun.z);
                if enter <= leave {
                    direct[i] = direct[i].max(w.top - enter);
                }
            }
        }
    }
    // Cosine-weighted visibility on the upper hemisphere. Sixteen horizon
    // samples integrate the near walls, outcrops and opposing banks. The
    // table of offsets is shared across a page, independent of the camera.
    let directions: Vec<Vec<_>> = (0..16)
        .map(|i| {
            let theta = (i as f32 + 0.5) * (TAU / 16.);
            let axis = p(theta.cos(), theta.sin());
            [1., 2., 3., 4., 5., 6.5, 8., 10., 13., 17., 24., 33., 46.]
                .map(|r| {
                    let q = axis * r;
                    let d = p(q.x.round(), q.z.round());
                    (d, 1. / d.len())
                })
                .to_vec()
        })
        .collect();
    let mut map = Vec::with_capacity(BYTES);
    for (i, &floor) in terrain.iter().enumerate() {
        let at = location(i);
        let mut obscured = 0.;
        // Keep the tile rim clear so linear sampling clamps to neutral.
        let edge = ((WIDTH - 1 - i % WIDTH)
            .min(i % WIDTH)
            .min(i / WIDTH)
            .min(ROWS - 1 - i / WIDTH) as f32
            / 8.)
            .min(1.);
        for line in &directions {
            let mut slope = 0_f32;
            for &(offset, inverse) in line {
                if let Some(j) = index(at + offset) {
                    slope = slope.max((solid[j] - floor - 0.38) * inverse);
                }
            }
            obscured += slope * slope / (1. + slope * slope);
        }
        // A second, coarser march catches the land beyond the next wall.
        let mut high = direct[i];
        for j in (1..=96).step_by(2) {
            let h = j as f32;
            if let Some(k) = index(at - sun * h) {
                high = high.max(terrain[k] - h);
            }
        }
        assert!(
            high.is_finite() && high < RANGE,
            "page {seed} overflows sunlight at {at:?}"
        );
        map.push((edge * high * (255. / RANGE)).round() as u8);
        map.push((edge * obscured * (255. / directions.len() as f32)).round() as u8);
    }
    map
}

pub fn build() {
    let mut pack = FORMAT.to_vec();
    for &page in wire::worlds::installed() {
        let map = sample(page);
        assert_eq!(map.len(), BYTES);
        let deep = map.chunks_exact(2).filter(|q| q[1] > 105).count();
        assert!(deep > 3000, "no deep courts on page {page}");
        pack.extend(map);
    }
    pack.extend(blake3::hash(&pack).as_bytes());
    std::fs::write(std::env::args().nth(1).unwrap(), pack).unwrap();
}

#[test]
fn walls_shelter_the_courts_and_leave_the_caps_exposed() {
    for &seed in wire::worlds::installed().iter().take(3) {
        let map = sample(seed);
        let mut open = 0;
        let mut shut = 0;
        for i in 0..WIDTH * ROWS {
            let q = location(i);
            if !valley::works(seed, q) || valley::grid::inside_yard(q) {
                continue;
            }
            let height = map[i * 2] as f32 * (RANGE / 255.);
            if height > region::height(seed, q.x, q.z) + 0.5 {
                shut += 1;
            } else {
                open += 1;
            }
            assert_eq!(index(q), Some(i));
        }
        assert!(
            open > 1000 && shut > open / 2,
            "{seed} day/shade {open}/{shut}"
        );
    }
}
