//! Offline runoff and soil history. Only source heights and two bytes of
//! ecology per vertex cross the boundary into the shipped game.
mod flow;
mod gallery;
#[cfg(test)]
mod tests;

use std::{env, fs, io, path::PathBuf};
use wire::{country, region};

const PAGES: usize = wire::valley::PAGES;
fn seeds() -> [u64; PAGES] {
    std::array::from_fn(|i| i as u64)
}
const WIDTH: usize = 193;
const ROWS: usize = 273;
const PAGE_BYTES: usize = 8 + WIDTH * ROWS * 6;
const HALO: usize = 16;
const PITCH: usize = WIDTH + 2 * HALO;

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

fn survey(seed: u64) -> Vec<Vertex> {
    // Include a 32 m belt of neighbouring land in the drainage calculation.
    // Never sample the existing pack, even when rebuilding its own release.
    let grid: Vec<_> = (0..PITCH * (ROWS + 2 * HALO))
        .map(|i| {
            let x = -192. + (i % PITCH) as f32 * 2. - 2. * HALO as f32;
            let z = -448. + (i / PITCH) as f32 * 2. - 2. * HALO as f32;
            let h = region::source_sample(seed, x, z);
            let climate = country::moisture(seed, x, z);
            assert!(
                h.is_finite() && (0. ..=1.).contains(&climate),
                "invalid basin input at seed {seed}, x {x}, z {z}"
            );
            Sample { h, climate }
        })
        .collect();
    let soil = flow::history(&grid, PITCH, seed);
    let mut out = Vec::with_capacity(WIDTH * ROWS);
    for row in 0..ROWS {
        for col in 0..WIDTH {
            let i = (row + HALO) * PITCH + col + HALO;
            let sample = grid[i];
            // Seepage darkens the banks. Give neighbours across a sharp
            // step less influence than neighbours on the same floodplain.
            let mut weight = 0.;
            let mut signal = 0.;
            for y in [i - PITCH, i, i + PITCH] {
                for j in [y - 1, y, y + 1] {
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
            let edge = row.min(ROWS - row - 1).min(col.min(WIDTH - col - 1));
            let blend = (edge as f32 / 8.).min(1.);
            let damp = sample.climate + signal / weight * blend;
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
    let bytes = 40 + seeds.as_ref().len() * PAGE_BYTES;
    let mut data = Vec::with_capacity(bytes);
    data.extend_from_slice(b"MILLb002");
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
        [] => seeds().to_vec(),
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
