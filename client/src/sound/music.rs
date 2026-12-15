//! The ensemble follows the listener. Positions change the next pulse,
//! while resolved events get an immediate answer on their own stave.
mod parts;
mod players;
#[cfg(test)]
mod tests;

use super::{DUSK, FRAMES, NIGHT, RATE, Stereo, Surroundings, View};
use parts::{Bar, FIELD, FOREST, HOME, INWARD, OUTWARD, Phrase, VILLAGE};
use players::{
    Note,
    Part::{self, *},
    Room,
};
use wire::biome::People;

#[derive(Clone, Copy, Default, PartialEq, Eq)]
enum Place {
    #[default]
    Village,
    Field,
    Forest,
}

const PULSE_SECONDS: f32 = 0.25;

impl Place {
    fn follow(self, here: Surroundings) -> Self {
        // Leave warmth behind at the last house. Give the darker side
        // of each threshold half a metre of grace on the way back.
        if here.interior >= 0. || (self == Self::Forest && here.interior > -0.5) {
            Self::Forest
        } else if here.village >= 0.5 || (self == Self::Village && here.village >= 0.) {
            Self::Village
        } else {
            Self::Field
        }
    }
}

#[derive(Default)]
pub(super) struct Score {
    place: Place,
    people: Option<People>,
    abandoned: bool,
    rain: f32,
    shadow: f32,
    entered: bool,
    opened: bool,
    night: bool,
    dusk: bool,
    pulse: usize,
    remaining: usize,
    notes: Vec<Note>,
    answer: Vec<Note>,
    room: Room,
    gain: f32,
    target: f32,
    backing: f32,
    foreground: f32,
    space: f32,
}

// First foot under the roof, first full lift, treasure. The bronze
// answers the copper stop a beat late. Taking the prize leaves a
// tritone under a falling semitone, with no major resolution.
const THRESHOLD: Phrase = &[
    (0, Drum, 26, 1.36, 0.105, -0.07),
    (1, Gong, 38, 3.7, 0.081, 0.34),
    (3, Harmonic, 56, 2.38, 0.036, -0.49),
    (5, Wire, 63, 1.21, 0.046, 0.39),
    (7, Wire, 63, 0.94, 0.016, -0.62),
    (9, Wire, 62, 1.48, 0.038, 0.24),
];
const LIFT: Phrase = &[
    (1, Gong, 32, 3.56, 0.093, -0.32),
    (2, Viol, 38, 2.31, 0.071, 0.19),
    (5, Choir, 51, 1.24, 0.047, -0.25),
];
// Echo the two struck bronze modes of the ratchet. The minor second
// closes on an exposed tritone. No bearing or destination in the stereo field.
const CATCH: Phrase = &[
    (1, Gong, 38, 3.86, 0.088, -0.08),
    (2, Harmonic, 63, 1.08, 0.044, 0.13),
    (3, Viol, 44, 3.10, 0.067, 0.06),
    (4, Choir, 62, 2.74, 0.052, -0.12),
    (6, Wire, 56, 1.56, 0.028, 0.02),
];
const TREASURE: Phrase = &[
    (0, Gong, 50, 3.58, 0.068, -0.39),
    (0, Wire, 68, 1.63, 0.054, 0.38),
    (1, Choir, 63, 1.13, 0.046, 0.26),
    (2, Wire, 68, 1.22, 0.017, -0.55),
    (3, Viol, 32, 3.62, 0.072, -0.21),
    (5, Choir, 62, 2.37, 0.051, 0.18),
    (6, Drum, 26, 1.65, 0.097, 0.09),
    (8, Harmonic, 68, 2.98, 0.026, 0.52),
];
// The two opening voices finally agree on D beyond the last stone.
// Leave a breath before the upper voice, then let the landscape take over.
const HOMECOMING: Phrase = &[
    (0, Viol, 38, 3.50, 0.074, -0.21),
    (0, Harmonic, 57, 3.72, 0.043, 0.34),
    (4, Choir, 62, 3.28, 0.058, -0.19),
    (6, Wire, 69, 1.87, 0.031, 0.16),
    (9, Harmonic, 74, 3.08, 0.034, 0.45),
];

impl Score {
    pub(super) fn settlement(&mut self, people: People, abandoned: bool, rain: f32) {
        self.people = Some(people);
        self.abandoned = abandoned;
        self.rain = rain;
    }

    pub fn follow(&mut self, here: Surroundings, v: &View, prev: &View, first: bool) {
        let next = self.place.follow(here);
        self.shadow = (1. - here.wall / 112.).clamp(0., 1.);
        let night = v.clock >= NIGHT;
        if next != self.place || (next == Place::Village && night != self.night) {
            self.pulse = 0;
            self.foreground = 0.;
            self.space = 0.;
            for note in &mut self.notes {
                note.release();
            }
            self.place = next;
        }
        self.night = night;
        self.dusk = v.clock >= DUSK;
        let arrival = next == Place::Forest && !self.entered;
        let lifted = v.gate == 1. && !self.opened;
        self.entered |= arrival;
        self.opened |= lifted;
        if first {
            // Leave two blocks of local ambience before the opening pickup.
            self.remaining = FRAMES * 2;
            self.gain = 0.65;
            self.backing = 1.;
        } else if v.won && !prev.won {
            self.gesture(HOMECOMING);
        } else if next == Place::Forest {
            if here.gallery && v.found && !prev.found {
                self.gesture(TREASURE);
            } else if here.gallery && lifted {
                self.gesture(LIFT);
            } else if arrival {
                self.gesture(THRESHOLD);
            }
        }
        // Use replicated voice activity only. Do not touch the microphone.
        self.target = if v.wipe {
            0.15
        } else if v.players.iter().any(|p| p.online && p.voice > 0) {
            0.34
        } else if (here.gallery && (v.gate != prev.gate || v.scared)) || (self.dusk && !night) {
            0.65
        } else {
            1.
        };
        // Leave the air to the wind in open country. The low strings take
        // over as the listener comes under the wall, even on the far side.
        self.target *= match next {
            Place::Village => 0.22 + 0.78 * (here.village / 6.).clamp(0., 1.),
            Place::Field => 0.22 + 0.78 * self.shadow,
            Place::Forest => 1.,
        };
    }

    // A reply gets an immediate, smooth dip in the accompaniment. Hold
    // the loudest local sound until the next bar to inform its voicing.
    pub(super) fn listen(&mut self, foreground: f32) {
        if self.place != Place::Forest {
            self.target *= 1. - 0.46 * foreground;
        }
        if self.place == Place::Village {
            self.foreground = self.foreground.max(foreground);
        }
    }

    fn gesture(&mut self, cue: Phrase) {
        self.answer_at(cue, 1.);
    }

    pub(super) fn caught(&mut self, audible: f32) {
        if audible > 0. {
            self.answer_at(CATCH, audible);
        }
    }

    fn answer_at(&mut self, cue: Phrase, gain: f32) {
        // Several resolved events can arrive close together after a stall.
        // Let the tail of an earlier gesture ring under the next one.
        for &(delay, part, key, seconds, level, pan) in cue {
            self.answer.push(Note::new(
                part,
                key,
                seconds,
                Stereo::pan(level * gain, pan),
                delay as f32 * PULSE_SECONDS,
                pan,
            ));
        }
    }

    fn note(&mut self, part: Part, key: u8, length: f32, level: f32, pan: f32) {
        let flat = self.place == Place::Village && self.night && matches!(key % 12, 4 | 11);
        let key = key - u8::from(flat);
        let variation = (self.pulse as f32 * 1.72 + key as f32 * 2.16 + pan).sin();
        let delay = 0.008 + variation * 0.006;
        let pan = Stereo::pan(level * (1. + variation * 0.054), pan);
        self.notes
            .push(Note::new(part, key, length, pan, delay, variation));
    }

    fn conduct(&mut self) {
        let tempo = if self.night {
            1.22
        } else if self.dusk {
            1.09
        } else {
            1.
        };
        if self.place == Place::Village {
            self.village(tempo);
            self.pulse = (self.pulse + 1) % (VILLAGE.len() * 24);
        } else {
            self.remaining = (PULSE_SECONDS * tempo * RATE as f32) as usize;
            let length = if self.place == Place::Field {
                self.phrase(if self.entered { INWARD } else { OUTWARD }, tempo);
                self.phrase(FIELD, tempo);
                192
            } else {
                self.phrase(FOREST, tempo);
                296
            };
            self.pulse = (self.pulse + 1) % length;
        }
    }

    fn phrase(&mut self, phrase: Phrase, tempo: f32) {
        for &(at, part, key, length, level, pan) in phrase {
            if self.pulse == at as usize {
                // The high, exposed line recedes as the mass overhead
                // grows. Near the mill the distant drum is barely there.
                let weight = match part {
                    Viol => 0.56 + 0.44 * self.shadow,
                    Drum | Gong => 0.12 + 0.88 * self.shadow,
                    Harmonic => 1.18 - 0.18 * self.shadow,
                    _ => 1.,
                };
                self.note(part, key, length * tempo, level * weight, pan);
            }
        }
    }

    fn village(&mut self, tempo: f32) {
        let step = self.pulse % 12;
        let measure = self.pulse / 12;
        let home = self.entered;
        let index = measure % VILLAGE.len();
        let reprise = measure >= VILLAGE.len();
        if step == 0 {
            // Keep the opening call recognizable. On its return, busy
            // streets give the lead to the harp and low answering strings.
            self.space = if reprise {
                (self.foreground * 1.65).min(1.)
            } else {
                0.34 * self.foreground
            };
            self.foreground *= 0.68;
        }
        let &Bar([bass, low, mid, top], melody) = if home && index < HOME.len() {
            &HOME[index]
        } else {
            &VILLAGE[index]
        };

        // Breathe across four bars. Ease into the cadence, then lean forward
        // again. The sixteenth clock stays independent of 30 Hz packets.
        let phrase = (measure % 4) as f32 + step as f32 / 12.;
        let lift = (std::f32::consts::PI * phrase / 4.).sin();
        let unit = 0.126 * tempo * (1. - 0.035 * lift + 0.12 * (phrase - 3.2).max(0.));
        self.remaining = (unit * RATE as f32) as usize;
        let mut volume = 0.86 + 0.20 * lift;
        if self.night {
            volume *= 0.72;
        }

        // The local instrument makers keep the same tune and pulse. A
        // hollow wood flute, cane reed or open horn carries the first call.
        // In rain, leave the brighter attacks shorter and further back.
        let (call, answer, pluck, evening) = match self.people.unwrap_or(People::Linden) {
            People::Linden => (Flute, Bow, Harp, Reed),
            People::Nacre => (Reed, Flute, Harp, Bow),
            People::Flint => (Horn, Bow, Celesta, Horn),
        };
        let bright = volume * (1. - 0.38 * self.rain);
        if self.abandoned {
            // All that remains in empty streets is the bass and an
            // occasional fragment in the old workshop's timbre.
            if step == 0 {
                self.note(Bow, bass, unit * 9., 0.034 * volume, 0.25);
            } else if step == 6 && index.is_multiple_of(2) {
                self.note(pluck, mid, unit * 4., 0.029 * bright, -0.36);
            }
            return;
        }
        let lead = if self.night {
            evening
        } else if (home || (4..8).contains(&index)) ^ reprise {
            answer
        } else {
            call
        };
        for &(at, beats, pitch) in melody {
            if at as usize == step && self.space < 0.95 {
                let accent = if step.is_multiple_of(6) {
                    1.
                } else if beats == 1 {
                    0.72
                } else {
                    0.90
                };
                let length = beats as f32 * unit - if beats > 3 { 0.038 } else { 0.014 };
                let key = if self.night && pitch >= 59 {
                    pitch - 12
                } else {
                    pitch
                };
                let breath = 1. - self.space;
                self.note(
                    lead,
                    key,
                    length * (1. - 0.16 * self.rain),
                    0.079 * accent * volume * breath,
                    -0.13,
                );
            }
        }

        if step == 0 {
            let bed = volume * (1. - 0.52 * self.space);
            self.note(Bow, bass, unit * 10.7, 0.049 * bed, 0.25);
            self.note(Bow, mid, unit * 9.1, 0.029 * bed, -0.52);
            if !self.night {
                self.note(pluck, bass + 12, unit * 5., 0.055 * bright, -0.36);
            }
        }
        if self.night {
            if step == 4 || (step == 9 && index.is_multiple_of(2)) {
                let key = if step == 4 { top + 12 } else { mid + 12 };
                self.note(Celesta, key, unit * 5., 0.044 * bright, 0.5);
            }
        } else {
            let pattern = if home || reprise {
                [top, low, mid, top, low + 12, mid]
            } else {
                [low, mid, top, low, top, mid]
            };
            if step.is_multiple_of(2)
                && !(index % 4 == 3 && step >= 8)
                && (self.space < 0.65 || step.is_multiple_of(6))
            {
                let level = if step == 6 { 0.058 } else { 0.043 };
                self.note(pluck, pattern[step / 2], unit * 4., level * bright, 0.48);
            }
            if step == 6 {
                self.note(pluck, low - 12, unit * 3., 0.052 * bright, -0.44);
            }
            // An inner voice moves against the tune. On the way home the
            // line returns to the first player, now above the response.
            let reply = match (index % 4, step) {
                (0, 6) => Some((mid, 5.)),
                (1, 0) => Some((top, 4.)),
                (1, 4) => Some((mid, 6.)),
                (2, 6) => Some((low, 3.)),
                (2, 9) => Some((mid, 3.)),
                (3, 0) => Some((top, 7.)),
                _ => None,
            };
            if let Some((key, duration)) = reply {
                let (part, key) = if home { (call, key + 12) } else { (Horn, key) };
                self.note(
                    part,
                    key,
                    unit * duration,
                    0.031 * volume * (1. - 0.53 * self.space),
                    0.37,
                );
            }
        }
    }

    pub fn render(&mut self, out: &mut [Stereo; FRAMES]) {
        let mut cues = [Stereo::default(); FRAMES];
        let backing = if self.answer.is_empty() { 1. } else { 0.52 };
        self.answer.retain_mut(|n| n.play(&mut cues));
        let mut offset = 0;
        while offset < out.len() {
            if self.remaining == 0 {
                self.conduct();
            }
            let end = (offset + self.remaining).min(out.len());
            self.notes.retain_mut(|n| n.play(&mut out[offset..end]));
            self.remaining -= end - offset;
            offset = end;
        }
        for (x, cue) in out.iter_mut().zip(cues) {
            self.gain += (self.target - self.gain)
                * if self.gain > self.target {
                    0.0006
                } else {
                    0.00012
                };
            self.backing += (backing - self.backing)
                * if self.backing > backing {
                    0.001
                } else {
                    0.0001
                };
            x.0 = (x.0 * self.backing + cue.0) * self.gain;
            x.1 = (x.1 * self.backing + cue.1) * self.gain;
            self.room.reflect(x, self.shadow);
        }
    }
}
