use super::{RATE, Stereo};
use Part::*;
use std::{f32::consts::TAU, sync::OnceLock};

#[derive(Clone, Copy)]
pub(super) enum Part {
    Flute,
    Reed,
    Bow,
    Horn,
    Harp,
    Celesta,
    Viol,
    Choir,
    Harmonic,
    Drum,
    Gong,
    Wire,
}

// A steady core and a second, independently tuned spectrum. The latter
// blooms under the bow, but dies away rapidly on a plucked string.
const SIZE: usize = 1024;
const SHIFT: u32 = u32::BITS - SIZE.ilog2();
type Table = [[f32; 2]; SIZE];

impl Part {
    fn table(self) -> &'static Table {
        static BANK: [OnceLock<Table>; 12] = [const { OnceLock::new() }; 12];
        BANK[self as usize].get_or_init(|| {
            let (core, colour): (&[f32], &[f32]) = match self {
                Flute => (&[1., 0.17, 0.07], &[0., 0.18, 0.10, 0.05, 0.02]),
                Reed => (
                    &[0.88, 0.08, 0.34],
                    &[0., 0.13, 0.11, 0.04, 0.21, 0.06, 0.08],
                ),
                Bow => (
                    &[0.64, 0.32, 0.15, 0.12],
                    &[0.36, 0.23, 0.19, 0.08, 0.12, 0.05, 0.08, 0.04, 0.03],
                ),
                Horn => (&[0.88, 0.47, 0.18], &[0., 0.21, 0.24, 0.19, 0.12, 0.04]),
                Harp => (
                    &[1., 0.34, 0.11],
                    &[0., 0.30, 0.28, 0.11, 0.02, 0.09, 0.05, 0.02],
                ),
                Celesta => (&[1., 0.07, 0.03], &[0.38, 0.12, 0.04]),
                // The low strings have a dark core. Two slightly out-of-tune
                // sets of upper partials rub as the bow digs into the string.
                Viol => (
                    &[0.62, 0.36, 0.19, 0.07, 0.14, 0.10, 0.03, 0.04],
                    &[
                        0.28, 0.24, 0.2, 0.04, 0.16, 0.19, 0.08, 0.02, 0.07, 0.1, 0.06,
                    ],
                ),
                Choir => (
                    &[0.62, 0.22, 0.05, 0.02],
                    &[0.28, 0.21, 0.38, 0.23, 0.04, 0.02, 0.01, 0.1, 0.07],
                ),
                Harmonic => (&[0.66, 0.06, 0.02], &[0.34, 0.05, 0.12, 0.04, 0.02]),
                Drum => (&[0.96, 0.27, 0.12], &[0.62, 0.3, 0.06]),
                Gong => (
                    &[0.8, 0.13, 0.24, 0., 0.09],
                    &[0.48, 0.24, 0.31, 0.11, 0.15, 0., 0.07],
                ),
                Wire => (
                    &[0.63, 0.4, 0.01, 0.16, 0.12, 0.07, 0.04],
                    &[0.48, 0.34, 0.2, 0.18, 0.09, 0.07],
                ),
            };
            std::array::from_fn(|i| {
                let x = TAU * i as f32 / SIZE as f32;
                [core, colour].map(|partials| {
                    partials
                        .iter()
                        .enumerate()
                        .map(|(h, a)| {
                            let n = (h + 1) as f32;
                            a * (x * n + 0.17 * n * n).sin()
                        })
                        .sum()
                })
            })
        })
    }
}

pub(super) struct Note {
    part: Part,
    table: &'static Table,
    hz: f32,
    length: f32,
    release_at: f32,
    age: i32,
    pan: Stereo,
    phase: [u32; 2],
    gain: f32,
    colour: f32,
    variation: f32,
    noise: u32,
    air: f32,
}

impl Note {
    pub fn new(part: Part, key: u8, seconds: f32, pan: Stereo, delay: f32, variation: f32) -> Self {
        Self {
            part,
            table: part.table(),
            hz: 440. * ((key as f32 - 69.) / 12.).exp2() * (1. + 0.0012 * variation),
            length: seconds,
            release_at: seconds,
            age: -(delay * RATE as f32) as i32,
            pan,
            phase: [0; 2],
            gain: 0.,
            colour: 0.,
            variation,
            noise: variation.to_bits() ^ u32::from(key),
            air: 0.,
        }
    }

    pub fn release(&mut self) {
        // Keep the original bow and breath curves under the release.
        // Shortening them at a crossing snaps a half-finished swell shut.
        self.release_at = self.release_at.min(self.age.max(0) as f32 / RATE as f32);
    }

    // Control rate for the hands and breath, audio rate for the two
    // oscillators. Glide between control points even across block edges.
    pub fn play(&mut self, mut out: &mut [Stereo]) -> bool {
        if self.age < 0 {
            let skip = out.len().min((-self.age) as usize);
            self.age += skip as i32;
            out = &mut out[skip..];
        }
        let (attack, tail, split, breath) = match self.part {
            Flute => (0.032, 0.076, 1.001, 0.087),
            Reed => (0.022, 0.067, 1.0004, 0.035),
            Bow => (0.088, 0.21, 1.0035, 0.067),
            Horn => (0.063, 0.15, 0.9992, 0.018),
            Harp => (0.004, 0.18, 1.0019, 0.014),
            Celesta => (0.003, 0.32, 2.758, 0.),
            Viol => (0.72, 1.32, 0.992, 0.059),
            Choir => (0.54, 1.48, 1.004, 0.079),
            Harmonic => (0.85, 1.8, 0.997, 0.144),
            Drum => (0.014, 0.55, 1.581, 0.046),
            Wire => (0.008, 0.78, 2.033, 0.051),
            Gong => (0.09, 1.25, 1.427, 0.014),
        };
        for group in out.chunks_mut(64) {
            self.age += group.len() as i32;
            let t = self.age as f32 / RATE as f32;
            let fade = (1. - (t - self.release_at).max(0.) / tail).max(0.);
            let env = (t / attack).min(1.) * fade * fade;
            let (level, colour, bend) = match self.part {
                Harp => ((-3.6 * t).exp(), (-12. * t).exp(), 0.004 * (-45. * t).exp()),
                Celesta => ((-2.2 * t).exp(), (-5. * t).exp(), 0.),
                Drum => ((-3.4 * t).exp(), (-7. * t).exp(), 0.64 * (-26. * t).exp()),
                Gong => (
                    (-0.84 * t).exp(),
                    (-1.2 * t).exp(),
                    -0.048 * (-7. * t).exp(),
                ),
                Wire => (
                    (-1.75 * t).exp(),
                    (-3.4 * t).exp(),
                    0.016 * (-23. * t).exp() - 0.014 * t.min(1.),
                ),
                Viol | Choir | Harmonic => {
                    let arc = (0.5 * TAU * (t / self.length.max(0.1)).min(1.)).sin();
                    let drift = (t * (3.3 + self.variation) + self.variation).sin();
                    let vibrato = (t * 27. + 2.4 * drift + self.variation).sin();
                    let breath = 0.43 + 0.44 * arc + 0.10 * drift + 0.03 * vibrato;
                    let bend = 0.0028 * drift + 0.0018 * vibrato - 0.026 * (-6. * t).exp();
                    let colour = match self.part {
                        Viol => breath * (0.87 + 0.21 * (t * 34. + 2. * drift).sin()),
                        Choir => breath * breath * (0.86 + 0.24 * drift),
                        _ => breath * (0.8 + 0.17 * vibrato),
                    };
                    (breath, colour, bend)
                }
                _ => {
                    let shimmer = (t * (32. + self.variation * 3.) + self.variation).sin();
                    let swell = (t / self.length.max(0.1)).min(1.);
                    let pressure = 0.78 + 0.22 * (3.8 * swell).sin() + 0.032 * shimmer;
                    let bend = 0.0033 * shimmer * (3. * t).min(1.) - 0.008 * (-32. * t).exp();
                    (pressure, pressure * pressure, bend)
                }
            };
            let speed = self.hz * (1. + bend) * (4_294_967_296. / RATE as f32);
            let a = speed as u32;
            let b = (speed * split) as u32;
            let gain_step = (env * level - self.gain) / group.len() as f32;
            let colour_step = (colour - self.colour) / group.len() as f32;
            for sample in group {
                self.phase[0] = self.phase[0].wrapping_add(a);
                self.phase[1] = self.phase[1].wrapping_add(b);
                self.gain += gain_step;
                self.colour += colour_step;
                let core = self.table[(self.phase[0] >> SHIFT) as usize][0];
                let edge = self.table[(self.phase[1] >> SHIFT) as usize][1];
                self.noise = self
                    .noise
                    .wrapping_mul(1_664_525)
                    .wrapping_add(1_013_904_223);
                let noise = self.noise as i32 as f32 / 2_147_483_648.;
                self.air += 0.27 * (noise - self.air);
                let x = (core + edge * self.colour + breath * self.air) * self.gain;
                sample.0 += x * self.pan.0;
                sample.1 += x * self.pan.1;
            }
            if fade == 0. {
                return false;
            }
        }
        true
    }
}

// Four reflections return through a lossless scattering matrix. Shorter
// high-frequency decay keeps busy harp passages from building up hiss.
pub(super) struct Room {
    taps: Vec<[f32; 4]>,
    head: usize,
    low: [f32; 4],
    depth: f32,
}

impl Default for Room {
    fn default() -> Self {
        Self {
            taps: vec![[0.; 4]; 4096],
            head: 0,
            low: [0.; 4],
            depth: 0.,
        }
    }
}

impl Room {
    pub fn reflect(&mut self, sound: &mut Stereo, shadow: f32) {
        // The overhang reaches out into the field. Lengthen the decay
        // without moving the taps (and bending the notes already in flight).
        self.depth += 0.0001 * (shadow - self.depth);
        let feedback = 0.35 + 0.095 * self.depth;
        let wet = 0.17 + 0.086 * self.depth;
        let lengths = [1753, 2141, 2671, 3109];
        for (i, delay) in lengths.into_iter().enumerate() {
            let v = self.taps[(self.head + 4096 - delay) & 4095][i];
            self.low[i] += (v - self.low[i]) * 0.38;
        }
        let [a, b, c, d] = self.low;
        self.taps[self.head] = [
            sound.0 + feedback * (a + b + c + d),
            sound.1 + feedback * (a - b + c - d),
            sound.1 + feedback * (a + b - c - d),
            sound.0 + feedback * (a - b - c + d),
        ];
        self.head = (self.head + 1) & 4095;
        sound.0 += wet * (a - c);
        sound.1 += wet * (b - d);
    }
}
