//! A short open-mouth call, localised at the animal. A held pose, packet
//! repeat or joining halfway through a call must never retrigger the attack.
use super::{
    Ears, Stereo,
    synth::{Hit, wave},
};
use wire::{
    region,
    stock::{COUNT, Flock, Pose, SIZE},
};

#[derive(Default)]
pub(super) struct Voices {
    last: [Pose; COUNT],
    throats: [Hit; COUNT],
}

fn onset(last: &mut Pose, pose: Pose) -> bool {
    let previous = std::mem::replace(last, pose);
    pose == Pose::Bleat && !matches!(previous, Pose::Absent | Pose::Bleat)
}

impl Voices {
    pub(super) fn observe(&mut self, sheep: &Flock, ears: &Ears, head: f32) -> f32 {
        let mut foreground = 0_f32;
        for (i, ewe) in sheep.iter().enumerate() {
            let throat = &mut self.throats[i];
            let start = onset(&mut self.last[i], ewe.pose);
            if matches!(ewe.pose, Pose::Absent | Pose::Rest) {
                *throat = Hit::default();
            } else if start || throat.active() {
                let q = ewe.pos;
                let y = region::height(ears.map.seed, q.x, q.z) + 0.95 * SIZE[i];
                throat.pan.target = ears.elevated(q, 7., y - head);
                if start && throat.pan.target.0 + throat.pan.target.1 > 0. {
                    throat.strike();
                }
                foreground = foreground.max(throat.presence());
            }
        }
        foreground
    }

    pub(super) fn play(&mut self, out: &mut Stereo, breath: f32) {
        for (throat, size) in self.throats.iter_mut().zip(SIZE) {
            if throat.active() {
                let audible = throat.pan.audible();
                throat.play(
                    out,
                    0.6,
                    |t| {
                        if audible { bleat(t, size, breath) } else { 0. }
                    },
                );
            }
        }
    }
}

#[test]
fn only_a_near_awake_flock_can_make_space_in_the_music() {
    let map = wire::Layout::default();
    let q = wire::haven::site(map.seed).farm;
    let mut ears = Ears {
        map: &map,
        pos: q,
        right: wire::p(1., 0.),
        gate: 0.,
        doors: Default::default(),
        wickets: Default::default(),
        lock: Default::default(),
    };
    let head = region::height(map.seed, q.x, q.z) + 1.6;
    for quiet in [Pose::Rest, Pose::Absent] {
        let mut voices = Voices::default();
        let mut flock = Flock::default();
        flock[0].pos = q;
        flock[0].pose = Pose::Stand;
        voices.observe(&flock, &ears, head);
        flock[0].pose = Pose::Bleat;
        ears.pos = q + wire::p(60., 0.);
        assert_eq!(voices.observe(&flock, &ears, head), 0.);
        ears.pos = q;
        assert_eq!(voices.observe(&flock, &ears, head), 0.);
        flock[0].pose = Pose::Stand;
        voices.observe(&flock, &ears, head);
        flock[0].pose = Pose::Bleat;
        assert!(voices.observe(&flock, &ears, head) > 0.);
        flock[0].pose = quiet;
        assert_eq!(voices.observe(&flock, &ears, head), 0.);
        assert!(!voices.throats[0].active());
    }
}

#[test]
fn entering_a_call_midway_and_repeating_a_packet_never_trigger_attacks() {
    let mut last = Pose::Absent;
    assert!(!onset(&mut last, Pose::Bleat));
    assert!(!onset(&mut last, Pose::Stand));
    assert!(onset(&mut last, Pose::Bleat));
    assert!(!onset(&mut last, Pose::Bleat));
    assert!(!onset(&mut last, Pose::Walk));
    assert!(onset(&mut last, Pose::Bleat));
}

fn bleat(t: f32, size: f32, breath: f32) -> f32 {
    // The throat opens quickly, then the pitch and nasal resonance fall
    // together as air runs out. Formants are harmonics of a single glottis.
    let wobble = wave(t * 10.4 / size);
    let phase = (182. * t + 56. * t * t - 103. * t * t * t + 0.095 * wobble) / size;
    let open = (t * 15.).min(1.) * ((0.6 - t) * 4.2).clamp(0., 1.);
    let source = 0.29 * wave(phase) + 0.38 * wave(2. * phase) + 0.23 * wave(3. * phase);
    let nasal = 0.27 * wave(4. * phase) + 0.18 * wave(6. * phase) + 0.10 * wave(9. * phase);
    0.14 * open * (0.91 + 0.09 * wobble) * (source + nasal * open + 0.16 * breath)
}

#[test]
fn calls_release_to_silence_and_use_distinct_throats() {
    let mut energy = [0.; COUNT];
    for (i, size) in SIZE.into_iter().enumerate() {
        assert_eq!(bleat(0., size, 1.), 0.);
        assert_eq!(bleat(0.6, size, 1.), 0.);
        for frame in 0..super::RATE * 3 / 5 {
            let sample = bleat(frame as f32 / super::RATE as f32, size, 0.);
            assert!(sample.abs() < 0.22);
            energy[i] += sample * sample;
        }
        assert!(energy[i] > 1.);
    }
    assert!(energy.windows(2).all(|pair| pair[0] != pair[1]));
}
