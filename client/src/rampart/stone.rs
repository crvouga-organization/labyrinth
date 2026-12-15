//! Fit a pair of baked surfaces to a surveyed solid. No path, camera or
//! simulation time influences either the pale rim or the sheltered cut.
use super::*;
use bincode::Options;
use std::sync::OnceLock;
use wire::{Block, basin, region, stream};

// MILLa001. Local signed length, signed mm from flank (+500 bias), height
// fraction, mm above bed, sRGB. Faces name an axis, trapped moisture,
// abrasion, threshold for growth and their corners (third repeated for tris).
type Corner = (i16, i16, u8, i16, [u8; 3]);
type Face = (i8, u8, u8, u8, [Corner; 4]);
type Treatment = (Vec<Face>, Vec<Face>);
const LIMIT: usize = 800_000;
const BED: f32 = 0.52;

fn decode(bytes: &[u8]) -> Result<Vec<Treatment>, String> {
    let bank: Vec<Treatment> = bincode::DefaultOptions::new()
        .with_fixint_encoding()
        .with_limit(LIMIT as u64)
        .reject_trailing_bytes()
        .deserialize(bytes)
        .map_err(|e| e.to_string())?;
    let valid = |(axis, _, _, ivy, corners): &Face| {
        matches!(axis, -3 | -1 | 1 | 2 | 3)
            && corners.iter().all(|&(x, z, y, rise, _)| {
                x != i16::MIN
                    && (200..=630).contains(&z.unsigned_abs())
                    && (*ivy > 0 || z.unsigned_abs() <= 500)
                    && (0..=520).contains(&rise)
                    && (y == 255 || rise == 0)
            })
    };
    if bank.len() != 128
        || !bank.iter().all(|(near, far)| {
            (1..=140).contains(&near.len())
                && far.len() == 14
                && far.iter().all(|f| f.3 == 0)
                && near.iter().chain(far).all(valid)
        })
    {
        return Err("invalid ashlar treatment".into());
    }
    Ok(bank)
}

fn bank() -> &'static [Treatment] {
    static BANK: OnceLock<Vec<Treatment>> = OnceLock::new();
    BANK.get_or_init(|| {
        let bytes = wire::content::read(
            "ashlar",
            include_bytes!("../../../content/current/ashlar.pack"),
            b"MILLa001",
            LIMIT,
        )
        .expect("verify ashlar.pack");
        decode(&bytes).expect("validate ashlar.pack")
    })
}

// Ground is piecewise linear. An extremum along an axis-aligned footprint
// edge lies at an endpoint, a grid line, or x-z = k*step on a grid diagonal.
// The half-metre lines include all crossings of the coarser 2 m triangles.
fn skirt(seed: u64, r: &Block) -> f32 {
    let a = r.center - r.half;
    let b = r.center + r.half;
    let mut low = r.top - 1.5;
    fn edge(start: f32, end: f32, fixed: f32, mut height: impl FnMut(f32) -> f32) -> f32 {
        let step = wire::terrain::SPACING;
        let diagonal = fixed.rem_euclid(step);
        let mut h = height(start).min(height(end));
        for offset in [0., diagonal] {
            let mut q = ((start - offset) / step).floor() * step + step + offset;
            while q < end {
                h = h.min(height(q));
                q += step;
            }
            if diagonal == 0. {
                break;
            }
        }
        h
    }
    for x in [a.x, b.x] {
        low = low.min(edge(a.z, b.z, x, |z| region::height(seed, x, z)));
    }
    for z in [a.z, b.z] {
        low = low.min(edge(a.x, b.x, z, |x| region::height(seed, x, z)));
    }
    low - 0.24
}

struct Fit {
    origin: Vec3,
    along: Vec3,
    normal: Vec3,
    depth: f32,
    rise: f32,
    damp: f32,
    at_gate: bool,
    ground: [[f32; 3]; 2],
    warmth: f32,
}

impl Fit {
    fn new(seed: u64, r: &Block, key: u64, at_gate: bool) -> Self {
        let (along, normal, depth) = if r.half.x >= r.half.z {
            (X * r.half.x, Z, r.half.z)
        } else {
            (-Z * r.half.z, X, r.half.x)
        };
        let site = basin::sample(seed, r.center.x, r.center.z);
        let damp = site.map_or(0., |s| 0.78 * s.damp + 0.22 * s.runoff);
        let foot = skirt(seed, r);
        let origin = v(r.center.x, foot, r.center.z);
        // Approximate the damp line on each flank with two spans. Unlike the
        // conservative buried skirt it can climb a bank at either end.
        let ground = [-depth, depth].map(|z| {
            [-1., 0., 1.].map(|u| {
                let p = origin + along * u + normal * z;
                region::height(seed, p.x, p.z)
            })
        });
        Self {
            origin,
            along,
            normal,
            depth,
            rise: r.top - BED - foot,
            damp,
            at_gate,
            ground,
            warmth: 0.94 + ((key >> 16) & 255) as f32 * 0.00045,
        }
    }

    fn point(&self, (x, z, y, mm, _): Corner) -> Vec3 {
        let u = x as f32 / 32767.;
        // At an overlap the leading face covers its neighbour's tail.
        // This 26 mm taper avoids coplanar panels even for identical cuts.
        let distance = self.depth - (1. + u) * 0.013 + (z.abs() - 500) as f32 * 0.001;
        self.origin
            + self.along * u
            + self.normal * (z.signum() as f32 * distance)
            + Y * (self.rise * (y as f32 / 255.) + mm as f32 * 0.001)
    }

    fn paint(&self, b: &mut Paint, mesh: &[Face]) {
        let growth = if self.at_gate {
            0
        } else {
            (255. * self.damp) as u8
        };
        for &(axis, trap, wear, ivy, corners) in mesh {
            if ivy > growth {
                continue;
            }
            let direction = match axis.abs() {
                1 => self.along,
                2 => Y,
                _ => self.normal,
            } * axis.signum() as f32;
            let ps = corners.map(|c| self.point(c));
            let n = if corners[2] == corners[3] { 3 } else { 4 };
            // Same winding as Paint::face after the survey's Z reflection.
            // Set exposure per point so even a single far quad has a wet toe.
            let normal = (ps[1] - ps[0]).cross(ps[2] - ps[0]).normalize_or_zero();
            let flip = normal.dot(direction) < 0.;
            let normal = if flip { -normal } else { normal };
            let start = b.len() as u32;
            b.surface(if ivy == 0 { 9 } else { 0 });
            for (&q, &(x, z, _, _, rgb)) in ps[..n].iter().zip(&corners) {
                if ivy == 0 {
                    let [left, mid, right] = self.ground[usize::from(z > 0)];
                    let end = if x > 0 { right } else { left };
                    let h = mid + (end - mid) * (x.abs() as f32 / 32767.);
                    let contact = (1. - (q.y - h) / 1.55).clamp(0., 1.);
                    let damp = self.damp * (0.16 + 0.60 * contact) + trap as f32 / 425.;
                    b.exposure(contact, damp, wear as f32 / 255.);
                }
                let [red, green, blue] = rgb;
                let pigment = u32::from_be_bytes([0, red, green, blue]);
                b.point(q, normal, tint(pigment, self.warmth));
            }
            for j in 1..n as u32 - 1 {
                let a = start + j;
                b.indices.extend(if flip {
                    [start, a, a + 1]
                } else {
                    [start, a + 1, a]
                });
            }
        }
    }
}

pub(super) fn place(seed: u64, r: &Block, at_gate: bool, near: &mut Paint, far: &mut Paint) {
    // A page alias or a reordered survey must not resurface the wall.
    let id = u64::from(r.center.x.to_bits()) << 32 | u64::from(r.center.z.to_bits());
    let key = stream(seed % valley::PAGES as u64, id);
    let class = [5., 9., 16.].partition_point(|&length| length < 2. * r.half.x.max(r.half.z));
    let (high, low) = &bank()[class * 32 + (key as usize & 31)];
    let fit = Fit::new(seed, r, key, at_gate);
    fit.paint(near, high);
    fit.paint(far, low);
}

#[test]
fn water_changes_growth_without_moving_the_stone() {
    let r = Block {
        center: p(20., -60.),
        half: p(4.55, 0.85),
        top: 12.,
    };
    let mut fit = Fit::new(7, &r, 0, false);
    let draw = |fit: &Fit, mesh: &[Face]| {
        let mut paint = Paint::default();
        fit.paint(&mut paint, mesh);
        paint.points
    };
    for (near, far) in bank() {
        fit.damp = 0.;
        fit.at_gate = false;
        let stone = draw(&fit, near);
        let distant = draw(&fit, far);
        fit.damp = 1.;
        let green = draw(&fit, near);
        assert!(green.len() > stone.len() && green.starts_with(&stone));
        assert_eq!(draw(&fit, far), distant);
        fit.at_gate = true;
        assert_eq!(draw(&fit, near), stone);
    }
}
