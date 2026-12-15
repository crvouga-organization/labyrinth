use super::{MAX, Pcm, RATE, Stereo, Surface};
use std::f32::consts::{PI, TAU};

const DT: f32 = 1. / RATE as f32;

// Slew spatial gains across packet boundaries, including on occlusion changes.
#[derive(Default)]
pub(super) struct Pan {
    pub target: Stereo,
    current: Stereo,
}

impl Pan {
    pub(super) fn audible(&self) -> bool {
        self.target.0 + self.target.1 > 0. || self.current.0.max(self.current.1) >= 0.00001
    }

    pub(super) fn mix(&mut self, out: &mut Stereo, mono: f32) {
        self.stereo(out, Stereo(mono, mono));
    }

    pub(super) fn stereo(&mut self, out: &mut Stereo, signal: Stereo) {
        if !self.audible() {
            self.current = Stereo::default();
            return;
        }
        self.current.0 += (self.target.0 - self.current.0) * 0.0015;
        self.current.1 += (self.target.1 - self.current.1) * 0.0015;
        out.0 += self.current.0 * signal.0;
        out.1 += self.current.1 * signal.1;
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

    /// Only an audible source can make space in the local accompaniment.
    pub(super) fn presence(&self) -> f32 {
        self.presence_after(0.)
    }

    pub(super) fn presence_after(&self, delay: f32) -> f32 {
        if !self.active() || self.sample as f32 * DT < delay {
            return 0.;
        }
        let Stereo(l, r) = self.pan.target;
        ((l * l + r * r) * 0.5).sqrt().min(1.)
    }

    pub(super) fn play(&mut self, out: &mut Stereo, duration: f32, wave: impl FnOnce(f32) -> f32) {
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
    pub surface: Surface,
    pub wet: super::wet::Contact,
    pub variation: f32,
}

// Ground is shared by nearby people. The shoe and carried load colour a
// footfall, while stone, boards, grass and soil keep their own response.
pub(super) fn sole(surface: Surface, t: f32, variation: f32, low: f32, grit: f32) -> f32 {
    let toe = (t - 0.068 - 0.013 * variation).abs();
    let sole = (0.11 * wave(t * (132. - 295. * t)) + 0.32 * low) * (-42. * t).exp();
    let roll = (-62. * toe).exp();
    match surface {
        Surface::Stone => {
            let click = 0.061 * wave(352. * t) + 0.029 * wave(817. * t) + 0.086 * grit;
            sole + click * ((-70. * t).exp() + 0.53 * roll)
                + 0.033 * wave(193. * t) * (-23. * (t - 0.084).abs()).exp()
        }
        Surface::Planks => sole + board(t, grit) * 0.73,
        Surface::Grass => 0.56 * sole + 0.046 * grit * (-19. * (t - 0.09).abs()).exp(),
        Surface::Earth => {
            let grains = 0.52 + 0.21 * wave(49. * t) + 0.19 * wave(83. * t);
            sole + 0.093 * grit * grains * ((-37. * t).exp() + 0.68 * roll)
        }
    }
}

impl Step {
    fn play(&mut self, out: &mut Stereo, low: f32, grit: f32, foam: f32) {
        self.hit.play(out, 0.27, |t| {
            // A heel strike followed by a lighter toe roll. Left and right
            // shoes have different resonances and the sole flexes each time.
            let t = t * (1. + 0.082 * self.variation + if self.left { 0.035 } else { 0. });
            let sound = sole(self.surface, t, self.variation, low, grit);
            self.wet.color(sound, t, self.variation, low, foam) * (0.83 + 0.12 * self.variation)
        });
    }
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
    pub inlet: super::inlet::Inlet,
    pub trade: super::market::Counter,
    pub music: super::music::Score,
    pub wind: Pan,
    pub air: super::air::Air,
    pub water: Pan,
    pub stone: Hit,
    pub doors: super::doors::Doors,
    pub works: super::mechanisms::Works,
    pub detune: f32,
    pub sheep: super::stock::Voices,
    pub birds: [super::birds::Voice; wire::BIRDS],
    pub timber: Pan,
    pub rope: Pan,
    pub pitch: f32,
    pub bell: Hit,
    pub knock: Hit,
    pub latch: Hit,
    pub plate: Hit,
    pub pawl: Hit,
    pub fruit: Hit,
    pub pickup: bool,
    pub bleat: Hit,
    pub crunch: Hit,
    pub hooves: Hit,
    pub growl: Hit,
    pub steps: [Step; MAX],
    pub reflection: super::rib::Reflection,
    pub residents: [super::residents::Foley; wire::RESIDENTS],
    noise: [Noise; 2],
    seed: u32,
    samples: u64,
    phase: f32,
    paddle: f32,
    release: f32,
    period: f32,
    flex: f32,
    stroke: f32,
}

pub(super) fn wave(cycles: f32) -> f32 {
    (TAU * cycles).sin()
}

// Different sized bubbles rise to different pitches. Keep an independent
// clock for each stream so adding a second source leaves the first unchanged.
pub(super) fn droplets(time: f32, rate: f32, base: f32) -> f32 {
    let n = time * rate;
    let radius = (wire::stream(n as u64, rate as u64) >> 40) as f32 / 16777216.;
    let age = (n.fract() - 0.32 * radius).max(0.);
    let pitch = base * (0.57 + radius + 0.19 * age);
    wave(age * pitch / rate) * (-6. * age).exp() * (1. - age)
}

fn copper(t: f32, noise: f32) -> f32 {
    (0.27 * wave(147. * t) + 0.48 * noise) * (-53. * t).exp()
        + (0.091 * wave(571. * t) + 0.043 * wave(1364. * t)) * (-18. * t).exp()
}

fn board(t: f32, noise: f32) -> f32 {
    (0.13 * wave(172. * t) + 0.067 * wave(429. * t)) * (-26. * t).exp()
        + (0.092 * wave(732. * t) + 0.31 * noise) * (-67. * t).exp()
}

#[cfg(test)]
#[test]
fn arriving_mid_turn_keeps_both_water_crossings_in_sync() {
    for &seed in wire::worlds::installed() {
        let mut s = Synth::default();
        let drive = wire::port::current::drive(seed);
        // A slower reach can take over ten seconds between two paddles.
        // Watch two complete spacings starting partway through a turn.
        let speed = drive.radians_per_second.abs();
        assert!(speed >= 0.001, "stationary wheel at reach {seed}");
        let period = drive.pitch() / speed;
        let ticks = (2. * period * wire::HZ as f32).ceil() as u64;
        let mut last = [0.; 2];
        let mut hits = [0; 2];
        s.water.target = Stereo::pan(1., 0.);
        for tick in 103..=103 + ticks {
            let t = tick as f32 / wire::HZ as f32;
            s.wheel(seed, tick);
            assert_eq!(s.period, period);
            assert!((s.paddle / s.period - drive.phase(t)).abs() < 1e-6);
            assert!((s.release / s.period - drive.lift_phase(t)).abs() < 1e-6);
            for (i, age) in [s.paddle, s.release].into_iter().enumerate() {
                if age < last[i] {
                    hits[i] += 1;
                }
                last[i] = age;
            }
        }
        assert!(
            hits[0] >= 2 && hits[1] >= 2,
            "missed water crossings at reach {seed}: {hits:?}"
        );
    }
}

impl Synth {
    pub fn new(seed: u64) -> Self {
        Self {
            seed: wire::stream(seed, 937) as u32,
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

    // The wheel already turns before we come within earshot. Anchor both
    // water crossings to the very same blades and time as the visible mill.
    pub(super) fn wheel(&mut self, seed: u64, tick: u64) {
        if !self.water.audible() {
            return;
        }
        let drive = wire::port::current::drive(seed);
        let speed = drive.radians_per_second.abs();
        if speed < 0.001 {
            self.water.target = Stereo::default();
            return;
        }
        let t = tick as f32 / wire::HZ as f32;
        self.period = drive.pitch() / speed;
        self.paddle = drive.phase(t) * self.period;
        self.release = drive.lift_phase(t) * self.period;
        self.flex = 0.75 + 0.25 * drive.angle(t).sin();
        // Vertical entry speed, in metres per second. The shallow dip of
        // a slowly turning wheel should not sound like an axe on a plank.
        let entry = drive.radius * speed * drive.entry.sin();
        self.stroke = (entry / 0.40).sqrt().min(1.1);
    }

    fn wheel_sample(&mut self, out: &mut Stereo, time: f32, eddy: f32, foam: f32) {
        if !self.water.audible() {
            return;
        }
        let paddle = self.paddle;
        let release = self.release;
        self.paddle += DT;
        self.release += DT;
        if self.paddle >= self.period {
            self.paddle -= self.period;
        }
        if self.release >= self.period {
            self.release -= self.period;
        }
        // Taper the resonating timber before the next float strikes.
        let tail = |age: f32| ((self.period - age) * 66.).clamp(0., 1.);
        let impact = (0.36 * eddy + 0.066 * foam + 0.071 * wave(92. * paddle))
            * (-9. * paddle).exp()
            * (65. * paddle).min(1.);
        let flex = wave(172. * paddle + 0.23 * wave(17. * paddle));
        let frame = (0.061 * flex + 0.033 * wave(355. * paddle))
            * (-6. * (paddle - 0.22).abs()).exp()
            * self.flex
            * (64. * paddle).min(1.);
        let joint = (paddle - 0.13).max(0.);
        let timber = 0.46 * board(joint * 0.74, foam) * (joint * 158.).min(1.);
        let spill = (0.13 * eddy + 0.062 * foam + 0.10 * droplets(time, 17., 535.))
            * (-5. * release).exp()
            * (55. * release).min(1.);
        self.water.mix(
            out,
            0.18 * eddy
                + 0.051 * foam
                + 0.031 * droplets(time, 4., 880.)
                + self.stroke * tail(paddle) * (1.42 * impact + 1.31 * frame + 1.20 * timber)
                + self.stroke * tail(release) * 1.65 * spill,
        );
    }

    fn sample(&mut self) -> Stereo {
        let a = self.random();
        let b = self.random();
        let (wind, grit) = self.noise[0].filter(a);
        let (eddy, foam) = self.noise[1].filter(b);
        let time = self.samples as f32 * DT;
        self.samples += 1;
        let mut out = Stereo::default();
        // Follow the weather vane and the current driving the mill wheel.
        let gust = 0.128 + 0.045 * (0.65 * time).sin() + 0.018 * (1.11 * time).sin();
        self.wind.mix(&mut out, gust * (wind + 0.075 * grit));
        let width = self.wind.current.0 * gust * eddy * 0.55;
        out.0 += width;
        out.1 -= width;
        self.air.play(&mut out, [a, b], eddy, grit, foam);
        self.wheel_sample(&mut out, time, eddy, foam);
        self.sheep.play(&mut out, foam);
        for (id, bird) in self.birds.iter_mut().enumerate() {
            bird.play(&mut out, id, wind, foam);
        }
        self.doors.play(&mut out, eddy, grit);
        self.works.play(&mut out, eddy, grit);
        self.inlet.play(&mut out, time, eddy, foam, grit);
        self.trade.play(&mut out, eddy, grit);

        // Stress gathers in the joint, the heavy section drops, then grit
        // skitters down its face. A second, softer impact returns off stone.
        self.stone.play(&mut out, 4.6, |t| {
            let x = t * self.detune;
            let rasp = (-4.5 * (x - 0.61).abs()).exp() * (0.8 + 0.2 * wave(x * 14.));
            let strain = 0.035 * wave(x * (106. - 16. * x) + 0.055 * wave(x * 22.));
            let hit = |age: f32| {
                let u = age.max(0.);
                let mode = 0.084 * wave(44. * u + 0.17 * wave(2.6 * u)) + 0.047 * wave(71.3 * u);
                let dust = (0.079 * grit + 0.18 * wind) * (-4. * u).exp();
                (mode + dust + 0.27 * eddy) * (110. * u).min(1.) * (-1.94 * u).exp()
            };
            rasp * (strain + 0.19 * wind + 0.019 * foam) + hit(x - 0.78) + 0.42 * hit(x - 0.97)
        });

        // A flexing beam with a slower, rough pulley rasp at the plate.
        let strain = wave(3.7 * time);
        self.phase = (self.phase + (self.pitch + 2.6 * strain + 5. * wind) * DT).fract();
        let x = self.phase;
        let groan = 0.076 * wave(x) + 0.031 * wave(2. * x) + 0.014 * wave(3. * x + 0.19 * strain);
        self.timber
            .mix(&mut out, (groan + 0.14 * wind) * (0.82 + 0.18 * strain));
        self.rope.mix(
            &mut out,
            (0.017 * wave(4. * x) + 0.032 * grit + 0.22 * wind) * (0.55 + 0.45 * strain),
        );
        self.plate.play(&mut out, 0.33, |t| board(t, grit));
        self.pawl.play(&mut out, 0.13, |t| {
            0.94 * board(1.22 * t, foam)
                + 0.103 * wave(1165. * t) * (-34. * t).exp()
                + 0.033 * wave((387. - 625. * t) * t + 0.12 * wave(48. * t)) * wave(t / 0.26)
        });
        self.knock.play(&mut out, 0.45, |t| {
            copper(t, foam)
                + 0.137 * wave(t * (99. - 85. * t)) * (-13. * t).exp()
                + if t > 0.075 {
                    0.48 * board(t - 0.075, grit)
                } else {
                    0.
                }
        });
        self.latch.play(&mut out, 0.48, |t| {
            let seat = (t - 0.14).max(0.);
            0.51 * copper(t * 1.67, grit)
                + (seat * 600.).min(1.) * (0.68 * copper(seat, foam) + 0.29 * board(seat, grit))
        });
        self.bell.play(&mut out, 6., |t| {
            // Slightly split hum and inharmonic upper partials decay independently.
            0.058 * (wave(196. * t) + wave(196.74 * t)) * (-0.91 * t).exp()
                + (0.104 * wave(392. * t) + 0.061 * wave(469. * t)) * (-1.7 * t).exp()
                + (0.049 * wave(786. * t) + 0.039 * wave(1106. * t)) * (-3.9 * t).exp()
        });
        self.fruit.play(&mut out, 0.25, |t| {
            let pitch = if self.pickup {
                363. + t * 1170.
            } else {
                192. - t * 390.
            };
            0.115 * wave(pitch * t) * (-34. * t).exp()
                + 0.097 * grit * (-28. * (t - 0.066).abs()).exp()
        });
        self.hooves.play(&mut out, 0.22, |t| {
            0.53 * board(1.6 * t, foam)
                + if t > 0.084 {
                    0.39 * board(1.8 * (t - 0.084), grit)
                } else {
                    0.
                }
        });
        self.bleat.play(&mut out, 0.74, |t| {
            let tremble = wave(t * (10.2 - 2. * t));
            let x = t * (241. + 174. * t - 245. * t * t) + 0.34 * tremble;
            let throat = 0.054 * wave(x)
                + 0.064 * wave(2. * x)
                + 0.038 * wave(3. * x)
                + (0.52 + 0.47 * tremble) * (0.032 * wave(5. * x) + 0.026 * wave(7. * x));
            (throat + 0.029 * grit) * (PI * t / 0.74).sin() * (0.77 + 0.23 * tremble)
        });
        self.crunch.play(&mut out, 0.63, |t| {
            let bite = (-34. * t).exp()
                + 0.65 * (-45. * (t - 0.14).abs()).exp()
                + 0.42 * (-38. * (t - 0.37).abs()).exp();
            (grit * 0.39 + wind * 0.32) * bite
                + 0.038 * wave(t * (183. - t * 52.) + 0.11 * wave(8. * t)) * (PI * t / 0.63).sin()
        });
        self.growl.play(&mut out, 1.1, |t| {
            let x = 85. * t - 17. * t * t + 0.06 * wave(31. * t);
            (0.068 * wave(x) + 0.046 * wave(x * 2.) + 0.31 * eddy) * (PI * t / 1.1).sin()
        });
        for (i, step) in self.steps.iter_mut().enumerate() {
            if i == self.reflection.ear && self.reflection.active() {
                let mut shoe = Stereo::default();
                step.play(&mut shoe, wind, grit, foam);
                self.reflection.mix(&mut out, shoe);
            } else {
                step.play(&mut out, wind, grit, foam);
            }
        }
        for resident in &mut self.residents {
            resident.play(&mut out, eddy, grit);
        }
        out
    }

    pub fn render(&mut self) -> Pcm {
        let mut pcm = [0; super::FRAMES * 4];
        let mut music = [Stereo::default(); super::FRAMES];
        self.music.render(&mut music);
        for (frame, song) in pcm.as_chunks_mut::<4>().0.iter_mut().zip(music) {
            let Stereo(l, r) = self.sample();
            let encode = |x: f32| ((x * 32767.).round() as i16).to_le_bytes();
            frame[..2].copy_from_slice(&encode(l + song.0));
            frame[2..].copy_from_slice(&encode(r + song.1));
        }
        pcm
    }
}
