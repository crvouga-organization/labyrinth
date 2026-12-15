//! Offline detail colour relative to the artist's linear vertex paint.
//! Alpha records how readily a recess or exposed fibre takes up moisture.
use brush::Brush;
use glam::{Vec2, Vec4, vec2, vec4};

mod brush;
mod loom;
mod stone;
mod timber;
mod yard;

#[cfg(test)]
#[path = "tests/fixture.rs"]
mod fixture;
#[cfg(test)]
#[path = "gallery/proof.rs"]
mod proof;

const MAGIC: &[u8; 8] = b"MILLm101";
const N: usize = 320;
const SIDES: [usize; 9] = [320, 160, 80, 40, 20, 10, 5, 2, 1];
const BANK_BYTES: usize = 3_822_880;
type Pixel = [u8; 4];

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
#[repr(u32)]
enum Material {
    Bedrock = 1,
    Render,
    Masonry,
    Timber,
    EndGrain,
    Yard,
    Cloth,
}
use Material::*;
const LAYERS: [Material; 7] = [Bedrock, Render, Masonry, Timber, EndGrain, Yard, Cloth];

struct Tile(Vec<Vec4>);
impl Material {
    fn ground(self, brush: Brush, p: Vec2) -> Vec4 {
        match self {
            Bedrock => stone::outcrop(brush, p),
            Render => stone::render(brush, p),
            Masonry => stone::courses(brush, p),
            Timber | EndGrain => timber::cut(brush, p, self == EndGrain),
            Yard => yard::earth(brush, p),
            Cloth => loom::twill(brush, p),
        }
    }

    fn paint(self, seed: u64) -> Tile {
        let brush = Brush(seed).fork(self as u64);
        let mut tile = Tile(
            (0..N * N)
                .map(|i| {
                    let p = (vec2((i % N) as f32, (i / N) as f32) + 0.5) / N as f32;
                    self.ground(brush, p)
                })
                .collect(),
        );
        match self {
            Bedrock | Render | Masonry => stone::weather(&mut tile, brush, self),
            Timber | EndGrain => timber::scuff(&mut tile, brush, self == EndGrain),
            Yard => yard::scatter(&mut tile, brush),
            Cloth => loom::slubs(&mut tile, brush),
        }
        tile
    }
}

impl Tile {
    fn encode(&self) -> Vec<Pixel> {
        // A whole repeat under a pixel tends to the authored colour. Leave
        // room on both sides of unity for chips, recesses and mineral bloom.
        let mut mean = self.0.iter().copied().sum::<Vec4>() / (N * N) as f32;
        mean.w = 1.;
        let gain = vec4(127.5, 127.5, 127.5, 255.) / mean;
        self.0
            .iter()
            .map(|&t| {
                assert!(t.is_finite() && t.min_element() >= 0. && t.w <= 1.);
                (t * gain).to_array().map(|v| v.round() as u8)
            })
            .collect()
    }
}

// Each target side divides the original. Even 5 -> 2 covers every input
// texel exactly once, with no recursive byte rounding or cross-layer bleed.
fn mip(full: &[Pixel], side: usize) -> Vec<Pixel> {
    let stride = N / side;
    let area = (stride * stride) as u32;
    let mut result = vec![[0; 4]; side * side];
    for (i, out) in result.iter_mut().enumerate() {
        let start = ((i / side) * N + i % side) * stride;
        let mut sums = [area / 2; 4];
        for y in 0..stride {
            let k = start + y * N;
            for pixel in &full[k..k + stride] {
                for c in 0..4 {
                    sums[c] += u32::from(pixel[c]);
                }
            }
        }
        *out = sums.map(|s| (s / area) as u8);
    }
    result
}

fn luminance([r, g, b, _]: Pixel) -> f32 {
    (0.2126 * r as f32 + 0.7152 * g as f32 + 0.0722 * b as f32) / 127.5
}

fn contrast(pixels: &[Pixel]) -> f32 {
    let variance = pixels
        .iter()
        .map(|&p| {
            let d = luminance(p) - 1.;
            d * d
        })
        .sum::<f32>()
        / pixels.len() as f32;
    variance.sqrt()
}

// A wrapped neighbourhood must read like the interior, including chroma
// and uptake. Some rows legitimately cross a seam in the stone or cloth.
fn edge_costs(full: &[Pixel], vertical: bool) -> (f32, f32) {
    let sample = |a, b| full[if vertical { a + b * N } else { b + a * N }];
    let mut jumps = [0.; N];
    for (a, line) in jumps.iter_mut().enumerate() {
        for b in 0..N {
            let now = sample(a, b);
            let prior = sample((a + N - 1) % N, b);
            for c in 0..4 {
                *line += f32::from(now[c].abs_diff(prior[c])) / (N * 4) as f32;
            }
        }
    }
    let seam = jumps[0];
    let interior = &mut jumps[1..];
    let average = interior.iter().sum::<f32>() / interior.len() as f32;
    interior.sort_unstable_by(f32::total_cmp);
    assert!(
        average > 0. && seam <= 1.65 * interior[interior.len() * 99 / 100],
        "outlier wrap edge {seam}"
    );
    (average, seam / average)
}

fn check(layer: Material, full: &[Pixel]) {
    let close = contrast(full);
    let middle = contrast(&mip(full, 40));
    let clipped = full.iter().filter(|p| p[..3].contains(&255)).count();
    let mean = mip(full, 1)[0];
    let (_, x) = edge_costs(full, true);
    let (_, y) = edge_costs(full, false);
    eprintln!(
        "{layer:?}: RMS {close:.3} at 320, {middle:.3} at 40, edges ×{x:.2} ×{y:.2}, clipped {clipped}, mean {mean:?}"
    );
    assert!(
        (0.10..0.40).contains(&close),
        "{layer:?} lacks texture or overpowers the paint"
    );
    assert!(
        middle > 0.045 && middle < close,
        "{layer:?} lost its large shapes"
    );
    assert!(
        clipped < N * N / 200,
        "{layer:?} blew out the lightest strokes"
    );
    assert!(mean[..3].iter().all(|v| (126..=129).contains(v)));
    assert!(
        (24..220).contains(&mean[3]),
        "{layer:?} lost its damp response"
    );
}

fn bake(seed: u64) -> Vec<u8> {
    let mut bank = Vec::with_capacity(BANK_BYTES);
    bank.extend_from_slice(MAGIC);
    for layer in LAYERS {
        let full = layer.paint(seed).encode();
        check(layer, &full);
        bank.extend_from_slice(full.as_flattened());
        for side in &SIDES[1..] {
            bank.extend_from_slice(mip(&full, *side).as_flattened());
        }
    }
    bank.extend_from_slice(blake3::hash(&bank).as_bytes());
    assert_eq!(bank.len(), BANK_BYTES);
    bank
}

pub fn build() {
    let mut args = std::env::args().skip(1);
    let out = args.next().expect("usage: pigments OUTPUT SEED");
    let seed = args.next().unwrap().parse().unwrap();
    assert!(args.next().is_none());
    std::fs::write(out, bake(seed)).unwrap();
}
