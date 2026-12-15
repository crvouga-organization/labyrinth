//! Work, footfalls and short, wordless replies from the replicated pose.
//! Each resident has a separate envelope so a passing runner cannot steal a voice.
use super::{
    RATE, Stereo, Surface,
    synth::{Hit, droplets, sole, wave},
};
use wire::{Job, Resident};

/// Both the 48 kHz mixer and the skinned lips follow the same onset and
/// vowel envelope. Joining midway through a greeting cannot replay it.
#[derive(Default, Clone, Copy)]
pub(crate) struct ResidentVoice {
    startled: bool,
    delay: f32,
    length: f32,
    pitch: f32,
    vowel: [f32; 2],
    answer: bool,
}

impl ResidentVoice {
    pub(crate) fn onset(id: usize, previous: Job, job: Job) -> Option<Self> {
        if previous == job || !matches!(job, Job::Greet | Job::Startled) {
            return None;
        }
        let startled = job == Job::Startled;
        // The same twelve fittings used by the people workshop. Set the
        // natural register and the open vowel, in Hz. Duration in seconds.
        let profiles = [
            (212., 0.41, [620., 1920.]),
            (181., 0.25, [725., 1560.]),
            (157., 0.35, [430., 1380.]),
            (118., 0.39, [540., 1150.]),
            (136., 0.32, [455., 965.]),
            (163., 0.28, [488., 1740.]),
            (106., 0.43, [520., 1420.]),
            (232., 0.37, [650., 2210.]),
            (148., 0.42, [630., 1350.]),
            (194., 0.36, [490., 1620.]),
            (126., 0.29, [568., 1490.]),
            (186., 0.39, [645., 2020.]),
        ];
        let (pitch, length, vowel) = *profiles.get(id).unwrap_or(&profiles[0]);
        Some(Self {
            startled,
            delay: if startled {
                0.03
            } else {
                0.13 + 0.031 * id as f32
            },
            length: if startled { 0.23 } else { length },
            pitch,
            vowel,
            answer: !startled && previous == Job::Tend,
        })
    }

    pub(crate) fn duration(self) -> f32 {
        self.delay + self.length
    }

    /// Fraction through the sound and degree of opening. Hold closed on
    /// either side, including the gap between hearing and answering.
    pub(crate) fn envelope(self, age: f32) -> Option<(f32, f32)> {
        let u = (age - self.delay) / self.length;
        (0.0..1.).contains(&u).then(|| {
            // A working breath catches briefly before the replying vowel.
            // Keep the pause in the visible articulation too.
            let catch = if self.answer && self.length >= 0.34 {
                let split = (self.pitch - 144.) / 420. + 0.28;
                0.83 * (-305. * (u - split).powi(2)).exp()
            } else {
                0.
            };
            let accent = if self.startled {
                0.35
            } else if self.answer {
                -0.15
            } else {
                0.12
            };
            let shape = u + accent * u * (1. - u);
            (u, wave(shape * 0.5) * (1. - catch))
        })
    }
}

/// A damped pressure mode excited by both glottal pulses and aspirated air.
/// Parallel formants after Klatt, JASA 67 (1980), doi:10.1121/1.383940.
#[derive(Default, Clone, Copy)]
struct Resonance {
    pressure: f32,
    flow: f32,
}

impl Resonance {
    fn voice(&mut self, source: f32, hz: f32, width: f32) -> f32 {
        const RAD: f32 = std::f32::consts::TAU / RATE as f32;
        self.flow += RAD * (hz * (source - self.pressure) - width * self.flow);
        self.pressure += RAD * hz * self.flow;
        self.flow * (width / hz)
    }
}

#[derive(Default)]
pub(super) struct Foley {
    previous: Option<Resident>,
    step: Hit,
    ground: Surface,
    shoe: f32,
    burden: f32,
    work: Hit,
    thresh: Hit,
    remaining: Option<u16>,
    voice: Speech,
    stroke: u8,
    packing: bool,
}

/// Both residents ashore and the visiting sailor use their fitted register
/// and the very same vowel envelope as their moving lips.
#[derive(Default)]
pub(super) struct Speech {
    pub hit: Hit,
    pulse: f32,
    reply: ResidentVoice,
    effort: f32,
    throat: [Resonance; 3],
}

impl Foley {
    /// Foreground activity after distance and occlusion. A conversation on
    /// the other side of town must never change what the listener hears.
    pub(super) fn foreground(&self) -> f32 {
        self.voice
            .hit
            .presence()
            .max(0.56 * self.work.presence().max(self.thresh.presence()))
    }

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
    pub(super) fn observe(&mut self, map: &wire::Layout, npc: &Resident, pan: Stereo) {
        // Reset on leaving earshot. Rejoining an action midway must not
        // replay its onset. The server continues the job independently.
        if !npc.body.alive || npc.job == Job::Sleep || pan.0 + pan.1 < 0.02 {
            *self = Self::default();
            return;
        }
        self.voice.hit.pan.target = pan;
        self.work.pan.target = pan;
        self.step.pan.target = pan;
        self.thresh.pan.target = pan;
        let Some(old) = self.previous.replace(*npc) else {
            return;
        };
        if old.job != npc.job {
            self.remaining = None;
            if let Some(reply) = ResidentVoice::onset(npc.id as usize, old.job, npc.job) {
                let effort =
                    (old.load_kg as f32 / 20. + if old.body.moving { 0.2 } else { 0. }).min(1.);
                self.voice.start(reply, effort);
            }
            return;
        }
        // Contacts are at the planted feet and at the first tip of the can.
        // An unchanged packet or a long gap must not replay a previous gesture.
        let moved = (npc.phase - old.phase).rem_euclid(1.);
        let crossed = |mark: f32| moved < 0.25 && (npc.phase - mark).rem_euclid(1.) < moved;
        match npc.job {
            Job::Walk if npc.body.moving && (crossed(0.) || crossed(0.5)) => {
                self.ground = Surface::at(map, npc.body.pos);
                self.burden = (npc.load_kg as f32 / wire::harbor::MASS).clamp(0., 1.);
                let foot = u64::from(crossed(0.5));
                let wear = wire::stream(map.seed, 2 * npc.id as u64 + foot);
                self.shoe = (wear >> 40) as f32 / 8388608. - 1.;
                self.step.strike();
            }
            Job::Tend if crossed(0.30) => {
                // A resident at the counter is handling parcels even if their
                // home workshop normally has a potter's wheel or watering can.
                self.packing = wire::commerce::attendant(map.seed) == Some(npc.id as usize)
                    && npc.body.pos.dist(wire::commerce::site(map.seed).point) < 0.25;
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
            let t = t * (1.08 + 0.09 * self.shoe - 0.12 * self.burden);
            let heel = sole(self.ground, t, self.shoe, low, grit);
            let buckle = if id == 1 {
                0.012 * wave(t * 1748.) * (-33. * (t - 0.09).abs()).exp()
            } else {
                0.
            };
            (0.78 + 0.25 * self.burden) * heel + buckle
        });
        self.thresh.play(out, 0.52, |t| {
            let drag = 0.24 * grit * (-19. * (t - 0.11).abs()).exp();
            let crack = 0.20 * (wave(t * 1580.) + grit) * (-96. * (t - 0.158).abs()).exp();
            let settle = (0.23 * low + 0.06 * grit) * (-14. * (t - 0.26).abs()).exp();
            drag + crack + settle
        });
        self.work.play(out, 0.8, |t| {
            let variation = wave(self.stroke as f32 * 0.38197);
            if self.packing {
                // Tied cloth slides across the boards on the downstroke.
                let fold = (-21. * (t - 0.12).abs()).exp();
                let land = (-35. * (t - 0.24 - 0.02 * variation).abs()).exp();
                return 0.076 * grit * fold + (0.045 * wave(172. * t) + 0.12 * low) * land;
            }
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
        self.voice.play(out, low, grit);
    }
}

impl Speech {
    pub(super) fn start(&mut self, reply: ResidentVoice, effort: f32) {
        self.reply = reply;
        self.effort = effort;
        self.pulse = 0.;
        self.throat = [Resonance::default(); 3];
        self.hit.strike();
    }

    pub(super) fn play(&mut self, out: &mut Stereo, low: f32, grit: f32) {
        // Wordless replies stay brief enough to leave space for player speech.
        self.hit.play(out, self.reply.duration(), |age| {
            let Some((u, open)) = self.reply.envelope(age) else {
                return 0.;
            };
            let alarm = self.reply.startled;
            let [one, two] = self.reply.vowel;
            let contour = if alarm {
                1.32 + 0.23 * open - 0.43 * u
            } else if two < 1250. {
                0.9 + 0.16 * open - 0.12 * u
            } else if self.reply.answer {
                0.89 + 0.21 * open + 0.12 * wave(u * 1.6 + 0.13) - u * self.effort * 0.17
            } else {
                0.97 + 0.16 * wave(u * 0.82 - 0.31) + 0.08 * open
            };
            let hz = self.reply.pitch * (contour + 0.064 * self.effort + 0.027 * low);
            self.pulse = (self.pulse + hz / RATE as f32).fract();
            // A gradual opening and much faster closing supply harmonics.
            // Keep the pressure continuous through each change of vowel.
            let pulse = if self.pulse < 0.56 {
                0.16 * wave(self.pulse / 1.12)
            } else if self.pulse < 0.65 {
                -wave((self.pulse - 0.56) / 0.18)
            } else {
                0.
            };
            let bright = (self.reply.pitch - 156.) / 80.;
            let f1 = 290. + ((if alarm { 775. } else { one }) - 290.) * open;
            let f2 = 1150. + (two - 1150.) * (0.56 + 0.44 * open) + u * (two - 1490.) * 0.39;
            // Exhalation precedes voicing, particularly while carrying a load.
            let onset = (u / (0.17 + self.effort * 0.13)).min(1.);
            let air = if alarm { 0.34 } else { 0.11 } + self.effort * 0.08;
            let breath = air * grit * (1.4 - open + 2.6 * (1. - onset)) + 0.028 * low;
            let voice = pulse * (0.37 + 0.63 * open) * onset + breath;
            let vowel = 0.5 * self.throat[0].voice(voice, f1, 118.)
                + 0.30 * self.throat[1].voice(voice, f2, 151.)
                + 0.16 * self.throat[2].voice(voice, 2735. + bright * 300., 242.);
            open * (vowel + 0.032 * wave(self.pulse) * onset + 0.038 * breath)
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
    fn residents_strike_the_same_deck_and_stone_as_the_listener() {
        let map = wire::Layout::default();
        let render = |at, load, expected| {
            let mut layer = Foley::default();
            let mut r = local(Job::Walk, 0.48);
            let pan = Stereo(1., 1.);
            r.load_kg = load;
            r.body.pos = at;
            layer.observe(&map, &r, pan);
            r.phase = 0.52;
            layer.observe(&map, &r, pan);
            assert!(layer.step.active() && layer.ground == expected);
            std::array::from_fn::<_, 256, _>(|_| {
                let mut out = Stereo::default();
                layer.play(&mut out, 0.2, 0.1);
                out.0
            })
        };
        let site = wire::inlet::site(map.seed);
        let deck = render(site.bridge, 0, Surface::Planks);
        let stone = render(wire::terrain::town::well_side(map.seed), 0, Surface::Stone);
        assert_ne!(deck, stone);
        assert_ne!(deck, render(site.bridge, 10, Surface::Planks));
    }

    #[test]
    fn contact_follows_the_foot_and_can_including_cycle_wrap() {
        let mut layer = Foley::default();
        let pan = Stereo(1., 0.3);
        layer.observe(&wire::Layout::default(), &local(Job::Walk, 0.97), pan);
        assert!(!layer.step.active());
        layer.observe(&wire::Layout::default(), &local(Job::Walk, 0.01), pan);
        assert!(layer.step.active());
        layer.observe(&wire::Layout::default(), &local(Job::Tend, 0.29), pan);
        assert!(!layer.work.active());
        layer.observe(&wire::Layout::default(), &local(Job::Tend, 0.32), pan);
        layer.observe(&wire::Layout::default(), &local(Job::Tend, 0.32), pan);
        assert_eq!(layer.stroke, 1);
        layer.observe(
            &wire::Layout::default(),
            &local(Job::Tend, 0.32),
            Stereo::default(),
        );
        assert!(!layer.work.active());
    }

    #[test]
    fn the_last_resident_can_finish_a_reply_before_the_voice_goes_silent() {
        let id = wire::RESIDENTS - 1;
        let reply = ResidentVoice::onset(id, Job::Walk, Job::Greet).unwrap();
        let mut layer = Foley::default();
        let mut worker = local(Job::Walk, 0.7);
        worker.id = id as u8;
        let pan = Stereo(1., 1.);
        layer.observe(&wire::Layout::default(), &worker, pan);
        worker.job = Job::Greet;
        layer.observe(&wire::Layout::default(), &worker, pan);
        let mut last = 0.;
        for sample in 1..=RATE {
            let mut out = Stereo::default();
            layer.play(&mut out, 0., 0.);
            let age = sample as f32 / RATE as f32;
            if out.0.abs() > 1e-4 {
                assert!(reply.envelope(age).is_some());
                last = age;
            }
        }
        assert!(last > reply.duration() - 0.012, "reply cut off at {last}");
        assert!(!layer.voice.hit.active());
    }

    #[test]
    fn the_whole_cast_has_audible_bounded_replies_even_under_load() {
        for id in 0..wire::RESIDENTS {
            let mut unloaded = 0.;
            for (job, kg) in [(Job::Greet, 0), (Job::Greet, 16), (Job::Startled, 16)] {
                let mut pulse = Foley::default();
                let mut worker = local(Job::Walk, 0.2);
                worker.id = id as u8;
                worker.load_kg = kg;
                let pan = Stereo(1., 0.5);
                pulse.observe(&wire::Layout::default(), &worker, pan);
                worker.job = job;
                pulse.observe(&wire::Layout::default(), &worker, pan);
                let mut energy = 0.;
                let mut peak = 0_f32;
                for i in 0..RATE {
                    let mut out = Stereo::default();
                    let noise = (wire::stream(i as u64, 549) >> 40) as f32 / 8388608. - 1.;
                    pulse.play(&mut out, 0.06 * noise, noise);
                    peak = peak.max(out.0.abs());
                    energy += out.0.powi(2);
                }
                assert!(
                    peak < 0.44 && energy > 1.,
                    "voice {id} {job:?} at {kg}kg, peak {peak} energy {energy}"
                );
                if kg == 0 {
                    unloaded = energy;
                } else if job == Job::Greet {
                    assert_ne!(energy, unloaded);
                }
            }
        }
    }

    #[test]
    fn sleep_clears_work_and_voice_without_replaying_on_return() {
        let map = wire::Layout::default();
        let mut layer = Foley::default();
        let pan = Stereo(1., 1.);
        for (job, phase) in [(Job::Tend, 0.28), (Job::Tend, 0.31), (Job::Greet, 0.)] {
            layer.observe(&map, &local(job, phase), pan);
        }
        assert!(layer.work.active() && layer.voice.hit.active());
        layer.observe(&map, &local(Job::Sleep, 0.), pan);
        assert!(!layer.work.active() && !layer.voice.hit.active());
        layer.observe(&map, &local(Job::Greet, 0.21), pan);
        assert_eq!(layer.foreground(), 0.);
    }

    #[test]
    fn one_spatial_reply_per_greeting_and_no_sound_after_death() {
        let mut layer = Foley::default();
        let pan = Stereo(0.2, 1.);
        layer.observe(&wire::Layout::default(), &local(Job::Tend, 0.82), pan);
        layer.observe(&wire::Layout::default(), &local(Job::Greet, 0.02), pan);
        let mut energy = [0., 0.];
        for _ in 0..RATE {
            let mut out = Stereo::default();
            layer.play(&mut out, 0., 0.);
            energy[0] += out.0 * out.0;
            energy[1] += out.1 * out.1;
        }
        assert!(energy[1] > 10. * energy[0] && energy[1] > 1.);
        layer.observe(&wire::Layout::default(), &local(Job::Greet, 0.03), pan);
        assert!(!layer.voice.hit.active());
        layer.observe(&wire::Layout::default(), &local(Job::Startled, 0.01), pan);
        assert!(layer.voice.hit.active() && layer.voice.reply.startled);
        layer.observe(&wire::Layout::default(), &Resident::default(), pan);
        assert!(!layer.voice.hit.active());
    }
}
