//! Work, footfalls and short, wordless replies from the replicated pose.
//! Each resident has a separate envelope so a passing runner cannot steal a voice.
use super::{
    RATE, Stereo,
    synth::{Hit, droplets, wave},
};
use wire::{Job, Resident};

#[derive(Default)]
pub(super) struct Foley {
    previous: Option<Resident>,
    step: Hit,
    work: Hit,
    thresh: Hit,
    remaining: Option<u16>,
    voice: Hit,
    pulse: f32,
    startled: bool,
    variation: f32,
    stroke: u8,
}

impl Foley {
    pub(super) fn gather(&mut self, crop: u16, pan: Stereo) {
        // A new sheaf tears free as the harvest crosses a bundle boundary.
        // Hearing the first packet of a visit cannot trigger a contact.
        let bundle = wire::DAY as u16 / 5;
        if self
            .remaining
            .replace(crop)
            .is_some_and(|prev| crop.div_ceil(bundle) < prev.div_ceil(bundle))
        {
            self.thresh.strike();
        }
        self.thresh.pan.target = pan;
    }
    pub(super) fn observe(&mut self, npc: &Resident, pan: Stereo) {
        // Reset on leaving earshot. Rejoining an action midway must not
        // replay its onset. The server continues the job independently.
        if !npc.body.alive || pan.0 + pan.1 < 0.02 {
            *self = Self::default();
            return;
        }
        self.voice.pan.target = pan;
        self.work.pan.target = pan;
        self.step.pan.target = pan;
        let Some(old) = self.previous.replace(*npc) else {
            return;
        };
        if old.job != npc.job {
            if matches!(npc.job, Job::Greet | Job::Startled) {
                self.startled = npc.job == Job::Startled;
                self.pulse = 0.;
                self.variation = old.body.yaw.sin();
                self.voice.strike();
            }
            return;
        }
        // Contacts are at the planted feet and at the first tip of the can.
        // An unchanged packet or a long gap must not replay a previous gesture.
        let moved = (npc.phase - old.phase).rem_euclid(1.);
        let crossed = |mark: f32| moved < 0.25 && (npc.phase - mark).rem_euclid(1.) < moved;
        match npc.job {
            Job::Walk if npc.body.moving && (crossed(0.) || crossed(0.5)) => self.step.strike(),
            Job::Tend if crossed(0.30) => {
                self.stroke = self.stroke.wrapping_add(1);
                self.work.strike();
            }
            _ => {}
        }
    }

    pub(super) fn play(&mut self, out: &mut Stereo, low: f32, grit: f32) {
        let Some(npc) = self.previous else { return };
        let id = npc.id as usize;
        self.step.play(out, 0.23, |t| {
            let heel = (0.074 * wave(t * (164. - 460. * t)) + 0.31 * low) * (-45. * t).exp();
            let scuff = 0.049 * grit * (-29. * (t - 0.052).abs()).exp();
            let buckle = if id == 1 {
                0.012 * wave(t * 1748.) * (-33. * (t - 0.09).abs()).exp()
            } else {
                0.
            };
            heel + scuff + buckle
        });
        self.thresh.play(out, 0.52, |t| {
            let drag = 0.24 * grit * (-19. * (t - 0.11).abs()).exp();
            let crack = 0.20 * (wave(t * 1580.) + grit) * (-96. * (t - 0.158).abs()).exp();
            let settle = (0.23 * low + 0.06 * grit) * (-14. * (t - 0.26).abs()).exp();
            drag + crack + settle
        });
        self.work.play(out, 0.8, |t| {
            let variation = wave(self.stroke as f32 * 0.38197);
            match id {
                // The spout tips between roughly 30% and 70% of the gardener's cycle.
                0 => {
                    let splash = (0.043 * grit + 0.13 * low) * (1. + 0.16 * wave(23. * t));
                    let stream = t + self.stroke as f32;
                    let jet = droplets(stream, 32., 610.) + 0.75 * droplets(stream, 23., 1020.);
                    (splash + 0.056 * jet) * wave(t / 1.6)
                }
                // Wicker flex and a brass catch.
                1 => {
                    let t = t * (1. + 0.045 * variation);
                    0.088 * grit * (-19. * (t - 0.14).abs()).exp()
                        + (0.016 * wave(t * 1522.) + 0.013 * wave(t * 2280.))
                            * (-26. * (t - 0.27).abs()).exp()
                }
                // The lip of a glazed bowl under the potter's fingers.
                2 => {
                    (0.062 * wave(867. * t) + 0.029 * wave(2319. * t))
                        * (-8.5 * t).exp()
                        * (1. - 0.47 * variation)
                        + 0.043 * grit * (-14. * (t - 0.19).abs()).exp()
                }
                // A shoulder shifts, then grain settles in the sack.
                _ => {
                    let t = t * (1. + 0.09 * variation);
                    0.079 * wave(t * (98. - 45. * t)) * (-22. * (t - 0.20).abs()).exp()
                        + (0.096 * grit + 0.17 * low) * (-9. * (t - 0.26).abs()).exp()
                }
            }
        });
        // A breath leads a voiced hum. Shortening the vocal tract brightens a
        // startled intake. Keep the reply brief enough to leave space for speech.
        self.voice.play(out, 0.64, |age| {
            let alarm = self.startled;
            let t = age
                - if alarm {
                    0.03
                } else {
                    0.13 + 0.031 * id as f32
                };
            let (pitch, length, vowel) = match id {
                0 => (212., 0.41, 490.),
                1 => (181., 0.25, 685.),
                2 => (157., 0.35, 335.),
                _ => (118., 0.39, 450.),
            };
            let u = t / if alarm { 0.23 } else { length };
            if !(0.0..1.).contains(&u) {
                return 0.;
            }
            let open = wave(u * 0.5);
            let contour = if alarm {
                1.48 - 0.46 * u
            } else {
                match id {
                    0 => 1.04 + 0.23 * wave(u * 0.88 - 0.33),
                    1 => 1.30 - 0.53 * u + 0.12 * open,
                    2 => 0.91 + 0.25 * u - 0.12 * open,
                    _ => 0.90 + 0.36 * open - 0.14 * u,
                }
            };
            let hz = pitch * (contour + 0.05 * self.variation + 0.024 * low);
            self.pulse = (self.pulse + hz / RATE as f32).fract();
            let pulse_age = self.pulse / hz;
            let vowel = if alarm { 665. } else { vowel + 140. * open };
            let tone = 0.043 * wave(self.pulse)
                + (0.112 * wave(pulse_age * vowel) + 0.051 * wave(pulse_age * 1250.))
                    * (-440. * pulse_age).exp()
                    * (1. - self.pulse);
            let breath = (0.034 * grit + 0.12 * low) * (-8. * u).exp();
            1.3 * tone * open + breath
        });
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn local(job: Job, phase: f32) -> Resident {
        let mut npc = Resident {
            job,
            phase,
            ..Resident::default()
        };
        npc.body.alive = true;
        npc.body.moving = job == Job::Walk;
        npc
    }

    #[test]
    fn contact_follows_the_foot_and_can_including_cycle_wrap() {
        let mut layer = Foley::default();
        let pan = Stereo(1., 0.3);
        layer.observe(&local(Job::Walk, 0.97), pan);
        assert!(!layer.step.active());
        layer.observe(&local(Job::Walk, 0.01), pan);
        assert!(layer.step.active());
        layer.observe(&local(Job::Tend, 0.29), pan);
        assert!(!layer.work.active());
        layer.observe(&local(Job::Tend, 0.32), pan);
        layer.observe(&local(Job::Tend, 0.32), pan);
        assert_eq!(layer.stroke, 1);
        layer.observe(&local(Job::Tend, 0.32), Stereo::default());
        assert!(!layer.work.active());
    }

    #[test]
    fn one_spatial_reply_per_greeting_and_no_sound_after_death() {
        let mut layer = Foley::default();
        let pan = Stereo(0.2, 1.);
        layer.observe(&local(Job::Tend, 0.82), pan);
        layer.observe(&local(Job::Greet, 0.02), pan);
        let mut energy = [0., 0.];
        for _ in 0..RATE {
            let mut out = Stereo::default();
            layer.play(&mut out, 0., 0.);
            energy[0] += out.0 * out.0;
            energy[1] += out.1 * out.1;
        }
        assert!(energy[1] > 10. * energy[0] && energy[1] > 1.);
        layer.observe(&local(Job::Greet, 0.03), pan);
        assert!(!layer.voice.active());
        layer.observe(&local(Job::Startled, 0.01), pan);
        assert!(layer.voice.active() && layer.startled);
        layer.observe(&Resident::default(), pan);
        assert!(!layer.voice.active());
    }
}
