//! First reflection of the listener's own shoes in the overhead masonry.
//! Approximate the local section of the barrel by a horizontal tangent.
//! No tail is mixed into music, harbour activity or distant sources.
use super::{RATE, Stereo};
use wire::Actor;

const SPEED: f32 = 343.;
const SIZE: usize = 4096;
const MASK: usize = SIZE - 1;

#[derive(Default)]
pub(super) struct Reflection {
    pub ear: usize,
    pending: Vec<Stereo>,
    pos: usize,
    delay: f32,
    target: f32,
    gain: f32,
    level: f32,
    tail: usize,
    low: Stereo,
}

impl Reflection {
    pub(super) fn listen(&mut self, seed: u64, listener: usize, body: Actor) {
        if self.ear != listener {
            self.level = 0.;
            self.tail = 0;
            self.gain = 0.;
            self.low = Stereo::default();
            self.pending.fill(Stereo::default());
            self.ear = listener;
        }
        let Some((soffit, coverage)) = crate::rampart::overhead(seed, body.pos) else {
            self.gain = 0.;
            return;
        };
        self.reflect(soffit - body.y, coverage);
    }

    fn reflect(&mut self, above_boot: f32, coverage: f32) {
        // Reflect the source across the stone plane and subtract the
        // 1.6 m direct path. Schedule the tap at emission, so walking
        // out of the arch cannot cut off a sound already in flight.
        let direct = 1.6;
        let path = 2. * above_boot - direct;
        let lag = (path - direct) * RATE as f32 / SPEED;
        if !(1.0..(SIZE - 2) as f32).contains(&lag) {
            self.gain = 0.;
            return;
        }
        if self.pending.is_empty() {
            self.pending.resize(SIZE, Stereo::default());
        }
        self.target = lag;
        if self.level == 0. {
            self.delay = lag;
        }
        self.gain = coverage * (direct / path * 1.04).min(0.285);
    }

    pub(super) fn active(&self) -> bool {
        self.gain > 0. || self.level > 0. || self.tail > 0
    }
    pub(super) fn mix(&mut self, out: &mut Stereo, dry: Stereo) {
        out.0 += dry.0;
        out.1 += dry.1;
        let tap = std::mem::take(&mut self.pending[self.pos]);
        out.0 += tap.0;
        out.1 += tap.1;
        self.tail = self.tail.saturating_sub(1);
        self.level += (self.gain - self.level) * 0.004;
        if self.gain == 0. && self.level < 0.00005 {
            self.level = 0.;
        }
        if self.level > 0. {
            self.delay += (self.target - self.delay) * 0.001;
            self.low.0 += (dry.0 - self.low.0) * 0.48;
            self.low.1 += (dry.1 - self.low.1) * 0.48;
            let frames = self.delay as usize;
            let offset = self.delay.fract();
            for (k, weight) in [(frames, 1. - offset), (frames + 1, offset)] {
                let target = &mut self.pending[(self.pos + k) & MASK];
                target.0 += weight * self.level * self.low.0;
                target.1 += weight * self.level * self.low.1;
            }
            self.tail = self.tail.max(frames + 1);
        } else {
            self.low = Stereo::default();
        }
        self.pos = (self.pos + 1) & MASK;
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn gain_delay_and_the_last_return_follow_the_actual_clearance() {
        for clearance in [3.1, 4.8, 7.5, 9.2] {
            let mut r = Reflection::default();
            assert!(!r.active());
            r.reflect(clearance, 1.);
            for _ in 0..SIZE {
                r.mix(&mut Stereo::default(), Stereo::default());
            }
            let mut dry = Stereo::default();
            r.mix(&mut dry, Stereo(0.4, 0.));
            assert_eq!((dry.0, dry.1), (0.4, 0.));
            r.gain = 0.;
            let mut onset = None;
            let mut sum = 0.;
            for k in 1..=SIZE * 2 {
                if !r.active() {
                    break;
                }
                let mut out = Stereo::default();
                r.mix(&mut out, Stereo::default());
                assert_eq!(out.1, 0.);
                if out.0 > 0.000001 {
                    onset.get_or_insert(k);
                }
                sum += out.0;
            }
            assert!(!r.active());
            let expected = 2. * (clearance - 1.6) * RATE as f32 / SPEED;
            assert!((onset.unwrap() as f32 - expected).abs() <= 1.);
            assert!((0.028..=0.116).contains(&sum));
        }
    }

    #[test]
    fn only_the_surveyed_bearing_reflects_the_footfall() {
        for &seed in wire::worlds::installed() {
            let mut response = Reflection::default();
            for rib in crate::rampart::ribs(seed) {
                let mut body = Actor {
                    pos: rib.center,
                    y: wire::region::height(seed, rib.center.x, rib.center.z),
                    ..Default::default()
                };
                response.listen(seed, 0, body);
                assert!(response.gain > 0.);
                body.pos = body.pos + rib.along() * 3.2;
                response.listen(seed, 0, body);
                assert_eq!(response.gain, 0.);
            }
        }
    }
}
