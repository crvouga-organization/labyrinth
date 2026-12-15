//! The oldest district gets first claim on the island. Measure connected
//! buildable land before trying a town. No street, wall or route is created.
use super::*;
pub use bays::MIN_BAYS;
use wire::valley::grid;

pub const BAY: f32 = grid::SPAN;
const STRIDE: usize = (BAY / STEP) as usize;
pub const GAP: f32 = 90.;

pub(super) fn cardinal(i: usize) -> [usize; 4] {
    [i - 1, i + 1, i - WIDTH, i + WIDTH]
}

pub(super) struct Counts(Vec<u32>);
impl Counts {
    pub fn new(mut predicate: impl FnMut(usize) -> bool) -> Self {
        let mut values = vec![0u32; CELLS];
        for z in 0..ROWS {
            let mut line = 0;
            for x in 0..WIDTH {
                let i = z * WIDTH + x;
                line += u32::from(predicate(i));
                values[i] = line + if z > 0 { values[i - WIDTH] } else { 0 };
            }
        }
        Self(values)
    }
    pub fn over(&self, i: usize, x: usize, south: usize, north: usize) -> u32 {
        let a = i - WIDTH * (south + 1);
        let b = i + WIDTH * north;
        self.0[b + x] + self.0[a - x - 1] - self.0[b - x - 1] - self.0[a + x]
    }
    pub fn strip(&self, row: isize, center: usize, radius: usize) -> u32 {
        let Ok(z) = usize::try_from(row) else {
            return 0;
        };
        if z >= ROWS {
            return 0;
        }
        let x0 = center.saturating_sub(radius);
        let x1 = (center + radius).min(WIDTH - 1);
        let prefix = |r: usize| {
            self.0[r * WIDTH + x1]
                - if x0 == 0 {
                    0
                } else {
                    self.0[r * WIDTH + x0 - 1]
                }
        };
        prefix(z) - if z == 0 { 0 } else { prefix(z - 1) }
    }
}

#[derive(Debug)]
pub(super) struct Upland {
    pub at: P,
    pub mask: Vec<bool>,
    pub bays: usize,
    pub valleys: usize,
    pub quality: f32,
    pub gate: P,
    // Outermost connected bay edges by row, relative to the projected
    // survey. A re-entrant bay between two arms remains a conservative
    // exclusion. The town never claims the unused cleft between ridges.
    rows: Vec<(f32, f32, f32)>,
}

impl Upland {
    pub fn gap(&self, origin: P) -> f32 {
        self.rows
            .iter()
            .map(|&(z, x0, x1)| {
                let dx = (x0 - origin.x - HALF.x).max(origin.x - HALF.x - x1).max(0.);
                let dz = ((origin.z - z).abs() - HALF.z - 0.5 * BAY).max(0.);
                dx * dx + dz * dz
            })
            .fold(f32::INFINITY, f32::min)
            .sqrt()
    }
}

pub(super) struct Reserve {
    pub choices: Vec<Upland>,
    pub max_bays: usize,
}

fn fits(land: &Land) -> (P, P) {
    let mut lo = p(EAST, NORTH);
    let mut hi = p(WEST, SOUTH);
    for (i, c) in land.cells.iter().enumerate() {
        if c.h <= country::SEABED && c.stage == NO_RIVER {
            continue;
        }
        let q = point(i);
        lo.x = lo.x.min(q.x);
        lo.z = lo.z.min(q.z);
        hi.x = hi.x.max(q.x);
        hi.z = hi.z.max(q.z);
    }
    (
        hi - p(EAST - STEP, NORTH - STEP),
        lo + p(EAST - STEP, NORTH - STEP),
    )
}

// A corridor across a high ridge cannot stand in for a valley. At each
// usable bay measure transverse relief at two scales. Each bit denotes
// one of four axes, so two opposing directions count only once.
fn valley_axes(land: &Land, i: usize) -> u8 {
    let q = point(i);
    if q.x.abs() > EAST - 32. || q.z.abs() > NORTH - 32. {
        return 0;
    }
    let h = land.cells[i].h;
    let mut axes = 0;
    for (axis, step) in [1, WIDTH - 1, WIDTH, WIDTH + 1].into_iter().enumerate() {
        let distances = if axis % 2 == 0 { [8, 16] } else { [6, 11] };
        if distances.into_iter().any(|n| {
            let run = step * n;
            land.cells[i - run].h.min(land.cells[i + run].h) > h + 0.6
        }) {
            axes |= 1 << axis;
        }
    }
    axes
}

impl Reserve {
    pub fn measure(land: &Land) -> Self {
        Self::survey(land, STRIDE)
    }

    // Changing the survey pitch only shifts the origin by whole terrain
    // vertices. Neither the 8 m bay nor a single river vertex moves.
    pub fn survey(land: &Land, pitch: usize) -> Self {
        assert_eq!(STRIDE % pitch, 0);
        let (low, high) = fits(land);
        let wet = |i: usize| {
            let c = land.cells[i];
            c.stage != NO_RIVER && elevation(c.stage) > c.h
        };
        let unsafe_core = Counts::new(|i| land.cells[i].h < SEA + 1. || wet(i));
        // A 6.4 m passage falls inside the 8 m support on this 2 m
        // lattice. Check every intervening vertex, including the common
        // edge of two bays. Wet corners cannot become diagonal shortcuts.
        let mut free = vec![false; CELLS];
        let mut valley = vec![0u8; CELLS];
        let mut centers = vec![];
        let datum = grid::centre(grid::index(p(0., 0.)).unwrap());
        let phase = (datum.x / STEP) as isize + WIDTH as isize * (datum.z / STEP) as isize;
        let mut band = bays::Band::new();
        for z in (STRIDE..ROWS - STRIDE).step_by(pitch) {
            for x in (STRIDE..WIDTH - STRIDE).step_by(pitch) {
                let i = z * WIDTH + x;
                let bay = i.wrapping_add_signed(phase);
                free[bay] = bays::supported(|x, z| {
                    let j = bay.wrapping_add_signed(z * WIDTH as isize + x);
                    (land.cells[j].h, wet(j))
                });
                if free[bay] {
                    valley[bay] = valley_axes(land, bay);
                }
                if !free[bay]
                    || land.cells[i].h < SEA + 4.
                    || x <= 14
                    || x + 14 >= WIDTH
                    || z <= 19
                    || z + 28 >= ROWS
                {
                    continue;
                }
                let q = point(i);
                if q.x < low.x || q.z < low.z || q.x > high.x || q.z > high.z {
                    continue;
                }
                if unsafe_core.over(i, 14, 19, 28) != 0 {
                    continue;
                }
                centers.push(i);
            }
        }
        let mut max_bays = 0;
        let mut choices = vec![];
        for center in centers {
            let q = point(center);
            let nodes = band.component(|d| inside(q + d) && free[node(q + d)]);
            let bays = nodes.len();
            max_bays = max_bays.max(bays);
            if bays < MIN_BAYS {
                continue;
            }
            let mut rows = [(f32::INFINITY, f32::NEG_INFINITY); grid::ROWS];
            let mut mask = vec![false; grid::BAYS];
            let mut approaches = [0usize; 8];
            let mut hollows = [0usize; 4];
            let mut height = 0.;
            let mut gate = None;
            let mut gate_cost = f32::INFINITY;
            for &index in nodes {
                mask[index] = true;
                let d = grid::centre(index);
                let v = q + d;
                let k = node(v);
                let rim = &mut rows[index / grid::WIDTH];
                rim.0 = rim.0.min(v.x - 0.5 * BAY);
                rim.1 = rim.1.max(v.x + 0.5 * BAY);
                height += land.cells[k].h - SEA;
                if d.z <= -110. && d.z >= -158. {
                    let cost = d.x.abs() + 1.2 * (d.z + 125.).abs() + 22. * land.grade(k);
                    if cost < gate_cost {
                        gate_cost = cost;
                        gate = Some(v);
                    }
                }
                if d.len() >= 112. {
                    let sector = if d.x.abs() > d.z.abs() * 2.4 {
                        if d.x > 0. { 2 } else { 6 }
                    } else if d.z.abs() > d.x.abs() * 2.4 {
                        if d.z > 0. { 0 } else { 4 }
                    } else if d.x > 0. {
                        if d.z > 0. { 1 } else { 3 }
                    } else if d.z > 0. {
                        7
                    } else {
                        5
                    };
                    approaches[sector] += 1;
                    let axis = sector % 4;
                    if valley[k] & (1 << axis) != 0 && land.cells[k].h < land.cells[center].h {
                        hollows[axis] += 1;
                    }
                }
            }
            let Some(gate) = gate else {
                continue;
            };
            if !bays::apron(&bays::intake(&mask), gate - q) {
                continue;
            }
            let sectors = approaches.iter().filter(|&&n| n >= 24).count();
            let valleys = hollows.iter().filter(|&&n| n >= 2).count();
            if sectors < 3 || valleys < 2 {
                continue;
            }
            let quality = height / bays as f32
                + 0.28 * (land.cells[center].h - SEA)
                + 0.023 * (bays.min(1563) - MIN_BAYS) as f32
                + sectors as f32
                - 0.09 * gate_cost
                - 3. * land.grade(center);
            let rows = rows
                .into_iter()
                .enumerate()
                .filter_map(|(k, (a, b))| {
                    (a <= b).then_some((q.z + grid::centre(k * grid::WIDTH).z, a, b))
                })
                .collect();
            choices.push(Upland {
                at: q,
                mask,
                bays,
                valleys,
                quality,
                gate,
                rows,
            });
        }
        choices.sort_by(|a, b| b.quality.total_cmp(&a.quality));
        Self { choices, max_bays }
    }
}
