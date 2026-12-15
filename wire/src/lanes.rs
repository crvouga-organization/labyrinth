//! District walking fields. The workshop traverses the street network once
//! per destination. At runtime each pedestrian reads the grade-aware direction
//! at their own feet and decides whether to follow it, yield or stop.
use crate::{P, harbor, p, region, valley::PAGES};

pub const MARKET: usize = 0;
pub const WELL: usize = 1;
pub const MILL: usize = 2;
pub const QUAY: usize = 3;
pub const INN: usize = 4;
pub const SILL: usize = 5;
pub const SHORE: usize = 6;
pub const LIGHT: usize = 7;
pub const GARDEN: usize = 8;
pub const HOMES: usize = 9;
pub const HOUSEHOLDS: usize = 12;
pub const GOALS: usize = HOMES + HOUSEHOLDS;

pub const STEP: f32 = crate::terrain::SPACING;
pub const WIDTH: usize = (2. * crate::terrain::BANK / STEP) as usize + 1;
pub const DEPTH: usize =
    ((region::MILL_END - (harbor::PIER.center.z - harbor::PIER.half.z)) / STEP) as usize + 1;
pub const CELLS: usize = WIDTH * DEPTH;
pub const STOP: u8 = 8;
pub const BLOCKED: u8 = 15;
pub const DIRECTIONS: [(i32, i32); 8] = [
    (1, 0),
    (0, 1),
    (-1, 0),
    (0, -1),
    (1, 1),
    (-1, 1),
    (-1, -1),
    (1, -1),
];

const BYTES: usize = CELLS.div_ceil(2);
const FIELDS: usize = GOALS * (2 + BYTES);
pub const TRAIL_LIMIT: usize = 512;
pub const PAGE: usize = FIELDS + 4 + TRAIL_LIMIT * 4;
pub const MAGIC: &[u8; 8] = b"MILLd001";
const BUNDLED: &[u8] = include_bytes!("../../content/current/lanes.pack");

pub fn cell(at: P) -> Option<usize> {
    let x = ((at.x + crate::terrain::BANK) / STEP).round() as i32;
    let z = ((region::MILL_END - at.z) / STEP).round() as i32;
    if x >= 0 && z >= 0 && x < WIDTH as i32 && z < DEPTH as i32 {
        Some(z as usize * WIDTH + x as usize)
    } else {
        None
    }
}

pub fn position(i: usize) -> P {
    p(
        (i % WIDTH) as f32 * STEP - crate::terrain::BANK,
        region::MILL_END - (i / WIDTH) as f32 * STEP,
    )
}

pub fn neighbour(i: usize, (dx, dz): (i32, i32)) -> Option<usize> {
    let x = i % WIDTH;
    let z = i / WIDTH;
    let x = x.checked_add_signed(dx as isize)?;
    let z = z.checked_add_signed(dz as isize)?;
    (x < WIDTH && z < DEPTH).then_some(z * WIDTH + x)
}

#[derive(Clone, Copy)]
pub struct Streets<'a>(pub &'a [u8]);

pub fn streets(seed: u64) -> Streets<'static> {
    static CHECKED: std::sync::OnceLock<()> = std::sync::OnceLock::new();
    CHECKED.get_or_init(|| {
        let data = crate::content::read("lanes", BUNDLED, MAGIC, 40 + PAGES * PAGE)
            .expect("Load pedestrian survey. Run python3 tools/content.py bake lanes");
        assert_eq!(data.len(), PAGES * PAGE);
        assert!(
            data.as_ref() == &BUNDLED[8..BUNDLED.len() - 32],
            "Use the same streets as this authority"
        );
    });
    let offset = 8 + (seed % PAGES as u64) as usize * PAGE;
    Streets(&BUNDLED[offset..offset + PAGE])
}

impl Streets<'_> {
    /// The cart track into the fields is used in both directions. It is
    /// surveyed with the gate open. The door can still be shut right now.
    pub fn trail_len(&self) -> usize {
        u16::from_le_bytes([self.0[FIELDS], self.0[FIELDS + 1]]) as usize
    }
    pub fn trail_metres(&self) -> f32 {
        f32::from(u16::from_le_bytes([self.0[FIELDS + 2], self.0[FIELDS + 3]])) * 0.1
    }
    pub fn trail(&self, index: usize) -> P {
        assert!(index < self.trail_len());
        let k = FIELDS + 4 + index * 4;
        let read = |n| f32::from(i16::from_le_bytes([self.0[n], self.0[n + 1]])) * 0.1;
        p(read(k), read(k + 2))
    }
    pub fn destination(&self, goal: usize) -> P {
        let base = goal * (2 + BYTES);
        position(u16::from_le_bytes([self.0[base], self.0[base + 1]]) as usize)
    }
    pub fn direction(&self, cell: usize, goal: usize) -> u8 {
        let base = goal * (2 + BYTES);
        (self.0[base + 2 + cell / 2] >> ((cell % 2) * 4)) & 15
    }
    pub fn clear(&self, at: P) -> bool {
        cell(at).is_some_and(|i| self.direction(i, MARKET) != BLOCKED)
    }
    pub fn next(&self, mut i: usize, goal: usize, steps: usize) -> usize {
        for _ in 0..steps {
            let d = self.direction(i, goal) as usize;
            let Some(&delta) = DIRECTIONS.get(d) else {
                break;
            };
            let Some(j) = neighbour(i, delta) else {
                break;
            };
            i = j;
        }
        i
    }

    /// Interpolate a short look-ahead inside the same free corridor. The
    /// directions encode static costs. A moving obstruction still matters.
    pub fn lead(&self, at: P, goal: usize) -> Option<P> {
        let i = cell(at)?;
        if self.direction(i, goal) == BLOCKED {
            return None;
        }
        let near = self.next(i, goal, 1);
        let far = position(self.next(near, goal, 2));
        let delta = far - at;
        if (1..=5).all(|k| self.clear(at + delta * (k as f32 / 6.))) {
            Some(far)
        } else {
            Some(position(near))
        }
    }
}
