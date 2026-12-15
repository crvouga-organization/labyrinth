//! Long-term soil conditions precede even the first candidate landing.
use super::*;
use geology::Rock;
use std::collections::BinaryHeap;

// Connected tidal inundation and river overbank flow. Local flood stage
// limits downstream propagation, with lateral loss away from each bank.
fn flood(land: &Land) -> Vec<f32> {
    let tide = code(SEA + 1.46);
    let mut line = vec![0u16; CELLS];
    let mut queue = BinaryHeap::new();
    let mut cap = vec![u16::MAX; CELLS];
    for (i, c) in land.cells.iter().enumerate() {
        if c.stage != NO_RIVER {
            cap[i] = tide.max(code(elevation(c.stage) + 1.21));
        }
        if i == 0 || (c.stage != NO_RIVER && elevation(c.stage) > c.h) {
            line[i] = if i == 0 { tide } else { cap[i] };
            queue.push((line[i], i));
        }
    }
    while let Some((head, i)) = queue.pop() {
        if head != line[i] {
            continue;
        }
        for j in neighbors(i) {
            // Spill over a bank loses head as it runs downhill. Carrying
            // the absolute level of a high tributary around a bend would
            // wrongly drown everything below it down to the shore.
            let fall = (land.cells[i].h - land.cells[j].h).max(0.);
            let loss = (point(i).dist(point(j)) * 32. + 460. * fall) as u16;
            let level = head.saturating_sub(loss).max(tide).min(cap[j]);
            if level > line[j] && land.cells[j].h < elevation(level) {
                line[j] = level;
                queue.push((level, j));
            }
        }
    }
    line.into_iter()
        .zip(&land.cells)
        .map(|(head, c)| ease((elevation(head) - c.h) / 1.22))
        .collect()
}

// Directional fetch over 16 sectors. Weight the prevailing weather for
// both spray deposition and the later assessment of an exposed berth.
pub(super) fn fetch(land: &Land, q: P) -> f32 {
    let mut sum = 0.;
    let mut weight = 0.;
    for a in [
        p(1., 0.),
        p(0.92388, 0.38268),
        p(0.707107, 0.707107),
        p(0.38268, 0.92388),
    ] {
        for dir in [a, p(-a.z, a.x), a * -1., p(a.z, -a.x)] {
            let mut reach = 100.;
            for k in 1..=50 {
                let at = q + dir * (k as f32 * STEP);
                if !inside(at) {
                    break;
                }
                if land.height(at) >= SEA {
                    reach = k as f32 * STEP;
                    break;
                }
            }
            let weather = 1. + 1.9 * dir.dot(land.wind).max(0.);
            sum += weather * reach;
            weight += weather;
        }
    }
    sum / weight
}

pub(super) fn grow(seed: u64, land: &mut Land, rock: &[Rock]) {
    let samples = land
        .cells
        .iter()
        .zip(rock)
        .map(|(c, r)| Sample {
            h: c.h,
            climate: r.climate,
        })
        .collect::<Vec<_>>();
    let hydro = flow::history(&samples, WIDTH, seed);
    let risk = flood(land);
    let sea = river::ocean(|i| land.cells[i].h <= SEA);
    let mut salt = vec![0f32; CELLS];
    for i in 0..CELLS {
        if !sea[i] || neighbors(i).all(|j| sea[j]) {
            continue;
        }
        let exposure = fetch(land, point(i)) * 0.01;
        for j in around(i, 9) {
            let spray = exposure * ease(1. - point(i).dist(point(j)) / 18.);
            salt[j] = salt[j].max(spray);
        }
    }
    for i in 0..CELLS {
        let q = point(i);
        let h = land.cells[i].h;
        if h <= SEA {
            continue;
        }
        let slope = land.grade(i);
        let r = &rock[i];
        let s = hydro[i];
        let pocket = geology::noise(seed ^ 0x7fe4, q.x / 13., q.z / 16.);
        let grove = geology::noise(seed ^ 0xbb37, q.x / 84., q.z / 72.);
        let channel = r.seam * ease(1. - slope * 2.);
        let moisture = (0.84 * r.climate + s.change() + 0.18 * channel + 0.67 * risk[i]
            - 0.23 * slope
            + 0.07 * pocket)
            .clamp(0., 1.);
        let soil =
            0.54 + 0.23 * r.fines + 0.18 * s.silt + 0.2 * channel - 0.27 * r.hard - 0.58 * slope;
        let fertility =
            (soil + 0.16 - (moisture - 0.61).abs() * 0.63 - risk[i] * 0.53 - salt[i]).clamp(0., 1.);
        let cover = ease(
            0.08 + 0.85 * fertility + 0.23 * moisture + 0.19 * pocket + 0.29 * grove
                - 0.42 * risk[i]
                - salt[i],
        ) * ease((h - SEA) / 1.6);
        land.cells[i].soil = Soil {
            moisture,
            fertility,
            flood: risk[i],
            cover,
        };
    }
}
