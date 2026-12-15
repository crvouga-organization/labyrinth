//! The horn follows daylight. All other sounds follow the lifted stone.
//! Short damped modes excited by contacts, as in the modal contact model at
//! https://smc2019.uma.es/articles/P3/P3_03_SMC2019_paper.pdf
use super::{
    DUSK, Ears, HZ, NIGHT, RATE, Stereo, View,
    synth::{Hit, Pan, wave},
    valley::{self, DRIVES, LIFT},
};

// Warning ranges do not overlap. Only one set of resonators can be audible.
#[derive(Default)]
pub(super) struct Doors {
    site: Option<usize>,
    warning: Hit,
    brake: Hit,
    tooth: Hit,
    impact: Hit,
    grind: Pan,
    coasting: f32,
    speed: f32,
    pitch: f32,
    phase: f32,
}

impl Doors {
    pub(super) fn observe(&mut self, ears: &Ears<'_>, v: &View, prev: &View) {
        let gates = valley::gates(ears.map.seed);
        let Some((i, offset)) = gates
            .iter()
            .enumerate()
            .filter_map(|(i, door)| {
                let offset = door.center - ears.pos;
                (offset.dot(offset) < 180. * 180.).then_some((i, offset))
            })
            .min_by(|(_, a), (_, b)| a.dot(*a).total_cmp(&b.dot(*b)))
        else {
            if self.site.is_some() {
                *self = Self::default();
            }
            return;
        };
        if self.site != Some(i) {
            *self = Self {
                site: Some(i),
                ..Self::default()
            };
        }
        let distance = offset.len();
        let pan = 0.82 * offset.dot(ears.right) / distance.max(1.);
        // A low split tone reaches across the fields. Never replay an old
        // warning on join, after a long pause, or when the day rolls over.
        if [DUSK, NIGHT - 10 * HZ, NIGHT - 2 * HZ]
            .into_iter()
            .any(|mark| prev.clock < mark && v.clock >= mark && v.clock - mark < HZ)
        {
            self.warning.strike();
        }
        let fade = ((180. - distance) / 50.).min(1.);
        self.warning.pan.target = Stereo::pan(fade / (1. + (distance / 54.).powi(2)), pan);
        // Do not trace a ray through the wall for an idle mechanism.
        let (old, now) = (prev.doors[i], v.doors[i]);
        if old == now
            && self.speed == 0.
            && !self.brake.active()
            && !self.tooth.active()
            && !self.impact.active()
        {
            return;
        }
        // The vibrating slab is itself the source. Do not attenuate it
        // through its own closed footprint.
        let near = Ears {
            doors: [LIFT; DRIVES],
            ..*ears
        }
        .at(gates[i].center, 15.);
        self.brake.pan.target = near;
        self.tooth.pan.target = near;
        self.impact.pan.target = near;
        let ticks = v.tick.saturating_sub(prev.tick);
        if ticks == 0 {
            return;
        }
        let speed = (now - old) * HZ as f32 / ticks as f32;
        let end = !(0.003..=LIFT - 0.003).contains(&now);
        let running = speed.abs() > 0.03 && !end;
        if ticks <= HZ as u64 / 2 {
            if running && self.speed == 0. {
                self.brake.strike();
            }
            // The tooth spacing is measured on the slab. Stalling midway
            // stops the rhythm, and starting again needs no new clock event.
            if running && self.speed != 0. && (old * 2.) as u8 != (now * 2.) as u8 {
                self.tooth.strike();
            }
            if !running && self.speed != 0. {
                if end {
                    self.impact.strike();
                } else {
                    self.brake.strike();
                }
            }
        }
        self.speed = if running { speed } else { 0. };
        let drive = (self.speed.abs() / 0.72).min(1.);
        self.grind.target = Stereo(near.0 * drive, near.1 * drive);
        if running {
            self.coasting = 0.16;
            self.pitch = 36. + 3.5 * now / LIFT + 6. * speed.clamp(-1., 1.);
        }
    }

    pub(super) fn play(&mut self, out: &mut Stereo, low: f32, grit: f32) {
        let Some(i) = self.site else { return };
        // The horn and brake sound from the same lift.
        const HORNS: [f32; valley::DRIVES] = [87.31];
        if let Some(&voice) = HORNS.get(i) {
            self.warning.play(out, 3.5, |t| {
                let x = voice * t;
                let horn = wave(x)
                    + 0.67 * wave(x * 1.012)
                    + 0.47 * wave(x * 2.013)
                    + 0.31 * wave(x * 3.01)
                    + 0.9 * low;
                0.078 * horn * (t * 7.).min(1.) * (-1.65 * (t - 0.77).max(0.)).exp()
            });
        }
        if self.coasting > 0. {
            self.coasting -= 1. / RATE as f32;
            self.phase = (self.phase + (self.pitch + 3. * low) / RATE as f32).fract();
            let x = self.phase;
            self.grind.mix(
                out,
                0.064 * wave(x)
                    + 0.039 * wave(2. * x)
                    + 0.27 * low
                    + (0.035 + 0.021 * wave(3. * x)) * grit,
            );
        }
        self.brake.play(out, 0.58, |t| {
            let x = t * (152. - 73. * t);
            (0.085 * wave(x) + 0.04 * wave(2.87 * x) + 0.24 * grit) * (-9.6 * t).exp()
        });
        self.tooth.play(out, 0.23, |t| {
            (0.12 * wave(128. * t) + 0.048 * wave(361. * t) + 0.16 * grit) * (-24. * t).exp()
        });
        self.impact.play(out, 2.4, |t| {
            let strike = |u: f32| {
                let x = u * (62. - 19. * (u * 9.).min(1.));
                (0.19 * wave(x) + 0.076 * wave(91. * u) + 0.31 * low) * (-4. * u).exp()
                    + 0.35 * grit * (-23. * u).exp()
            };
            strike(t)
                + if t > 0.164 {
                    0.36 * strike(t - 0.164)
                } else {
                    0.
                }
        });
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use wire::{Layout, p};

    #[test]
    fn warnings_cross_packet_gaps_and_sound_on_both_sides_of_every_gate() {
        for &seed in wire::worlds::installed() {
            check_warnings(Layout {
                seed,
                ..Layout::default()
            });
        }
    }

    fn check_warnings(map: Layout) {
        for (i, site) in valley::gates(map.seed).iter().enumerate() {
            for side in [-1., 1.] {
                let ears = Ears {
                    map: &map,
                    pos: site.along(side * 6.),
                    right: site.outward,
                    doors: [LIFT; DRIVES],
                    wickets: Default::default(),
                    lock: Default::default(),
                    gate: 0.,
                };
                for mark in [DUSK, NIGHT - 10 * HZ, NIGHT - 2 * HZ] {
                    let mut doors = Doors::default();
                    let mut v = View {
                        clock: mark - 2,
                        ..View::default()
                    };
                    let prev = v.clone();
                    v.clock += 4;
                    doors.observe(&ears, &v, &v);
                    assert!(!doors.warning.active());
                    doors.observe(&ears, &v, &prev);
                    assert_eq!(doors.site, Some(i));
                    assert!(doors.warning.active());
                    let mut energy = Stereo::default();
                    for _ in 0..super::super::FRAMES {
                        let mut sample = Stereo::default();
                        doors.play(&mut sample, 0., 0.);
                        energy.0 += sample.0 * sample.0;
                        energy.1 += sample.1 * sample.1;
                    }
                    assert!(energy.0 + energy.1 > 0.01 && (energy.0 - energy.1) * side > 0.);
                }
            }
        }
    }

    #[test]
    fn movement_is_audible_without_a_warning_between_clock_marks() {
        let map = Layout::default();
        for (i, site) in valley::gates(map.seed).iter().enumerate() {
            let ears = Ears {
                map: &map,
                pos: site.along(-5.),
                right: site.outward,
                doors: [LIFT; DRIVES],
                wickets: Default::default(),
                lock: Default::default(),
                gate: 0.,
            };
            let mut doors = Doors::default();
            let prev = View {
                clock: DUSK - 17,
                ..View::default()
            };
            let mut v = prev.clone();
            v.tick += 1;
            v.clock += 1;
            v.doors[i] = 0.024;
            doors.observe(&ears, &v, &prev);
            assert_eq!(doors.site, Some(i));
            assert!(!doors.warning.active());
            let mut energy = 0.;
            for _ in 0..super::super::FRAMES {
                let mut sample = Stereo::default();
                doors.play(&mut sample, 0., 0.);
                energy += sample.0 * sample.0 + sample.1 * sample.1;
            }
            assert!(energy > 0.01);
        }
    }

    #[test]
    fn a_blocked_slab_stops_grinding_without_a_final_impact() {
        let map = Layout::default();
        let portal = valley::gates(map.seed)[0];
        let ears = Ears {
            map: &map,
            pos: portal.along(-7.),
            right: p(portal.outward.z, -portal.outward.x),
            doors: [LIFT; DRIVES],
            wickets: Default::default(),
            lock: Default::default(),
            gate: 0.,
        };
        let mut doors = Doors::default();
        let mut v = View {
            clock: NIGHT,
            ..View::default()
        };
        let mut update = |doors: &mut Doors, lift: f32| {
            let prev = v.clone();
            v.tick += 1;
            v.doors[0] = lift;
            doors.observe(&ears, &v, &prev);
        };
        update(&mut doors, 1.51);
        assert!(doors.brake.active() && doors.grind.target.1 > 0.);
        update(&mut doors, 1.49);
        assert!(doors.tooth.active());
        update(&mut doors, 1.49);
        assert!(!doors.impact.active() && doors.grind.target.1 == 0.);
        update(&mut doors, 1.47);
        assert!(doors.grind.target.1 > 0.);
        update(&mut doors, 0.);
        assert!(doors.impact.active() && doors.grind.target.1 == 0.);
        for _ in 0..3 * RATE {
            doors.play(&mut Stereo::default(), 0., 0.);
        }
        update(&mut doors, 0.);
        assert!(!doors.impact.active());
        update(&mut doors, 0.01);
        assert!(doors.brake.active() && doors.speed > 0.);
    }
}
