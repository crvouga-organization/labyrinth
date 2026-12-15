//! CPU-only fit studies. A small depth buffer resolves actual recesses,
//! occlusion and ground intersections from the release decoder's triangles.
//! This untextured diffuse study is not a native frame or a GPU benchmark.
#[path = "../../geometry/src/house.rs"]
#[allow(dead_code)]
mod reader;
#[allow(dead_code)]
mod survey;
use reader::*;
use std::{fmt::Write, fs, path::PathBuf};
use wire::{Block, p};

const W: usize = 432;
const H: usize = 384;
const COLS: usize = 4;
const ROWS: usize = TRADES.len() * STYLES / COLS;
const WIDTH: usize = W * COLS;
const HEIGHT: usize = H * ROWS;
const SIZE: usize = WIDTH * HEIGHT * 3;

fn bmp(rgb: &[u8]) -> Vec<u8> {
    let mut bytes = vec![0; 54];
    bytes[..2].copy_from_slice(b"BM");
    for (i, v) in [
        (2, SIZE + 54),
        (10, 54),
        (14, 40),
        (18, WIDTH),
        (22, HEIGHT),
        (34, SIZE),
    ] {
        bytes[i..i + 4].copy_from_slice(&(v as u32).to_le_bytes());
    }
    bytes[26] = 1;
    bytes[28] = 24;
    for row in rgb.as_chunks::<{ WIDTH * 3 }>().0.iter().rev() {
        bytes.extend_from_slice(row);
    }
    bytes
}

fn sub(a: Point, b: Point) -> Point {
    [a[0] - b[0], a[1] - b[1], a[2] - b[2]]
}
fn dot(a: Point, b: Point) -> f32 {
    a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
}
fn cross([x, y, z]: Point, [u, v, w]: Point) -> Point {
    [y * w - z * v, z * u - x * w, x * v - y * u]
}

fn draw(buffer: &mut [u8], index: usize, faces: &[Face], yaw: f32, tilt: f32) {
    let mut depth = vec![f32::NEG_INFINITY; W * H];
    let right = [yaw.cos(), 0., -yaw.sin()];
    let eye = [yaw.sin() * tilt.cos(), tilt.sin(), yaw.cos() * tilt.cos()];
    let up = cross(eye, right);
    let offset = (index % COLS) * W + (index / COLS) * H * WIDTH;
    let project = |p: Point| {
        let q = sub(p, [0., 2.55, 0.]);
        [
            W as f32 * 0.5 + dot(q, right) * 39.,
            H as f32 * 0.5 - dot(q, up) * 39.,
            dot(q, eye),
        ]
    };
    for f in faces {
        let pts = f.points.map(project);
        for i in 1..f.len() - 1 {
            let [a, b, c] = [pts[0], pts[i], pts[i + 1]];
            let ab = sub(b, a);
            let ac = sub(c, a);
            let det = ab[0] * ac[1] - ab[1] * ac[0];
            if det >= -0.00001 {
                continue;
            }
            let n = cross(
                sub(f.points[i], f.points[0]),
                sub(f.points[i + 1], f.points[0]),
            );
            let sun = dot(n, [-0.40, 0.75, 0.52]) / dot(n, n).sqrt();
            let light =
                (0.74 + 0.45 * sun.max(0.) + 0.076 * n[1] / dot(n, n).sqrt()).clamp(0.6, 1.16);
            let bounds = |k: usize, max: usize| {
                (a[k].min(b[k]).min(c[k]).floor() as usize)
                    ..(a[k].max(b[k]).max(c[k]).ceil() as usize).min(max)
            };
            for y in bounds(1, H) {
                for x in bounds(0, W) {
                    let dx = x as f32 + 0.5 - a[0];
                    let dy = y as f32 + 0.5 - a[1];
                    let u = (dx * ac[1] - dy * ac[0]) / det;
                    let v = (dy * ab[0] - dx * ab[1]) / det;
                    if u < 0. || v < 0. || u + v > 1. {
                        continue;
                    }
                    let z = a[2] + u * ab[2] + v * ac[2];
                    if z < depth[x + y * W] {
                        continue;
                    }
                    depth[x + y * W] = z;
                    for k in 0..3 {
                        let channel = |j: usize| ((f.colors[j] >> (8 * k)) & 255) as f32;
                        let value = channel(0) * (1. - u - v) + channel(i) * u + channel(i + 1) * v;
                        buffer[(offset + x + WIDTH * y) * 3 + k] = (value * light) as u8;
                    }
                }
            }
        }
    }
}

fn sheet(bank: &Kit, yaw: f32, tilt: f32, grade: f32, distant: bool) -> Vec<u8> {
    let mut pixels = vec![0; SIZE];
    for c in pixels.as_chunks_mut::<3>().0 {
        c.copy_from_slice(&[219, 222, 213]);
    }
    for trade in TRADES {
        for style in 0..STYLES {
            let index = trade as usize * STYLES + style;
            let lot = Block {
                center: p(0., 0.),
                half: p(2.6, 2.48),
                top: 4.18,
            };
            let ground = |q: wire::P| grade * q.x - 0.095 * q.z;
            let fit = survey::fit(&lot, p(0., 3.48), ground);
            let source = if distant {
                bank.distant(trade, style)
            } else {
                bank.faces(trade, style)
            };
            let mut faces: Vec<_> = source.filter_map(|f| fit.place(f)).collect();
            // Extend the cutaway towards the observer so the bottom of the
            // buried skirt cannot show below the edge of a tiny study plane.
            faces.push(Face {
                control: 0,
                points: [(-7., -6.), (-7., 110.), (7., 110.), (7., -6.)].map(|(u, v)| {
                    let x = u * yaw.cos() + v * yaw.sin();
                    let z = v * yaw.cos() - u * yaw.sin();
                    [x, ground(p(x, z)), z]
                }),
                colors: [0x7c785b, 0xb3a07a, 0xbda986, 0x7b7959],
            });
            draw(&mut pixels, index, &faces, yaw, tilt);
        }
    }
    bmp(&pixels)
}

fn main() -> Result<(), Box<dyn std::error::Error>> {
    let mut seeds = std::env::args()
        .skip(1)
        .map(|s| s.parse::<u64>())
        .collect::<Result<Vec<_>, _>>()?;
    if seeds.is_empty() {
        seeds.push(houses::RELEASE);
    }
    let dir = PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("../../../.local/review/houses");
    fs::create_dir_all(&dir)?;
    let mut html = String::from(
        "<!doctype html><meta charset=utf-8><title>Fishing town studies</title><style>body{font:16px system-ui;color:#463c35;background:#f6f1e7;margin:3%}img{width:100%;display:block}h3{margin-top:2em}</style><h1>Fishing town</h1><p>Untextured CPU studies with sloped ground, no shadows or atmospheric effects. Read across in pairs. Mill and inn, net loft and fish stall, cooper and sail loft, smokehouse and home, cottage and store.</p>",
    );
    for seed in seeds {
        let data = houses::bake(seed);
        let bank = Kit::read(&data[8..data.len() - 32])?;
        write!(html, "<h2>Construction seed {seed}</h2>")?;
        println!("seed={seed} bytes={}", data.len());
        for (name, yaw, tilt, grade) in [
            ("street", 0.42, 0.078, 0.23),
            ("distant", 0.42, 0.078, 0.23),
            ("return", -2.58, 0.31, 0.23),
            ("roof", -0.61, 0.66, -0.23),
        ] {
            let path = format!("{seed}-{name}.bmp");
            fs::write(
                dir.join(&path),
                sheet(&bank, yaw, tilt, grade, name == "distant"),
            )?;
            write!(
                html,
                "<h3>{name}</h3><img src='{path}' alt='{name} · construction seed {seed}'>"
            )?;
        }
    }
    let path = dir.join("index.html");
    fs::write(&path, html)?;
    println!("{}", path.canonicalize()?.display());
    Ok(())
}
