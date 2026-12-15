//! Offline runoff and soil history. Only source heights and two bytes of
//! ecology per vertex cross the boundary into the shipped game.
mod flow;
mod gallery;
#[cfg(test)]
mod tests;

use std::{env, fs, io, path::PathBuf};
use wire::{
    basin::{self, ROWS, WIDTH},
    country, harbor, region,
};

#[cfg(test)]
const PAGES: usize = wire::valley::PAGES;

fn seeds() -> Vec<u64> {
    wire::worlds::installed().to_vec()
}

pub fn survey_installed() -> Vec<u8> {
    bake(wire::worlds::installed(), |_, _| {})
}
#[derive(Clone, Copy)]
struct Sample {
    h: f32,
    climate: f32,
}

struct Vertex {
    sample: Sample,
    damp: u8,
    runoff: u8,
    silt: f32,
}

fn quantize(t: f32) -> u8 {
    (t.clamp(0., 1.) * 255.).round() as u8
}

fn point(i: usize) -> wire::P {
    wire::p(
        basin::WEST + (i % WIDTH) as f32 * region::STEP,
        basin::SOUTH + (i / WIDTH) as f32 * region::STEP,
    )
}

// The whole sweep of the axis-aligned cutter lies inside this envelope.
// A linear triangle cannot be higher than its highest supporting vertex.
// Round outwards to include every triangle touching the hull.
fn approach_depth(seed: u64, height: impl Fn(usize) -> f32) -> f32 {
    let lo = harbor::boat(seed, 0) - harbor::HALF;
    let hi = harbor::berth(seed) + harbor::HALF;
    let cell = |v: f32| v / region::STEP;
    let left = cell(lo.x - basin::WEST).floor() as usize;
    let right = cell(hi.x - basin::WEST).ceil() as usize;
    let stern = cell(lo.z - basin::SOUTH).floor() as usize;
    let bow = cell(hi.z - basin::SOUTH).ceil() as usize;
    let mut depth = f32::INFINITY;
    for row in stern..=bow {
        for col in left..=right {
            depth = depth.min(harbor::SEA - height(row * WIDTH + col));
        }
    }
    depth
}

fn landing(seed: u64, grid: &[Sample]) {
    // Voyage::install uses a 0.97 m half-height collider below the deck.
    // Allow 20 cm of clear water below the physical keel.
    let draft = harbor::SEA - (harbor::DECK - 2. * 0.97);
    let depth = approach_depth(seed, |i| grid[i].h);
    assert!(
        depth >= draft + 0.20,
        "shallow berth on page {seed}: {depth} m"
    );
    let end = wire::inlet::site(seed).landing;
    let bank = wire::terrain::town::height(seed, end);
    assert!(
        bank > harbor::SEA && (bank - harbor::DECK).abs() <= 0.25,
        "pier misses its dry bank on page {seed}: {bank} m"
    );
}

fn survey(seed: u64) -> Vec<Vertex> {
    // The entire catchment fits between submerged edges. Never sample an
    // existing bank, even when rebuilding its own release.
    let grid: Vec<_> = (0..WIDTH * ROWS)
        .map(|i| {
            let wire::P { x, z } = point(i);
            let h = region::source_sample(seed, x, z);
            let climate = wire::inlet::soil(seed, wire::p(x, z)).moisture;
            assert!(
                h.is_finite() && (0. ..=1.).contains(&climate),
                "invalid basin input at seed {seed}, x {x}, z {z}"
            );
            if x == basin::WEST || x == basin::EAST || z == basin::SOUTH || z == basin::NORTH {
                assert_eq!(
                    h,
                    country::SEABED,
                    "exposed survey edge at seed {seed}, x {x}, z {z}"
                );
            }
            Sample { h, climate }
        })
        .collect();
    landing(seed, &grid);
    let soil = flow::history(&grid, WIDTH, seed);
    let mut out = Vec::with_capacity(WIDTH * ROWS);
    for (i, &sample) in grid.iter().enumerate() {
        if sample.h <= harbor::SEA {
            out.push(Vertex {
                sample,
                damp: 0,
                runoff: 0,
                silt: 0.,
            });
        } else {
            // Seepage darkens the banks. Give neighbours across a sharp
            // step less influence than neighbours on the same floodplain.
            let mut weight = 0.;
            let mut signal = 0.;
            for y in [i - WIDTH, i, i + WIDTH] {
                for j in [y - 1, y, y + 1] {
                    if grid[j].h <= harbor::SEA {
                        continue;
                    }
                    let dh = grid[j].h - sample.h;
                    let kernel = if i == j {
                        4.
                    } else if i == y || j == y {
                        2.
                    } else {
                        1.
                    };
                    let w = kernel / (1. + 6. * dh * dh);
                    signal += soil[j].change() * w;
                    weight += w;
                }
            }
            let damp = sample.climate + signal / weight;
            out.push(Vertex {
                sample,
                damp: quantize(damp),
                runoff: quantize((soil[i].area as f32).log2() / 12.),
                silt: soil[i].silt,
            });
        }
    }
    out
}

fn bake(seeds: impl AsRef<[u64]>, mut review: impl FnMut(u64, &[Vertex])) -> Vec<u8> {
    let bytes = 40 + seeds.as_ref().len() * basin::PAGE;
    let mut data = Vec::with_capacity(bytes);
    data.extend_from_slice(basin::FORMAT);
    for &seed in seeds.as_ref() {
        let vertices = survey(seed);
        review(seed, &vertices);
        data.extend_from_slice(&seed.to_le_bytes());
        for v in vertices {
            data.extend_from_slice(&v.sample.h.to_le_bytes());
            data.extend_from_slice(&[v.damp, v.runoff]);
        }
    }
    data.extend_from_slice(blake3::hash(&data).as_bytes());
    debug_assert_eq!(data.len(), bytes);
    data
}

fn main() -> Result<(), Box<dyn std::error::Error>> {
    let usage = "cargo run --locked -p wire --example basin -- OUTFILE [SEED SEED SEED]";
    let mut args = env::args_os().skip(1);
    let out = PathBuf::from(args.next().ok_or(usage)?);
    let requested = args
        .map(|a| a.to_string_lossy().parse::<u64>())
        .collect::<Result<Vec<_>, _>>()?;
    let seeds = match requested.as_slice() {
        [] => seeds(),
        &[a, b, c] if a != b && b != c && a != c => vec![a, b, c],
        _ => {
            return Err(io::Error::new(
                io::ErrorKind::InvalidInput,
                format!("expected three distinct seeds. Run {usage}"),
            )
            .into());
        }
    };
    let review = env::var_os("BASIN_GALLERY").map(PathBuf::from);
    let mut page = String::new();
    let data = bake(seeds, |seed, vertices| {
        if review.is_some() {
            gallery::row(&mut page, seed, vertices);
        }
    });
    if let Some(path) = review {
        if path == out {
            return Err("give BASIN_GALLERY its own HTML output path".into());
        }
        fs::write(path, gallery::finish(page))?;
    }
    fs::write(out, data)?;
    Ok(())
}
