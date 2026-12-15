//! Calls begin at the bird, not on a local timer. Each replicated slot has
//! its own short voice, so an alarm can send a whole flock into the air.
use super::{
    Ears, Stereo,
    synth::{Hit, wave},
};
use wire::Bird;

#[derive(Default)]
pub(super) struct Voice {
    last: Option<(bool, bool)>,
    throat: Hit,
    feathers: Hit,
    attack: f32,
}

impl Voice {
    pub(super) fn observe(&mut self, bird: &Bird, ears: &Ears, head: f32) {
        // Joining a running expedition should not sound seven simultaneous
        // takeoffs. Duplicate packets must not restart an existing phrase.
        let Some((flying, singing)) = self.last.replace((bird.airborne, bird.sing)) else {
            return;
        };
        if bird.airborne != flying {
            self.feathers.strike();
            self.attack = if bird.airborne {
                0.80 + 0.09 * bird.climb.clamp(0., 3.)
            } else {
                0.46
            };
        }
        if bird.sing && !singing {
            self.throat.strike();
        }
        let rise = bird.y - head;
        if self.throat.active() {
            self.throat.pan.target = ears.elevated(bird.pos, 9., rise);
        }
        if self.feathers.active() {
            self.feathers.pan.target = ears.elevated(bird.pos, 4., rise);
        }
    }

    pub(super) fn play(&mut self, out: &mut Stereo, id: usize, low: f32, air: f32) {
        self.throat.play(out, 0.64, |age| {
            // A quick opening scoop, a held note, then a descending answer.
            // Vary the contour and spacing by singer, preserving identity.
            let voice = ((id * 3) % 7) as f32;
            let gap = 0.19 + voice * 0.006;
            let note = (age / gap).floor();
            let t = age - note * gap;
            let length = if note == 1. { 0.16 } else { 0.115 };
            if t >= length || note > 2. {
                return 0.;
            }
            let pitch = 1670. + 104. * voice + if note == 1. { 360. } else { -60. * note };
            let bend = if note == 2. { -1200. } else { 1420. };
            let phase = t * (pitch + bend * t) + 0.19 * wave(t * (32. + voice));
            let envelope = wave(0.5 * t / length).powi(2);
            0.025 * envelope * (wave(phase) + 0.14 * wave(2.01 * phase))
        });
        self.feathers.play(out, 0.52, |t| {
            // A broad rush on the downstroke, then a thinner upstroke.
            let cycle = t * (7.3 + 0.19 * id as f32);
            let down = wave(cycle).max(0.).powi(2);
            let up = wave(cycle + 0.5).max(0.).powi(4);
            let tail = (1. - t / 0.52).powi(2);
            0.52 * (t * 45.).min(1.)
                * self.attack
                * tail
                * (down * (0.21 * air + 0.46 * low) + up * 0.089 * air)
        });
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use wire::{Layout, p};

    fn ears(map: &Layout) -> Ears<'_> {
        Ears {
            map,
            pos: wire::inlet::site(map.seed).market,
            right: p(1., 0.),
            gate: 1.,
            doors: [wire::valley::LIFT; wire::valley::DRIVES],
            wickets: Default::default(),
            lock: Default::default(),
        }
    }

    #[test]
    fn landing_takeoff_and_calls_follow_edges_without_join_or_repeat_noise() {
        let map = Layout::default();
        let ears = ears(&map);
        let mut bird = Bird {
            pos: ears.pos + p(-2., 0.),
            y: 7.,
            sing: true,
            airborne: true,
            ..Bird::default()
        };
        let mut voice = Voice::default();
        voice.observe(&bird, &ears, 7.);
        assert!(!voice.throat.active() && !voice.feathers.active());
        bird.airborne = false;
        bird.sing = false;
        voice.observe(&bird, &ears, 7.);
        assert!(voice.feathers.active() && !voice.throat.active());
        for _ in 0..super::super::RATE {
            voice.play(&mut Stereo::default(), 1, 0., 0.);
        }
        bird.sing = true;
        voice.observe(&bird, &ears, 7.);
        assert!(voice.throat.active() && !voice.feathers.active());
        let mut energy = [0.; 2];
        for _ in 0..super::super::RATE {
            let mut out = Stereo::default();
            voice.play(&mut out, 1, 0., 0.);
            energy[0] += out.0 * out.0;
            energy[1] += out.1 * out.1;
        }
        assert!(energy[0] > 5. * energy[1] && energy[1] > 0.05);
        voice.observe(&bird, &ears, 7.);
        assert!(!voice.throat.active() && !voice.feathers.active());
        bird.airborne = true;
        voice.observe(&bird, &ears, 7.);
        assert!(voice.feathers.active());
    }

    #[test]
    fn a_departing_bird_crosses_the_listener_then_fades_overhead() {
        let map = Layout::default();
        let ears = ears(&map);
        let mut voice = Voice::default();
        let mut bird = Bird {
            pos: ears.pos + p(-2., 0.),
            y: 7.,
            ..Bird::default()
        };
        voice.observe(&bird, &ears, 7.);
        bird.airborne = true;
        voice.observe(&bird, &ears, 7.);
        let Stereo(l, r) = voice.feathers.pan.target;
        assert!(l > 2. * r);
        bird.pos.x += 4.;
        voice.observe(&bird, &ears, 7.);
        let Stereo(l2, r2) = voice.feathers.pan.target;
        assert!(r2 > 2. * l2);
        bird.y += 12.;
        voice.observe(&bird, &ears, 7.);
        assert!(voice.feathers.pan.target.1 < 0.2 * r2);
        bird.pos = wire::valley::gates(map.seed)[0].center;
        voice.observe(&bird, &ears, 7.);
        assert_eq!(voice.feathers.pan.target.1, 0.);
    }
}
