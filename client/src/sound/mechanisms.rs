//! Friction and contact excite short material resonances. Inspired by
//! van den Doel & Pai, Modal Synthesis for Vibrating Objects.
//! https://persianney.com/kvdoelcsubc/publications/modalpaper.pdf
use super::{
    Ears, HZ, RATE, Stereo, View, p,
    synth::{Hit, Pan, wave},
    valley::{Portal, lock, wicket},
};
use std::f32::consts::FRAC_PI_2;

#[cfg(test)]
mod tests;

/// One four-metre shutter, its independent return passage and the stone
/// travelling on the rail. Each wooden leaf can be stopped separately.
#[derive(Default)]
pub(super) struct Works {
    gate: Slide,
    shortcut: Slide,
    ballast: Slide,
    wings: [[Slide; 2]; wicket::COUNT],
    plate: Hit,
    change: f32,
    catch: Hit,
    answered: bool,
    live: bool,
}

#[derive(Default)]
struct Slide {
    velocity: f32,
    stroke: f32,
    rate: f32,
    colour: f32,
    enclosure: f32,
    rub: Pan,
    coast: u16,
    phase: f32,
    knock: Hit,
    force: f32,
    seated: bool,
}

impl Slide {
    /// Velocity in m/s. A stopped panel in mid travel only sheds tension.
    /// The long metal ring belongs to actual contacts with a travel limit.
    fn observe(
        &mut self,
        speed: f32,
        stroke: f32,
        end: bool,
        pan: impl FnOnce() -> Stereo,
    ) -> bool {
        let moving = speed.abs() > 0.025;
        if !moving && self.velocity == 0. && self.coast == 0 && !self.knock.active() {
            return false;
        }
        let sound = pan();
        if sound.0 + sound.1 == 0. {
            *self = Self::default();
            return false;
        }
        let impact = self.velocity.abs().max(speed.abs());
        if (!moving || end) && (self.velocity != 0. || (moving && end)) && impact > 0.07 {
            self.seated = end;
            self.force = (impact * 0.71).sqrt().min(1.);
            self.knock.strike();
        }
        self.knock.pan.target = sound;
        self.stroke = stroke.clamp(0., 1.);
        self.velocity = if moving && !end { speed } else { 0. };
        let gain = (self.velocity.abs() * 1.7).sqrt().min(1.);
        self.rub.target = Stereo(sound.0 * gain, sound.1 * gain);
        if gain > 0. {
            self.coast = (RATE / 8) as u16;
        }
        self.coast > 0 || self.knock.active()
    }

    /// The lowest mode follows the span of the vibrating material. Small
    /// pitch changes with velocity make reversal audible without a new hit.
    fn play(&mut self, out: &mut Stereo, low: f32, grit: f32, hz: f32, timber: bool) {
        if self.coast == 0 && !self.knock.active() {
            return;
        }
        if self.coast > 0 {
            self.coast -= 1;
            // A hinge flexes through its arc. Keep its squeal continuous
            // when a new displacement arrives at packet rate.
            let lift = if timber {
                0.54 * self.stroke - 0.22 * self.enclosure
            } else {
                0.08 * self.stroke
            };
            let target = hz * (0.85 + lift + 0.059 * self.velocity.clamp(-5., 5.));
            self.rate += 0.00175 * (target - self.rate);
            self.colour += 0.153 * (grit - self.colour);
            self.phase = (self.phase + (self.rate + 8. * low) / RATE as f32).fract();
            let x = self.phase;
            let scrape = if timber {
                let bend = 0.5 + 0.4 * wave(2.8 * self.stroke);
                0.030 * wave(x + low * 0.18)
                    + bend * (0.021 * wave(2. * x) + 0.010 * wave(5. * x))
                    + 0.076 * self.colour
                    + 0.010 * grit
            } else {
                0.043 * wave(x)
                    + 0.022 * wave(2. * x)
                    + 0.19 * low
                    + (0.115 + 0.052 * wave(3. * x)) * self.colour
                    + 0.014 * grit
            };
            self.rub.mix(out, scrape);
        }
        self.knock
            .play(out, if self.seated { 1.6 } else { 0.28 }, |t| {
                let strike = if self.seated {
                    let x = hz * t;
                    let body = (0.134 * wave(x) + 0.074 * wave(x * 2.36) + 0.16 * low)
                        * ((-10. + 5. * self.enclosure) * t).exp();
                    let copper =
                        (0.035 * wave(x * 3.78) + 0.017 * wave(x * 3.82)) * (-3.6 * t).exp();
                    body + copper + 0.16 * grit * (-33. * t).exp()
                } else {
                    // A leather brake or a body takes up the slack.
                    (0.06 * wave(hz * 1.51 * t) + 0.14 * grit) * (-21. * t).exp()
                };
                self.force * strike
            });
    }
}

fn shutter(door: Portal, ears: &Ears, range: f32) -> Stereo {
    // Vibrations radiate from the near face. The other barrier and the
    // stonework still muffle them normally.
    let side = (ears.pos - door.center).dot(door.outward).signum();
    ears.at(
        door.center + door.outward * (side * (lock::DEPTH * 0.5 + 0.01)),
        range,
    )
}

impl Works {
    /// Return the local strength of a newly seated ratchet for the score.
    /// A reconnect, restore, duplicate or long absence must not replay a solve.
    pub(super) fn observe(&mut self, ears: &Ears, view: &View, prev: &View) -> f32 {
        let ticks = view.tick.saturating_sub(prev.tick);
        if ticks == 0 {
            return 0.;
        }
        if ticks > u64::from(HZ / 2) {
            *self = Self::default();
            return 0.;
        }
        let hz = HZ as f32 / ticks as f32;
        let site = lock::site(ears.map.seed);
        let (old, now) = (prev.lock, view.lock);
        let shift = now.load - old.load;
        if shift.abs() > 1. {
            self.plate.strike();
            self.change = (shift / lock::MASS).clamp(-1.5, 1.5);
        }
        let caught = now.caught && !old.caught;
        if !now.caught {
            self.answered = false;
        }
        if caught {
            self.catch.strike();
        }
        if self.plate.active() || caught {
            self.plate.pan.target = ears.at(site.plate, 6.5);
            if self.plate.pan.target.0 + self.plate.pan.target.1 == 0. {
                self.plate = Hit::default();
            }
        }
        if self.catch.active() {
            self.catch.pan.target = shutter(site.gate, ears, 13.);
            if self.catch.pan.target.0 + self.catch.pan.target.1 == 0. {
                self.catch = Hit::default();
            }
        }
        self.live = self.plate.active() || self.catch.active();
        let slab = |source: &mut Slide, door: Portal, from: f32, to: f32| {
            source.observe(
                (to - from) * hz,
                to / lock::LIFT,
                !(0.005..=lock::LIFT - 0.005).contains(&to),
                || shutter(door, ears, 10.),
            )
        };
        self.live |= slab(&mut self.gate, site.gate, old.lift, now.lift);
        self.live |= slab(
            &mut self.shortcut,
            site.shortcut,
            old.shortcut_lift,
            now.shortcut_lift,
        );
        if old.ballast.alive && now.ballast.alive {
            let q = now.ballast.pos;
            let z = q.z - site.plate.z;
            self.live |= self.ballast.observe(
                (q.z - old.ballast.pos.z) * hz,
                (z + lock::RUN) / (lock::RUN + lock::STOP),
                !(-lock::RUN + 0.01..=lock::STOP - 0.01).contains(&z),
                || ears.at(q, 5.2),
            );
        } else {
            self.ballast = Slide::default();
        }
        // The low-side stop leaves the tip clear of the jamb. Use the
        // actual arm and measured radians to recover tangential speed.
        let limit = FRAC_PI_2 - ((wicket::CLEAR - 0.5 * wicket::THICK) / wicket::SPAN).asin();
        for (i, &w) in wicket::sites(ears.map.seed).iter().enumerate() {
            for (j, leaf) in self.wings[i].iter_mut().enumerate() {
                let angle = view.wickets[i][j];
                let dm = (angle - prev.wickets[i][j]) * wicket::SPAN;
                if dm != 0. && leaf.velocity == 0. {
                    // The two adjoining bays are acoustic cavities. Every
                    // open face lets some of the low-frequency tail escape.
                    let bays = wire::valley::bays(ears.map.seed);
                    let openings: u32 = [-1., 1.]
                        .into_iter()
                        .filter_map(|s| wire::valley::grid::index(w.center + w.outward * s))
                        .map(|index| (bays[index] & 0x0f).count_ones())
                        .sum();
                    leaf.enclosure = 1. - openings as f32 / 8.;
                }
                self.live |= leaf.observe(
                    dm * hz,
                    angle / limit,
                    !(0.005..=limit - 0.005).contains(&angle),
                    || {
                        let pin = w.hinge(j);
                        let arm = w.tip(j, angle) - pin;
                        let normal = p(-arm.z, arm.x).unit();
                        let side = (ears.pos - pin).dot(normal).signum();
                        ears.at(
                            pin + arm * 0.23 + normal * (side * (0.5 * wicket::THICK + 0.01)),
                            4.3,
                        )
                    },
                );
            }
        }
        let level = |Stereo(l, r): Stereo| (0.5 * (l * l + r * r)).sqrt();
        if caught
            && ears.pos.dist(site.shortcut.center)
                >= ears
                    .pos
                    .dist(site.gate.center)
                    .min(ears.pos.dist(site.plate))
        {
            // The pan and the pawl share a spring. Keep the musical
            // response here instead of pointing toward the shortcut.
            let gain = level(self.plate.pan.target).max(level(self.catch.pan.target));
            self.answered = gain > 0.;
            return gain;
        }
        // A companion by the far end only hears the musical answer if
        // their slab actually breaks free. Never double the nearby cue.
        const PLAY: f32 = 0.02;
        if now.caught && !self.answered && old.shortcut_lift < PLAY && now.shortcut_lift >= PLAY {
            self.answered = true;
            return level(shutter(site.shortcut, ears, 8.));
        }
        0.
    }

    pub(super) fn play(&mut self, out: &mut Stereo, low: f32, grit: f32) {
        if !self.live {
            return;
        }
        self.gate.play(out, low, grit, 55., false);
        self.shortcut.play(out, low, grit, 51.91, false);
        self.ballast.play(out, low, grit, 83.4, false);
        for pair in &mut self.wings {
            // A split bronze resonance when both sides swing together.
            pair[0].play(out, low, grit, 146.83, true);
            pair[1].play(out, low, grit, 155.56, true);
        }
        self.plate.play(out, 0.6, |t| {
            let hz = if self.change > 0. { 93. } else { 137. };
            let x = t * hz;
            self.change.abs().sqrt()
                * ((0.108 * wave(x) + 0.057 * wave(2.74 * x) + 0.22 * low) * (-12. * t).exp()
                    + 0.18 * grit * (-39. * t).exp())
        });
        self.catch.play(out, 2.65, |t| {
            // The pawl knocks twice, then only two long, beating metal
            // modes remain. They are picked up by the low strings.
            let tap = |u: f32| {
                (0.145 * wave(205. * u) + 0.119 * wave(491. * u) + 0.24 * grit) * (-33. * u).exp()
            };
            tap(t)
                + if t > 0.068 { 0.65 * tap(t - 0.068) } else { 0. }
                + (0.087 * wave(293.66 * t) + 0.059 * wave(296. * t) + 0.025 * wave(622.25 * t))
                    * (-2.38 * t).exp()
        });
    }
}
