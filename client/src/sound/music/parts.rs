//! "The Last Cottage", in 6/8. The tune starts by vaulting D–G–B, then
//! folds back by step. Beyond the mill the third note goes awry.
use super::players::Part::{self, *};

// C4 = 60. Voicings run from the cello up to the top harp string. Each
// melody entry gives the attack and length in sixteenths, then the pitch.
pub(super) struct Bar(pub [u8; 4], pub &'static [(u8, u8, u8)]);

#[rustfmt::skip]
pub(super) const VILLAGE: &[Bar] = &[
    Bar([43, 50, 59, 62], &[(0, 2, 62), (2, 3, 67), (5, 1, 71), (6, 4, 69), (10, 2, 67)]),
    Bar([40, 52, 59, 67], &[(0, 5, 76), (6, 2, 74), (8, 2, 71), (10, 2, 67)]),
    Bar([36, 55, 60, 64], &[(0, 3, 69), (3, 1, 71), (4, 2, 72), (6, 3, 67), (9, 3, 64)]),
    Bar([38, 57, 60, 66], &[(0, 2, 62), (2, 2, 64), (4, 2, 67), (6, 4, 66)]),
    // Second asking. A different bass under the same leap.
    Bar([47, 55, 59, 62], &[(0, 2, 62), (2, 3, 67), (5, 1, 71), (6, 3, 69), (9, 1, 71), (10, 2, 74)]),
    Bar([48, 55, 60, 64], &[(0, 5, 76), (5, 1, 74), (6, 3, 72), (9, 3, 71)]),
    Bar([38, 50, 57, 62], &[(0, 3, 69), (3, 1, 67), (4, 2, 66), (6, 2, 64), (8, 4, 66)]),
    Bar([43, 50, 59, 62], &[(0, 8, 67), (10, 2, 71)]),
    // Up the hill. The flute answers the strings an octave above the opening.
    Bar([45, 52, 60, 64], &[(0, 4, 72), (4, 2, 76), (6, 3, 79), (9, 1, 78), (10, 2, 76)]),
    Bar([42, 54, 57, 62], &[(0, 3, 74), (3, 1, 76), (4, 2, 74), (6, 4, 69)]),
    Bar([43, 55, 59, 62], &[(0, 2, 67), (2, 3, 71), (5, 1, 74), (6, 2, 79), (8, 2, 78), (10, 2, 74)]),
    Bar([40, 52, 59, 67], &[(0, 7, 76), (8, 2, 71), (10, 2, 67)]),
    // Borrow the minor subdominant for one bar before the last cadence.
    Bar([36, 55, 60, 64], &[(0, 2, 64), (2, 3, 69), (5, 1, 72), (6, 4, 71), (10, 2, 69)]),
    Bar([39, 51, 55, 60], &[(0, 5, 67), (6, 2, 72), (8, 2, 70), (10, 2, 67)]),
    Bar([38, 50, 57, 60], &[(0, 3, 69), (3, 1, 71), (4, 2, 69), (6, 3, 66), (9, 3, 62)]),
    Bar([43, 50, 59, 62], &[(0, 9, 67)]),
];

// The wheel's bass carries the homeward variation. Answer the first call
// with a high held D instead of the falling A, opening into G over B.
#[rustfmt::skip]
pub(super) const HOME: &[Bar] = &[
    Bar([40, 52, 59, 67], &[(0, 2, 62), (2, 3, 67), (5, 1, 71), (6, 5, 74)]),
    Bar([48, 55, 60, 64], &[(0, 3, 76), (3, 1, 74), (4, 2, 72), (6, 3, 71), (9, 3, 69)]),
    Bar([47, 55, 59, 62], &[(0, 2, 67), (2, 3, 71), (5, 1, 74), (6, 4, 79), (10, 2, 76)]),
    Bar([38, 54, 57, 62], &[(0, 7, 74), (8, 2, 69), (10, 2, 66)]),
];

// "The Roof of Leaves". Attacks in quarter seconds, instrument, MIDI
// key, held seconds, level and pan. Long releases overlap the rests.
// The field's bare D–G is still the cottage call. A flat ninth over G
// takes the place of B. On the way back the voices unwind it in reverse.
pub(super) type Phrase = &'static [(u16, Part, u8, f32, f32, f32)];

pub(super) const OUTWARD: Phrase = &[
    (2, Choir, 50, 1.42, 0.046, -0.25),
    (8, Choir, 55, 2.34, 0.048, -0.19),
    (17, Harmonic, 68, 2.61, 0.032, 0.53),
    (24, Choir, 56, 1.8, 0.038, 0.14),
    (31, Choir, 55, 1.13, 0.039, 0.19),
    (36, Choir, 51, 2.36, 0.033, 0.32),
];
pub(super) const INWARD: Phrase = &[
    (0, Harmonic, 68, 2.62, 0.03, 0.47),
    (8, Choir, 55, 1.85, 0.038, 0.15),
    (15, Choir, 50, 2.76, 0.044, -0.26),
    (25, Harmonic, 62, 2.58, 0.032, -0.62),
    (34, Choir, 57, 1.43, 0.039, -0.14),
    (39, Choir, 55, 2.1, 0.046, -0.19),
];

pub(super) const FIELD: Phrase = &[
    (0, Viol, 43, 4.77, 0.054, 0.26),
    (5, Harmonic, 74, 2.16, 0.021, -0.56),
    (15, Viol, 38, 4.25, 0.066, -0.21),
    (22, Viol, 44, 1.86, 0.035, 0.45),
    (32, Gong, 38, 3.51, 0.054, -0.56),
    (34, Viol, 39, 3.84, 0.052, 0.32),
    (36, Wire, 51, 1.87, 0.036, 0.43),
    (43, Harmonic, 62, 3.42, 0.021, -0.42),
    // Let the gusts take the foreground. A second call, lower and
    // delayed, with the scraped overtone hanging in the other ear.
    (61, Viol, 36, 5.27, 0.051, 0.24),
    (66, Choir, 50, 1.77, 0.044, -0.36),
    (72, Choir, 51, 1.66, 0.042, -0.29),
    (76, Harmonic, 67, 4.05, 0.025, 0.61),
    (79, Choir, 48, 2.22, 0.039, -0.25),
    (81, Viol, 32, 4.16, 0.059, -0.14),
    (91, Viol, 35, 2.94, 0.036, 0.28),
    (102, Drum, 31, 1.24, 0.072, 0.13),
    (102, Wire, 56, 1.21, 0.03, -0.43),
    (104, Viol, 38, 5.19, 0.062, 0.03),
    (111, Harmonic, 63, 2.82, 0.024, -0.68),
    (118, Harmonic, 62, 3.73, 0.027, 0.43),
    (133, Choir, 50, 2.38, 0.036, -0.19),
    (141, Choir, 44, 2.82, 0.04, -0.26),
    (142, Viol, 39, 4.03, 0.055, 0.25),
    (155, Harmonic, 74, 2.97, 0.017, 0.58),
    (165, Viol, 38, 4.27, 0.049, -0.41),
];

// Under the roof, D and A-flat trade the bass. The upper melody
// keeps trying to return to D from a semitone above. An unpaired
// skin stroke breaks each long answer at a different distance.
pub(super) const FOREST: Phrase = &[
    (0, Viol, 38, 5.82, 0.068, -0.16),
    (1, Viol, 45, 3.95, 0.043, 0.42),
    (6, Harmonic, 63, 3.82, 0.024, -0.54),
    (13, Choir, 51, 2.15, 0.044, 0.26),
    (21, Choir, 50, 3.37, 0.051, 0.19),
    (22, Viol, 32, 3.66, 0.068, -0.17),
    (26, Drum, 29, 1.49, 0.09, -0.12),
    (26, Wire, 56, 2.13, 0.037, -0.33),
    (32, Viol, 39, 2.51, 0.046, 0.34),
    (34, Wire, 50, 1.66, 0.035, -0.14),
    (36, Harmonic, 68, 3.26, 0.024, 0.68),
    (44, Gong, 38, 3.94, 0.062, -0.38),
    (45, Viol, 38, 3.48, 0.054, 0.23),
    (52, Choir, 44, 2.53, 0.034, -0.22),
    // A second singer answers across the empty fifth.
    (69, Viol, 31, 6.59, 0.069, -0.26),
    (70, Choir, 55, 1.86, 0.044, -0.13),
    (77, Choir, 56, 1.14, 0.042, -0.17),
    (81, Choir, 50, 2.25, 0.046, -0.22),
    (82, Harmonic, 62, 3.76, 0.022, 0.44),
    (89, Choir, 49, 2.84, 0.041, 0.34),
    (93, Viol, 34, 3.89, 0.05, 0.21),
    (94, Wire, 63, 1.84, 0.033, -0.49),
    (96, Wire, 63, 1.2, 0.012, 0.55),
    (99, Choir, 48, 2.23, 0.039, 0.38),
    (101, Wire, 62, 1.51, 0.038, -0.33),
    (104, Drum, 32, 1.1, 0.063, -0.2),
    (109, Drum, 26, 1.32, 0.092, 0.14),
    (109, Viol, 38, 5.4, 0.074, -0.16),
    (112, Viol, 44, 3.58, 0.041, 0.35),
    (118, Harmonic, 75, 3.41, 0.018, -0.55),
    (128, Harmonic, 74, 2.35, 0.017, -0.53),
    // A clearing. Hold back the bass until after the high call.
    (146, Harmonic, 68, 2.96, 0.026, 0.52),
    (154, Choir, 55, 3.11, 0.043, -0.31),
    (161, Gong, 32, 4.12, 0.074, 0.3),
    (162, Viol, 32, 4.93, 0.059, -0.11),
    (165, Choir, 50, 2.17, 0.037, -0.26),
    (171, Wire, 56, 1.53, 0.035, 0.56),
    (173, Wire, 56, 1.11, 0.014, -0.42),
    (176, Wire, 50, 1.88, 0.033, 0.26),
    (176, Viol, 39, 4.85, 0.062, 0.17),
    (181, Choir, 51, 1.36, 0.041, 0.31),
    (186, Choir, 50, 2.67, 0.043, 0.34),
    (193, Viol, 35, 2.25, 0.039, -0.37),
    (199, Drum, 26, 1.65, 0.095, 0.04),
    (200, Viol, 38, 5.37, 0.078, -0.09),
    (206, Viol, 45, 2.38, 0.046, 0.39),
    (213, Harmonic, 63, 3.99, 0.021, -0.54),
    // The last phrase evades the cadence, leaving only the bow.
    (234, Viol, 36, 5.91, 0.054, 0.24),
    (237, Choir, 48, 1.6, 0.041, 0.31),
    (243, Choir, 44, 1.43, 0.041, 0.25),
    (248, Choir, 43, 3.24, 0.045, 0.21),
    (252, Viol, 30, 5.68, 0.061, -0.25),
    (257, Harmonic, 62, 4.07, 0.023, 0.63),
    (268, Viol, 39, 3.26, 0.047, 0.19),
    (278, Viol, 44, 2.61, 0.038, -0.37),
];
