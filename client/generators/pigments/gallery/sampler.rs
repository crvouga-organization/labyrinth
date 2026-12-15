//! CPU study of the WGSL projection, repeat sampler and pigment response.
//! No GPU timing, native light calibration, or Bevy shader integration.
use super::super::{MAGIC, N, SIDES};
use glam::{Vec2, Vec3, Vec3Swizzles, Vec4, vec2, vec3, vec4};
use std::path::Path;

struct Level {
    side: i32,
    pixels: Vec<Vec4>,
}

impl Level {
    fn bilinear(&self, uv: Vec2) -> Vec4 {
        let f = uv * self.side as f32 - 0.5;
        let cell = f.floor().as_ivec2();
        let t = f - f.floor();
        let x = cell.x.rem_euclid(self.side);
        let y = cell.y.rem_euclid(self.side);
        let row = |j| {
            let k = j * self.side;
            self.pixels[(k + x) as usize].lerp(self.pixels[(k + (x + 1) % self.side) as usize], t.x)
        };
        row(y).lerp(row((y + 1) % self.side), t.y)
    }
}

struct Pyramid(Vec<Level>);
impl Pyramid {
    fn sample(&self, p: Vec2, dx: Vec2, dy: Vec2) -> Vec4 {
        let footprint = dx.length_squared().max(dy.length_squared()).sqrt() * self.0[0].side as f32;
        if footprint <= 1. {
            return self.0[0].bilinear(p);
        }
        let lod = footprint.log2().min((self.0.len() - 1) as f32);
        let i = lod.floor() as usize;
        let a = self.0[i].bilinear(p);
        if i == self.0.len() - 1 {
            a
        } else {
            a.lerp(self.0[i + 1].bilinear(p), lod.fract())
        }
    }
}

pub struct Atlas(Vec<Pyramid>);
pub struct Clouds(Pyramid);

fn drift(uv: Vec2) -> Vec2 {
    let phase = uv.x * vec2(0.379, 0.271) + uv.y * vec2(0.113, -0.389);
    let t = (2. * (phase - phase.floor()) - 1.).abs();
    t * t * (3. - 2. * t) - 0.5
}

fn cut(uv: Vec2, variation: Vec2) -> Vec2 {
    uv + variation * drift(uv)
}

fn rock_planes(normal: Vec3) -> (bool, bool, f32, f32) {
    let a = normal.dot(vec3(-0.62, -0.35, 1.)).abs() * 0.8146251;
    let b = normal.dot(vec3(1., -0.42, 0.54)).abs() * 0.8253478;
    let top = normal.y.abs();
    let replace_a = a <= b && a <= top;
    let replace_b = b < a && b <= top;
    let area = vec2(
        if replace_a { top } else { a },
        if replace_b { top } else { b },
    );
    let least = top.min(a.min(b));
    let weights = area * ((area - least) * 16.).min(Vec2::ONE);
    let sum = weights.x + weights.y;
    (
        replace_a,
        replace_b,
        weights.y / sum.max(0.0001),
        (40. * sum).min(1.),
    )
}

fn checked(path: &Path, magic: &[u8; 8]) -> Vec<u8> {
    let mut bytes = std::fs::read(path).unwrap();
    let end = bytes.len() - 32;
    assert_eq!(&bytes[..8], magic);
    assert_eq!(blake3::hash(&bytes[..end]).as_bytes(), &bytes[end..]);
    bytes.truncate(end);
    bytes
}

impl Atlas {
    pub fn load(path: &Path) -> Self {
        Self::decode(&checked(path, MAGIC))
    }

    pub fn decode(bytes: &[u8]) -> Self {
        let mut at = 8;
        let mut layers = Vec::new();
        for _ in super::super::LAYERS {
            let mut mips = Vec::new();
            for side in SIDES {
                let end = at + 4 * side * side;
                let pixels = bytes[at..end]
                    .as_chunks::<4>()
                    .0
                    .iter()
                    .map(|&rgba| Vec4::from_array(rgba.map(|v| v as f32 / 255.)))
                    .collect();
                mips.push(Level {
                    side: side as i32,
                    pixels,
                });
                at = end;
            }
            layers.push(Pyramid(mips));
        }
        assert_eq!(at, bytes.len());
        Self(layers)
    }
}

impl Clouds {
    pub fn load() -> Self {
        let path = Path::new(env!("CARGO_MANIFEST_DIR")).join("../../content/current/cumulus.pack");
        let clouds = checked(&path, b"MILLc001");
        let mut levels = Vec::new();
        let mut at = 8;
        for i in 0..10 {
            let side = 512 >> i;
            let end = at + side * side * 2;
            let pixels = clouds[at..end]
                .as_chunks::<2>()
                .0
                .iter()
                .map(|&[r, g]| vec4(r as f32, g as f32, 0., 0.) / 255.)
                .collect();
            levels.push(Level {
                side: side as i32,
                pixels,
            });
            at = end;
        }
        assert_eq!(at, clouds.len());
        Self(Pyramid(levels))
    }

    // Only the old material brush is reproduced. Illumination, contact,
    // camera and geometry stay identical on both sides of the comparison.
    pub fn cloud(&self, p: Vec3, dx: Vec3, dy: Vec3, base: Vec3) -> Vec3 {
        let uv = |p: Vec3| vec2(p.x + 0.65 * p.z, p.y + 0.74 * p.z);
        let brush = |s: Vec2, o: f32| self.0.sample((uv(p) + o) * s, uv(dx) * s, uv(dy) * s);
        let wash = brush(vec2(0.19, 0.285), 0.).x + 0.06;
        let streak = brush(vec2(0.69, 3.3), 0.012 * wash);
        let grain = streak.x + 0.06;
        let stroke = streak.y - 0.22;
        let stain =
            0.82 + 0.20 * wash + 0.14 * (4. * grain).floor() * 0.33 + 0.095 * (stroke - 0.5);
        let fleck =
            super::super::brush::ramp(0.79, 0.89, 0.5 * wash + 0.35 * grain + 0.15 * stroke);
        base * stain + vec3(0.09, 0.063, 0.04) * fleck
    }
}

impl Atlas {
    pub fn tile(&self, layer: usize, x: usize, y: usize) -> Vec3 {
        self.0[layer].0[0].pixels[(N - y - 1) * N + x].truncate() * 2.
    }

    pub fn ink(&self, id: usize, pos: Vec3, dx: Vec3, dy: Vec3, normal: Vec3) -> Vec4 {
        let n = normal.abs();
        let plane = |p: Vec3| {
            if n.y >= n.x.max(n.z) {
                p.xz()
            } else if n.x > n.z {
                p.zy()
            } else {
                p.xy()
            }
        };
        let project = |p: Vec3| {
            let plane = plane(p);
            let uv = plane / 3.2;
            let mut broad = uv * vec2(0.621, 0.743);
            let mut top = p.xz() / 3.87;
            let primary = match id {
                1 => {
                    broad = vec2(p.z - 0.54 * p.x, p.y + 0.42 * p.x) / 4.9;
                    let uv = vec2(p.x + 0.62 * p.z, p.y + 0.35 * p.z) / 3.2;
                    let fold = drift(uv + 0.59 * broad);
                    broad += vec2(fold.y, fold.x) * vec2(0.14, 0.12);
                    top += fold * 0.18;
                    uv + fold * vec2(0.19, 0.16)
                }
                2 => {
                    let spread = drift(uv);
                    broad -= spread * vec2(0.12, 0.052);
                    uv + spread * vec2(0.19, 0.064)
                }
                3 => {
                    broad = plane / vec2(6.9, 5.1);
                    cut(plane / vec2(3.6, 2.4), vec2(0.16, 0.010))
                }
                4 => cut(plane / vec2(2.56, 1.28), vec2(0.28, 0.045)),
                5 => plane / 0.54,
                6 => {
                    let uv = p.xz() / 2.56;
                    let bank = drift(uv);
                    broad = 0.52 * uv + 0.27 * vec2(uv.y, -uv.x) - 0.16 * vec2(bank.y, bank.x);
                    uv + 0.31 * bank
                }
                7 => plane / 0.72,
                8 => cut(vec2(plane.y, plane.x) / vec2(2.56, 1.28), vec2(0.28, 0.045)),
                _ => unreachable!(),
            };
            (primary, broad, top)
        };
        let (a, b, balance, detail) = match id {
            1 => rock_planes(normal),
            2 => (false, false, 0.50 + 0.76 * drift(plane(pos) / 3.2).x, 1.),
            3 => (false, false, 0.24, 1.),
            6 => (false, false, 0.50 + 0.58 * drift(pos.xz() / 2.56).x, 1.),
            _ => (false, false, 0.50, 1.),
        };
        let pair = |v: Vec3| {
            let (p, q, top) = project(v);
            (
                if a { top } else { p },
                if b { top } else { q + vec2(0.317, 0.143) },
            )
        };
        let (p, q) = pair(pos);
        let (px, qx) = pair(pos + dx);
        let (py, qy) = pair(pos + dy);
        let layer = if id == 8 { 3 } else { id - 1 };
        let ink = self.0[layer].sample(p, px - p, py - p);
        if id > 3 && id != 6 {
            return ink;
        }
        let wash = self.0[if id == 3 { 1 } else { layer }].sample(q, qx - q, qy - q);
        let bias = 1.16 * balance * (1. - balance);
        let k = (balance + bias * (wash.w - ink.w)).clamp(0., 1.);
        let merged = ink.lerp(wash, k);
        let colour = (merged.truncate() - 0.5) * (1. + 1.19 * k * (1. - k)) + 0.5;
        Vec4::splat(0.5).lerp(colour.extend(merged.w), detail)
    }
}

pub fn finish(ink: Vec4, mineral: bool, wet: f32, rub: f32) -> Vec3 {
    let uptake = wet * (0.47 + 0.62 * ink.w) * (1. - 0.36 * rub);
    let darken = Vec3::ONE - uptake * vec3(0.52, 0.42, 0.34);
    let mut paint = (2. * ink.truncate()).lerp(vec3(1.26, 1.18, 1.07), 0.49 * rub);
    if mineral {
        let edge = (1. - 7. * (wet + 0.22 * ink.w - 0.56).abs()).max(0.);
        paint += vec3(0.46, 0.42, 0.31) * (edge * ink.w);
    }
    paint.max(Vec3::ZERO) * darken
}

#[test]
fn folded_cliffs_keep_a_visible_cut_on_every_slope() {
    let x = vec3(-0.62, -0.35, 1.).normalize();
    let z = vec3(1., -0.42, 0.54).normalize();
    let mut worst = 1.0_f32;
    for lat in -90..=90 {
        for lon in 0..360 {
            let (s, c) = (lat as f32).to_radians().sin_cos();
            let (u, v) = (lon as f32).to_radians().sin_cos();
            let n = vec3(c * u, s, c * v);
            let (a, b, weight, detail) = rock_planes(n);
            assert!(!(a && b) && (0.0..=1.).contains(&weight) && detail > 0.99);
            let area_a = n.dot(if a { Vec3::Y } else { x }).abs();
            let area_b = n.dot(if b { Vec3::Y } else { z }).abs();
            worst = worst.min(area_a.max(area_b));
        }
    }
    eprintln!("smallest retained face-on fraction {worst:.3}");
    assert!(worst > 0.44);
}
