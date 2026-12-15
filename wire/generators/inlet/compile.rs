//! Build from the bedrock and the country's unmodified perimeter. No world,
//! town pack or previous release is read, even for the first compilation.
use std::{env, fs};
use wire::{
    P, country,
    harbor::{self, DECK, SEA},
    p, stream,
    valley::PAGES,
};

#[path = "../../src/inlet/format.rs"]
mod format;
use format::*;

// Reuse the catchment workshop's priority flood, D8 area and three storms.
#[derive(Clone, Copy)]
struct Sample {
    h: f32,
    climate: f32,
}
#[path = "../basin/flow.rs"]
mod flow;

mod access;
mod choices;
mod geology;
mod navigation;
mod river;
#[cfg(test)]
mod tests;
mod verify;

fn ease(t: f32) -> f32 {
    let t = t.clamp(0., 1.);
    t * t * (3. - 2. * t)
}

fn mix(a: f32, b: f32, t: f32) -> f32 {
    a + t * (b - a)
}

fn point(i: usize) -> P {
    p(
        WEST + STEP * (i % WIDTH) as f32,
        SOUTH + STEP * (i / WIDTH) as f32,
    )
}

fn node(q: P) -> usize {
    assert!(inside(q), "outside inlet {q:?}");
    ((q.z - SOUTH) / STEP).round() as usize * WIDTH + ((q.x - WEST) / STEP).round() as usize
}

fn neighbors(i: usize) -> impl Iterator<Item = usize> {
    let (x, z) = (i % WIDTH, i / WIDTH);
    (z.saturating_sub(1)..=(z + 1).min(ROWS - 1)).flat_map(move |r| {
        (x.saturating_sub(1)..=(x + 1).min(WIDTH - 1))
            .map(move |c| r * WIDTH + c)
            .filter(move |&j| j != i)
    })
}

fn mm(v: f32) -> i16 {
    let n = (v * 1000.).round();
    assert!(n.abs() < 32768.);
    n as i16
}

fn fraction(t: f32) -> u8 {
    assert!(t.is_finite());
    (255. * t.clamp(0., 1.)).round() as u8
}

#[derive(Clone, Copy)]
struct Cell {
    h: f32,
    stage: i16,
    velocity: [i16; 2],
    soil: Soil,
}

struct Land {
    cells: Vec<Cell>,
    // Centreline samples in south-to-north order, starting at salt water.
    river: Vec<river::Section>,
}

impl Land {
    fn height(&self, q: P) -> f32 {
        Triangle::at(q).unwrap().sample(|i| self.cells[i].h)
    }

    fn water(&self, q: P) -> Option<f32> {
        let tri = Triangle::at(q)?;
        let level = tri.sample(|i| {
            let mm = self.cells[i].stage;
            if mm == NO_RIVER {
                f32::NAN
            } else {
                mm as f32 * 0.001
            }
        });
        (level > self.height(q)).then_some(level)
    }

    fn grade(&self, i: usize) -> f32 {
        neighbors(i)
            .map(|j| (self.cells[i].h - self.cells[j].h).abs() / point(i).dist(point(j)))
            .fold(0., f32::max)
    }

    fn write(&self, seed: u64, s: Site, out: &mut Vec<u8>) {
        let start = out.len();
        out.extend(seed.to_le_bytes());
        for q in [
            s.origin, s.landing, s.beacon, s.wheel, s.bridge, s.across, s.well, s.market, s.exit,
        ] {
            out.extend(q.x.to_le_bytes());
            out.extend(q.z.to_le_bytes());
        }
        for &Cell {
            h,
            stage,
            velocity,
            soil,
        } in &self.cells
        {
            out.extend(h.to_le_bytes());
            for value in [stage, velocity[0], velocity[1]] {
                out.extend(value.to_le_bytes());
            }
            out.extend([soil.moisture, soil.fertility, soil.flood, soil.cover].map(fraction));
        }
        assert_eq!(out.len() - start, PAGE);
    }
}

fn build_page(seed: u64, out: &mut Vec<u8>) -> bool {
    let rocks = geology::erode(seed);
    let land = river::drain(seed, &rocks, 0.);
    let Some(plan) = choices::settle(&land, None) else {
        eprintln!("no settlement on {seed}");
        return false;
    };
    land.write(seed, plan.site, out);
    let page = Page(&out[out.len() - PAGE..]);
    verify::certify(seed, &land, &plan, page);
    true
}

pub fn build() {
    let path = env::args_os().nth(1).expect("inlet OUTFILE");
    let mut out = Vec::with_capacity(PAGES * PAGE + 40);
    out.extend(FORMAT);
    let failures: Vec<_> = (0..PAGES as u64)
        .filter(|&seed| !build_page(seed, &mut out))
        .collect();
    assert!(failures.is_empty(), "failed surveys {failures:?}");
    out.extend(blake3::hash(&out).as_bytes());
    assert_eq!(out.len(), PAGES * PAGE + 40);
    fs::write(path, out).unwrap();
}
