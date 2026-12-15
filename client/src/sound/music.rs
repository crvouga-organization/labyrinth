//! The ensemble follows the listener. Positions change the next pulse,
//! while resolved events get an immediate answer on their own stave.
mod parts;
mod players;
#[cfg(test)]
mod tests;

use super::{DUSK, FRAMES, NIGHT, RATE, Stereo, View};
use parts::{Bar, HOME, MILL, PASSAGE, VILLAGE};
use players::{
    Note,
    Part::{self, *},
    Room,
};

#[derive(Clone, Copy, Default, PartialEq, Eq)]
enum Place {
    #[default]
    Village,
    Passage,
    Mill,
}

impl Place {
    fn follow(self, z: f32) -> Self {
        // Give the two thresholds a little hysteresis when pacing in a doorway.
        if z < 7.5 || (self == Self::Village && z < 8.5) {
            Self::Village
        } else if z > 25.5 || (self == Self::Mill && z > 24.5) {
            Self::Mill
        } else {
            Self::Passage
        }
    }
}

#[derive(Default)]
pub(super) struct Score {
    place: Place,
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
}

// Delay, part, key, gate time, amplitude, pan. Discovery asks the question
// above the wheel's E minor. Horns answer its last interval after the copper
// stop, and the reward finally resolves it to G with an octave of bells.
type Gesture = &'static [(f32, Part, u8, f32, f32, f32)];
const DISCOVERY: Gesture = &[
    (0., Harp, 64, 0.72, 0.090, -0.5),
    (0.10, Celesta, 71, 0.56, 0.071, -0.18),
    (0.22, Celesta, 76, 0.55, 0.072, 0.12),
    (0.44, Flute, 79, 0.43, 0.053, 0.31),
];
const LIFT: Gesture = &[
    (0.12, Horn, 59, 0.15, 0.096, -0.2),
    (0.14, Harp, 71, 0.18, 0.071, 0.3),
    (0.33, Horn, 64, 0.17, 0.092, -0.17),
    (0.36, Harp, 76, 0.17, 0.069, 0.23),
    (0.56, Horn, 67, 0.65, 0.089, -0.12),
    (0.56, Bow, 52, 0.69, 0.069, 0.4),
    (0.58, Bow, 59, 0.59, 0.047, -0.4),
    (0.60, Celesta, 79, 0.61, 0.062, 0.18),
];
const REWARD: Gesture = &[
    (0., Harp, 55, 0.8, 0.104, -0.37),
    (0.06, Harp, 62, 0.7, 0.087, -0.18),
    (0.15, Celesta, 67, 0.52, 0.075, 0.1),
    (0.25, Celesta, 71, 0.54, 0.072, 0.33),
    (0.37, Flute, 74, 0.29, 0.074, 0.1),
    (0.68, Flute, 76, 0.14, 0.070, 0.1),
    (0.85, Flute, 79, 0.79, 0.061, 0.1),
    (0.84, Bow, 55, 0.81, 0.068, -0.48),
    (0.88, Horn, 59, 0.65, 0.050, 0.36),
    (0.94, Celesta, 86, 0.96, 0.050, 0.52),
    (1.15, Celesta, 91, 0.85, 0.038, -0.32),
];

impl Score {
    pub fn follow(&mut self, z: f32, v: &View, prev: &View, first: bool) {
        let next = self.place.follow(z);
        let night = v.clock >= NIGHT;
        if next != self.place || night != self.night {
            self.pulse = 0;
            for note in &mut self.notes {
                note.release();
            }
            self.place = next;
            self.night = night;
        }
        self.dusk = v.clock >= DUSK;
        let arrival = next == Place::Mill && !self.entered;
        let lifted = v.gate == 1. && !self.opened;
        self.entered |= arrival || v.won;
        self.opened |= lifted;
        if first {
            // Leave two blocks of local ambience before the opening pickup.
            self.remaining = FRAMES * 2;
            self.gain = 0.65;
            self.backing = 1.;
        } else {
            if v.won && !prev.won {
                self.gesture(REWARD);
            } else if lifted {
                self.gesture(LIFT);
            } else if arrival {
                self.gesture(DISCOVERY);
            }
        }
        // Use replicated voice activity only. Do not touch the microphone.
        self.target = if v.wipe {
            0.15
        } else if v.players.iter().any(|p| p.online && p.voice > 0) {
            0.34
        } else if v.gate != prev.gate || v.scared || (self.dusk && !night) {
            0.65
        } else {
            1.
        };
    }

    fn gesture(&mut self, cue: Gesture) {
        // Several resolved events can arrive close together after a stall.
        // Let the tail of an earlier gesture ring under the next one.
        for &(delay, part, key, seconds, level, pan) in cue {
            self.answer.push(Note::new(
                part,
                key,
                seconds,
                Stereo::pan(level, pan),
                delay,
                pan,
            ));
        }
    }

    fn note(&mut self, part: Part, key: u8, length: f32, level: f32, pan: f32) {
        // Parallel minor in the village, a Phrygian second at the mill.
        let flat = self.night
            && match self.place {
                Place::Village => matches!(key % 12, 4 | 11),
                _ => key % 12 == 6,
            };
        let key = key - u8::from(flat);
        let variation = (self.pulse as f32 * 1.72 + key as f32 * 2.16 + pan).sin();
        let delay = 0.008 + variation * 0.006;
        let pan = Stereo::pan(level * (1. + variation * 0.054), pan);
        self.notes
            .push(Note::new(part, key, length, pan, delay, variation));
    }

    fn conduct(&mut self) {
        let step = self.pulse % 12;
        let measure = self.pulse / 12;
        let mill = self.place == Place::Mill;
        let hush = self.place == Place::Passage;
        let home = self.entered && self.place == Place::Village;
        let bars = match self.place {
            Place::Village => VILLAGE,
            Place::Passage => PASSAGE,
            Place::Mill => MILL,
        };
        let index = measure % bars.len();
        let reprise = measure / bars.len() % 2 == 1;
        let &Bar([bass, low, mid, top], melody) = if home && index < HOME.len() {
            &HOME[index]
        } else {
            &bars[index]
        };

        // Breathe across four bars. Ease into the cadence, then lean forward
        // again. The sixteenth clock stays independent of 30 Hz packets.
        let phrase = (measure % 4) as f32 + step as f32 / 12.;
        let lift = (std::f32::consts::PI * phrase / 4.).sin();
        let base = if hush {
            0.166
        } else if mill {
            0.119
        } else {
            0.126
        };
        let tempo = if self.night {
            1.22
        } else if self.dusk {
            1.09
        } else {
            1.
        };
        let unit = base * tempo * (1. - 0.035 * lift + 0.12 * (phrase - 3.2).max(0.));
        self.remaining = (unit * RATE as f32) as usize;
        let mut volume = 0.86 + 0.20 * lift;
        if hush {
            volume *= 0.48;
        }
        if self.night {
            volume *= 0.72;
        }

        let lead = match self.place {
            Place::Passage => {
                if self.entered {
                    Flute
                } else {
                    Reed
                }
            }
            Place::Mill => {
                if index < 4 || self.night {
                    Horn
                } else {
                    Reed
                }
            }
            Place::Village if self.night => Reed,
            Place::Village if (home || (4..8).contains(&index)) ^ reprise => Bow,
            _ => Flute,
        };
        for &(at, beats, pitch) in melody {
            if at as usize == step {
                let accent = if step.is_multiple_of(6) {
                    1.
                } else if beats == 1 {
                    0.72
                } else {
                    0.90
                };
                let length = beats as f32 * unit - if beats > 3 { 0.038 } else { 0.014 };
                let key = if self.night && !mill && pitch >= 59 {
                    pitch - 12
                } else {
                    pitch
                };
                self.note(lead, key, length, 0.079 * accent * volume, -0.13);
            }
        }

        if step == 0 {
            self.note(Bow, bass, unit * 10.7, 0.049 * volume, 0.25);
            self.note(Bow, mid, unit * 9.1, 0.029 * volume, -0.52);
            if !hush && !self.night {
                self.note(Harp, bass + 12, unit * 5., 0.055 * volume, -0.36);
            }
        }
        if hush || self.night {
            if step == 4 || (step == 9 && index.is_multiple_of(2)) {
                let key = if step == 4 { top + 12 } else { mid + 12 };
                self.note(Celesta, key, unit * 5., 0.044 * volume, 0.5);
            }
        } else {
            // Three turning pairs at the mill against the village's two
            // groups of three. Leave the last beat clear before a new phrase.
            let pattern = if mill {
                [low, mid, top, mid, low + 12, top]
            } else if home || reprise {
                [top, low, mid, top, low + 12, mid]
            } else {
                [low, mid, top, low, top, mid]
            };
            if step.is_multiple_of(2) && !(index % 4 == 3 && step >= 8) {
                let strong = if mill {
                    step.is_multiple_of(4)
                } else {
                    step == 6
                };
                let level = if strong { 0.058 } else { 0.043 };
                self.note(Harp, pattern[step / 2], unit * 4., level * volume, 0.48);
            }
            if step == 6 {
                self.note(Harp, low - 12, unit * 3., 0.052 * volume, -0.44);
            }
            // An inner voice moves against the tune. On the way home the
            // line passes to the flute, now above the fiddle.
            if !mill {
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
                    let (part, key) = if home { (Flute, key + 12) } else { (Horn, key) };
                    self.note(part, key, unit * duration, 0.031 * volume, 0.37);
                }
            }
        }
        self.pulse = (self.pulse + 1) % (bars.len() * 24);
    }

    pub fn render(&mut self, out: &mut [Stereo; FRAMES]) {
        let mut cues = [Stereo::default(); FRAMES];
        let backing = if self.answer.is_empty() { 1. } else { 0.31 };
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
            self.room.reflect(x);
        }
    }
}
