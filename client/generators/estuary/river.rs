//! Trim the physical river stage to the very triangles that support feet.
//! A dry survey corner may still have stage beneath the bank. Keeping it
//! through interpolation avoids stair-steps at low, oblique shorelines.
use super::format::{RIVER_XZ, River};
use std::collections::BTreeMap;
use wire::{
    P,
    harbor::SEA,
    inlet, p,
    port::current::{self, Drive},
    region,
    terrain::town,
};

#[derive(Clone, Copy)]
struct Sample {
    q: P,
    h: f32,
    v: P,
    depth: f32,
}

impl Sample {
    fn at(seed: u64, q: P) -> Option<Self> {
        let h = inlet::stage(seed, q)?;
        let bed = region::height(seed, q.x, q.z).max(SEA);
        Some(Self {
            q,
            h,
            depth: h - bed,
            v: inlet::flow(seed, q).unwrap_or(p(0., 0.)),
        })
    }

    fn intersect(self, rhs: Self) -> Self {
        // Always divide from the wet end, so adjacent triangles round
        // to the same millimetre irrespective of their winding.
        let (wet, dry) = if self.depth > 0. {
            (self, rhs)
        } else {
            (rhs, self)
        };
        let t = wet.depth / (wet.depth - dry.depth);
        Self {
            q: wet.q + (dry.q - wet.q) * t,
            h: wet.h + (dry.h - wet.h) * t,
            depth: 0.,
            v: wet.v * (1. - t),
        }
    }

    fn pack(self) -> [i16; 6] {
        assert!(
            self.v.x.abs() < 4.,
            "discharge exceeds packed flow channel at {:?}",
            self.q
        );
        [
            self.q.x * super::format::RIVER_XZ,
            self.h * 256.,
            self.q.z * super::format::RIVER_XZ,
            self.v.x * 1000.,
            self.v.z * 1000.,
            self.depth * 1000.,
        ]
        .map(super::short)
    }
}

#[derive(Default)]
struct Cut {
    vertices: Vec<[i16; 6]>,
    indices: Vec<u32>,
    shared: BTreeMap<[i16; 3], u32>,
}

impl Cut {
    fn vertex(&mut self, sample: Sample) -> u32 {
        let values = sample.pack();
        let [x, y, z, ..] = values;
        *self.shared.entry([x, y, z]).or_insert_with(|| {
            let i = self.vertices.len() as u32;
            self.vertices.push(values);
            i
        })
    }

    fn triangle(&mut self, [a, b, c]: [Option<Sample>; 3]) {
        let (Some(a), Some(b), Some(c)) = (a, b, c) else {
            return;
        };
        let mut clipped = [0u32; 4];
        let mut n = 0;
        for (s, t) in [(a, b), (b, c), (c, a)] {
            if s.depth > 0. {
                clipped[n] = self.vertex(s);
                n += 1;
            }
            if (s.depth > 0.) != (t.depth > 0.) {
                clipped[n] = self.vertex(s.intersect(t));
                n += 1;
            }
        }
        for i in 2..n {
            let ids = [clipped[0], clipped[i - 1], clipped[i]];
            let [[ax, az], [bx, bz], [cx, cz]] = ids.map(|id| {
                let [x, _, z, ..] = self.vertices[id as usize];
                [i64::from(x), i64::from(z)]
            });
            // Reject slivers that collapse or reverse after quantization.
            if (bx - ax) * (cz - az) > (bz - az) * (cx - ax) {
                self.indices.extend(ids);
            }
        }
    }
}

/// Approximate the fraction of the diffuse sky lost to banks and eaves.
/// For a horizontal receiver this is the mean squared sine of the horizon
/// angle. Account for the deck separately since it admits light underneath.
fn shelter(q: P, stage: f32, blocker: impl Fn(P) -> f32) -> f32 {
    let d = std::f32::consts::FRAC_1_SQRT_2;
    let mut sum = 0.;
    for axis in [p(1., 0.), p(d, d), p(0., 1.), p(-d, d)] {
        for side in [1., -1.] {
            let mut horizon = 0.0_f32;
            for reach in [0.75, 1.5, 3., 6., 12.] {
                let at = q + axis * (side * reach);
                horizon = horizon.max((blocker(at) - stage) / reach);
            }
            let slope2 = horizon * horizon;
            sum += slope2 / (1. + slope2);
        }
    }
    sum * 0.125
}

pub(super) const BUBBLE_SECONDS: f32 = 18.;
pub(super) const SPREAD_MPS: f32 = 0.095;

/// The disturbed reach starts where paddles enter and decays downstream of
/// their lift point. Carry bubbles with the surveyed current. Their spread
/// grows with travel time. The individual curls follow the live wheel pose.
fn wake(drive: Drive, q: P, depth: f32) -> f32 {
    let speed = drive.flow.len();
    if speed < 0.001 || depth <= 0. || drive.radians_per_second == 0. {
        return 0.;
    }
    let offset = q - drive.center;
    let axis = drive.flow.unit();
    let along = offset.dot(axis);
    let inlet = -drive.radius * drive.entry.sin() * axis.z.abs();
    let lift = drive.radius * drive.exit.sin() * axis.z.abs();
    if along <= inlet - 0.25 {
        return 0.;
    }
    let seconds = (along - lift).max(0.) / speed;
    let sideways = (offset.x * axis.z - offset.z * axis.x).abs();
    let spread = drive.half_span * axis.z.abs() + SPREAD_MPS * seconds;
    let fringe = ((spread + 0.35 - sideways) / 0.55).clamp(0., 1.);
    let submerged = (depth / 0.22).min(1.) * ((along - inlet + 0.25) / 0.5).min(1.);
    let slip = (speed - drive.radius * drive.radians_per_second.abs()).abs();
    let churn = ((speed + slip) / 0.2).min(1.);
    let remaining = (1. - seconds / BUBBLE_SECONDS).max(0.);
    fringe * submerged * churn * remaining * remaining
}

fn exposure(seed: u64, vertices: Vec<[i16; 6]>) -> Vec<River> {
    let drive = current::drive(seed);
    let bridge = town::bridge(seed);
    let buildings = town::plots(seed);
    let blocker = |at: P| {
        let earth = region::height(seed, at.x, at.z);
        if !town::inside(seed, at) {
            return earth;
        }
        buildings
            .iter()
            .filter(|b| b.contains(at, 0.))
            .fold(earth, |h, b| h.max(b.top))
    };
    vertices
        .into_iter()
        .map(|survey| {
            let [x, y, z, _, _, mm] = survey;
            let q = p(x as f32 / RIVER_XZ, z as f32 / RIVER_XZ);
            let stage = y as f32 / 256.;
            let horizon = shelter(q, stage, blocker);
            let delta = q - bridge.center;
            let outside = (delta.x.abs() - bridge.half.x).max(delta.z.abs() - bridge.half.z);
            let deck = (0.5 - outside / (bridge.top - stage).max(0.6)).clamp(0., 1.);
            River {
                survey,
                shelter: super::byte(horizon + (1. - horizon) * 0.86 * deck),
                wake: super::byte(wake(drive, q, mm as f32 / 1000.)),
            }
        })
        .collect()
}

pub(super) fn build(seed: u64) -> (Vec<River>, Vec<u32>) {
    let mut cut = Cut::default();
    let step = inlet::STEP;
    let width = ((inlet::EAST - inlet::WEST) / step) as usize;
    let rows = ((inlet::NORTH - inlet::SOUTH) / step) as usize;
    let point = |x: usize, z: usize| {
        p(
            inlet::WEST + x as f32 * step,
            inlet::SOUTH + z as f32 * step,
        )
    };
    let survey: Vec<_> = (0..(width + 1) * (rows + 1))
        .map(|i| inlet::stage(seed, point(i % (width + 1), i / (width + 1))).is_some())
        .collect();
    for z in 0..rows {
        for x in 0..width {
            let i = x + z * (width + 1);
            if !(survey[i] && survey[i + width + 2] && (survey[i + 1] || survey[i + width + 1])) {
                continue;
            }
            let q = point(x, z);
            let n = if town::inside(seed, q + p(0.5, 0.5) * step) {
                4
            } else {
                1
            };
            let size = step / n as f32;
            for dz in 0..n {
                for dx in 0..n {
                    let here = q + p(dx as f32, dz as f32) * size;
                    let sample = |u, v| Sample::at(seed, here + p(u, v) * size);
                    let sw = sample(0., 0.);
                    let ne = sample(1., 1.);
                    cut.triangle([sw, sample(1., 0.), ne]);
                    cut.triangle([sw, ne, sample(0., 1.)]);
                }
            }
        }
    }
    assert!(!cut.indices.is_empty(), "world {seed} has a dry mill");
    (exposure(seed, cut.vertices), cut.indices)
}

#[test]
fn unobstructed_sky_falls_by_half_behind_a_full_45_degree_horizon() {
    let here = p(18., -4.);
    assert_eq!(shelter(here, 1., |_| 1.), 0.);
    assert!((shelter(here, 1., |at| 1. + at.dist(here)) - 0.5).abs() < 0.0001);
}

#[test]
fn aeration_is_carried_from_the_operating_wheel() {
    for &seed in wire::worlds::installed() {
        let d = current::drive(seed);
        let forward = d.flow.unit();
        let q = d.center + forward * (d.radius * d.exit.sin() * forward.z.abs());
        let lifted = wake(d, q, 0.8);
        let travelled = wake(d, q + d.flow * 5., 0.8);
        assert!(lifted > travelled && travelled > 0., "world {seed}");
        assert_eq!(wake(d, q, 0.), 0.);
        assert_eq!(wake(d, q + d.flow * 20., 0.8), 0.);
        assert_eq!(wake(d, d.center - forward * (d.radius + 1.), 0.8), 0.);
        assert_eq!(
            wake(
                Drive {
                    radians_per_second: 0.,
                    ..d
                },
                q,
                0.8
            ),
            0.
        );
    }
}

#[test]
fn reversed_edges_join_and_subpixel_wedges_disappear() {
    let a = Sample {
        q: p(0., 0.),
        h: 2.,
        v: p(0.3, -0.8),
        depth: 0.1,
    };
    let b = Sample {
        q: p(1., 0.),
        h: 1.9,
        depth: -0.5,
        ..a
    };
    let c = Sample { q: p(0., 1.), ..a };
    assert_eq!(a.intersect(b).pack(), b.intersect(a).pack());
    let mut cut = Cut::default();
    cut.triangle([a, b, c].map(Some));
    assert_eq!(cut.indices.len(), 6);
    let mut cut = Cut::default();
    cut.triangle(
        [
            Sample {
                depth: 0.000001,
                ..a
            },
            b,
            Sample { depth: -1., ..c },
        ]
        .map(Some),
    );
    assert!(cut.indices.is_empty());
}
