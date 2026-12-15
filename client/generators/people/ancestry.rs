//! One habitat per island. No random draws or occupation overrides.
use super::*;

#[derive(Clone, Copy, Debug)]
pub(super) enum Habitat {
    Grove,
    Reed,
    Crag,
}

impl Habitat {
    pub const ALL: [Self; HABITATS] = [Self::Grove, Self::Reed, Self::Crag];

    // Body pigment, raised growth, local cloth border.
    fn palette(self) -> (u32, u32, u32) {
        match self {
            Self::Grove => (0x98b476, 0xe4ba57, 0x275946),
            Self::Reed => (0x71b5b2, 0xf1a789, 0x355574),
            Self::Crag => (0xac91aa, 0xf3ce96, 0x773e38),
        }
    }

    pub fn pigment(self, original: u32) -> u32 {
        let warmth = (original >> 16) as f32 / 255.;
        tint(
            paint(self.palette().0, original, 0.16),
            0.72 + warmth * 0.42,
        )
    }

    pub fn contour(self, jaw: f32, y: f32) -> f32 {
        let malar = (-((y - 1.512) / 0.027).powi(2)).exp();
        match self {
            Self::Grove => 0.045 * malar - 0.105 * jaw,
            Self::Reed => 0.10 * malar - 0.027 * jaw,
            Self::Crag => 0.085 * jaw + 0.05 * (-((y - 1.572) / 0.023).powi(2)).exp(),
        }
    }

    // Cut into the fitted cloth itself. Leaf points, alternating reed
    // crossings, or stepped blocks of mineral-coloured tablet weaving.
    pub fn border(self, p: &mut Vec3, column: usize, row: usize, cloth: u32) -> u32 {
        let (_, light, dark) = self.palette();
        let (drop, pick) = match self {
            Self::Grove => ([0., 0.008, 0.026, 0.008][column % 4], column % 4 == 2),
            Self::Reed => (
                0.004 * (column % 2) as f32,
                (column + row).is_multiple_of(2),
            ),
            Self::Crag => (0.012 * ((column / 3) % 2) as f32, column % 6 < 3),
        };
        p.y -= drop * [1., 1., 0.8, 0.4, 0.][row];
        match row {
            0 => dark,
            1 if pick => light,
            1 => paint(dark, cloth, 0.4),
            2 if pick => paint(light, cloth, 0.45),
            3 if !pick => dark,
            _ => cloth,
        }
    }
}

const SIDES: usize = 10;
const RINGS: usize = 6;

impl Habitat {
    // Transverse sections from the temple to the outer rim. The same
    // sections set the cutting line of the cloth in the hat workshop.
    fn section(self, h: f32, cos: f32, i: usize) -> (Vec3, f32) {
        let t = i as f32 / (RINGS - 1) as f32;
        let (span, rise, radius, fold) = match self {
            Self::Grove => (
                0.108,
                0.094 * t * t,
                [0.028, 0.041, 0.040, 0.030, 0.015, 0.001][i],
                cos.max(0.).powi(12),
            ),
            Self::Reed => (
                0.094 - 0.016 * h.abs() + 0.006 * (h * TAU).cos(),
                0.022 * t,
                [0.028, 0.040, 0.045, 0.052, 0.060, 0.061][i],
                0.5 + 0.5 * (h * TAU).cos(),
            ),
            Self::Crag => (
                0.063,
                0.032 * t,
                [0.026, 0.040, 0.042, 0.033, 0.023, 0.002][i],
                h.max(0.),
            ),
        };
        let depth = [0.022, 0.021, 0.014, 0.011, 0.008, 0.001][i];
        let x = 0.107 + span * t;
        let y = 1.515 + rise + h * radius;
        // Corrugate both walls of the thin web together so its flutes
        // retain depth right to the rim without thickening the membrane.
        let flute = if matches!(self, Self::Reed) {
            0.012 * t * (fold - 0.5)
        } else {
            0.
        };
        let z = -0.004 - 0.034 * t * t + depth * cos * (1. + 0.55 * fold) + flute;
        (v(x, y, z), fold)
    }

    pub fn ear_top(self, reach: f32) -> f32 {
        let mut top = 0f32;
        for j in 0..SIDES {
            let (sin, cos) = (TAU * (j as f32 / SIDES as f32)).sin_cos();
            for i in 0..RINGS {
                let (q, _) = self.section(sin, cos, i);
                top = top.max(q.y);
                // Include both ends of the section crossing the cloth.
                if q.x >= reach {
                    break;
                }
            }
        }
        top
    }
}

pub(super) fn pinna(b: &mut Block, s: Cut, side: f32) {
    // A closed hood covers the entire ear and lobe. Omit the concealed
    // surface instead of letting an extended tip cut through the fabric.
    if matches!(s.hair, Cap::Hood) {
        return;
    }
    let (_, accent, _) = s.habitat.palette();
    b.patch(SIDES, RINGS, true, |u, i| {
        let (sin, cos) = (u * TAU).sin_cos();
        let h = -side * sin;
        let (q, fold) = s.habitat.section(h, cos, i);
        let t = i as f32 / (RINGS - 1) as f32;
        let color = paint(s.hide, accent, (0.12 + 0.65 * fold) * t + 0.2 * h);
        (
            v(side * q.x, q.y, q.z),
            tint(color, 0.79 + 0.23 * t + 0.12 * h),
            on(Head),
        )
    });
}
