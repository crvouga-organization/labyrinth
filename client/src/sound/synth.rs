use super::{MAX, Pcm, RATE, Stereo};
use std::f32::consts::{PI, TAU};

const DT: f32 = 1. / RATE as f32;

// Slew spatial gains across packet boundaries, including on occlusion changes.
#[derive(Default)]
pub(super) struct Pan {
    pub target: Stereo,
    current: Stereo,
}

impl Pan {
    fn mix(&mut self, out: &mut Stereo, mono: f32) {
        if self.target.0 == 0. && self.current.0 < 0.00001 {
            self.current = Stereo::default();
            return;
        }
        self.current.0 += (self.target.0 - self.current.0) * 0.0015;
        self.current.1 += (self.target.1 - self.current.1) * 0.0015;
        out.0 += self.current.0 * mono;
        out.1 += self.current.1 * mono;
    }
}

#[derive(Default)]
pub(super) struct Hit {
    pub pan: Pan,
    sample: u32,
}

impl Hit {
    pub fn strike(&mut self) {
        self.sample = 1;
        self.pan.current = Stereo::default();
    }

    pub fn active(&self) -> bool {
        self.sample != 0
    }

    fn play(&mut self, out: &mut Stereo, duration: f32, wave: impl FnOnce(f32) -> f32) {
        if self.active() {
            let t = self.sample as f32 * DT;
            self.pan.mix(out, wave(t));
            self.sample = if t < duration { self.sample + 1 } else { 0 };
        }
    }
}

#[derive(Default)]
pub(super) struct Step {
    pub hit: Hit,
    pub left: bool,
    pub stone: bool,
}

#[derive(Default)]
struct Noise {
    bass: f32,
    low: f32,
    high: f32,
}

impl Noise {
    fn filter(&mut self, input: f32) -> (f32, f32) {
        self.high += (input - self.high) * 0.32;
        self.low += (self.high - self.low) * 0.036;
        self.bass += (self.low - self.bass) * 0.006;
        (self.low - self.bass, self.high - self.low)
    }
}

#[derive(Default)]
pub(super) struct Synth {
    pub wind: Pan,
    pub water: Pan,
    pub birds: [Pan; 2],
    pub timber: Pan,
    pub rope: Pan,
    pub pitch: f32,
    pub bell: Hit,
    pub knock: Hit,
    pub latch: Hit,
    pub bleat: Hit,
    pub crunch: Hit,
    pub growl: Hit,
    pub steps: [Step; MAX],
    noise: [Noise; 2],
    seed: u32,
    samples: u64,
    phase: f32,
    drop_age: f32,
    drop_pitch: f32,
    song: f32,
    singer: usize,
    tune: f32,
}

fn wave(cycles: f32) -> f32 {
    (TAU * cycles).sin()
}

fn copper(t: f32, noise: f32) -> f32 {
    (0.27 * wave(147. * t) + 0.48 * noise) * (-53. * t).exp()
        + (0.091 * wave(571. * t) + 0.043 * wave(1364. * t)) * (-18. * t).exp()
}

impl Synth {
    pub fn new(seed: u64) -> Self {
        Self {
            seed: wire::stream(seed, 937) as u32,
            song: -0.7,
            tune: 1.,
            ..Self::default()
        }
    }

    fn random(&mut self) -> f32 {
        self.seed = self
            .seed
            .wrapping_mul(1_664_525)
            .wrapping_add(1_013_904_223);
        self.seed as i32 as f32 / 2_147_483_648.
    }

    // Short, rising resonances in the wake between paddles.
    fn droplet(&mut self) -> f32 {
        self.drop_age += DT;
        if self.drop_age > 0.11 {
            self.drop_age = -0.14 - self.random() * 0.13;
            self.drop_pitch = 880. + self.random() * 480.;
        }
        let t = self.drop_age;
        if t < 0. {
            return 0.;
        }
        let ring = wave(self.drop_pitch * t * (1. + 2.8 * t));
        0.044 * ring * ((-46. * t).exp() - (-720. * t).exp())
    }

    // Two trees trade short phrases with different rests and pitch contours.
    fn birdsong(&mut self, out: &mut Stereo) {
        self.song += DT;
        if self.song > 0.69 {
            self.singer ^= 1;
            self.song = -4.8 - self.random() * 2.3;
            self.tune = 0.95 + 0.12 * self.random();
        }
        if self.song >= 0. {
            let note = (self.song / 0.23).floor();
            let t = self.song - 0.23 * note;
            if t < 0.15 {
                let base = 2080. + 240. * note - 370. * self.singer as f32;
                let trill = wave(self.tune * t * (base + t * (6500. - 42000. * t)));
                self.birds[self.singer].mix(out, 0.038 * trill * (PI * t / 0.15).sin().powi(2));
            }
        }
    }

    fn sample(&mut self) -> Stereo {
        let a = self.random();
        let b = self.random();
        let (wind, grit) = self.noise[0].filter(a);
        let (eddy, foam) = self.noise[1].filter(b);
        let time = self.samples as f32 * DT;
        self.samples += 1;
        let mut out = Stereo::default();
        // Follow the weather vane and the eighteen paddles of the mill wheel.
        let gust = 0.128 + 0.045 * (0.65 * time).sin() + 0.018 * (1.11 * time).sin();
        self.wind.mix(&mut out, gust * (wind + 0.075 * grit));
        let width = self.wind.current.0 * gust * eddy * 0.55;
        out.0 += width;
        out.1 -= width;
        let paddle = (0.26 * 18. * time).sin();
        let drop = self.droplet();
        self.water.mix(
            &mut out,
            (0.23 + 0.052 * paddle) * eddy + (0.078 + 0.03 * paddle) * foam + drop,
        );
        self.birdsong(&mut out);

        // A flexing beam with a slower, rough pulley rasp at the plate.
        let strain = wave(3.7 * time);
        self.phase = (self.phase + (self.pitch + 2.6 * strain + 5. * wind) * DT).fract();
        let x = self.phase;
        let groan = 0.064 * wave(x) + 0.032 * wave(2. * x) + 0.013 * wave(5. * x);
        self.timber
            .mix(&mut out, (groan + 0.14 * wind) * (0.82 + 0.18 * strain));
        self.rope.mix(
            &mut out,
            (0.037 * wave(4. * x) + 0.11 * grit) * (0.55 + 0.45 * strain),
        );
        self.knock.play(&mut out, 0.45, |t| copper(t, foam));
        self.latch
            .play(&mut out, 0.35, |t| 0.63 * copper(t * 1.43, grit));
        self.bell.play(&mut out, 6., |t| {
            // Slightly split hum and inharmonic upper partials decay independently.
            0.058 * (wave(196. * t) + wave(196.74 * t)) * (-0.91 * t).exp()
                + (0.104 * wave(392. * t) + 0.061 * wave(469. * t)) * (-1.7 * t).exp()
                + (0.049 * wave(786. * t) + 0.039 * wave(1106. * t)) * (-3.9 * t).exp()
        });
        self.bleat.play(&mut out, 0.66, |t| {
            let x = t * (306. - 60. * t) + 0.32 * wave(t * 9.);
            let throat = 0.046 * wave(x) + 0.055 * wave(2. * x) + 0.028 * wave(3. * x);
            throat * (PI * t / 0.66).sin() * (0.8 + 0.2 * wave(t * 9.))
        });
        self.crunch.play(&mut out, 0.32, |t| {
            grit * 0.36 * ((-34. * t).exp() + (-45. * (t - 0.14).abs()).exp())
        });
        self.growl.play(&mut out, 1.1, |t| {
            let x = 85. * t - 17. * t * t + 0.06 * wave(31. * t);
            (0.068 * wave(x) + 0.046 * wave(x * 2.) + 0.31 * eddy) * (PI * t / 1.1).sin()
        });
        for step in &mut self.steps {
            step.hit.play(&mut out, 0.24, |t| {
                let heel = if step.stone { 157. } else { 102. } + if step.left { 6. } else { 0. };
                let scuff = if step.stone { 0.11 } else { 0.21 };
                (0.121 * wave(t * (heel - t * 215.)) + 0.47 * wind) * (-36. * t).exp()
                    + scuff * grit * (-37. * (t - 0.045).abs()).exp()
            });
        }
        out
    }

    pub fn render(&mut self) -> Pcm {
        let mut pcm = [0; super::FRAMES * 4];
        for frame in pcm.as_chunks_mut::<4>().0 {
            let Stereo(l, r) = self.sample();
            let encode = |x: f32| ((x * 32767.).round() as i16).to_le_bytes();
            frame[..2].copy_from_slice(&encode(l));
            frame[2..].copy_from_slice(&encode(r));
        }
        pcm
    }
}
