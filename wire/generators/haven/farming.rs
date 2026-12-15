//! Each field competes for an entire piece of connected arable land.
//! Survey the undisturbed soil on each side of the port. Compare the cost
//! of getting a cart there and back before planting the first row.
use std::{cmp::Reverse, collections::BinaryHeap};
use wire::{P, basin, harbor, haven::FIELD_HALF, inlet, p, region, valley};

const STEP: f32 = region::STEP;
const WEST: f32 = -316.;
const SOUTH: f32 = -408.;
const WIDTH: usize = (WEST.abs() * 2. / STEP) as usize + 1;
const ROWS: usize = ((valley::grid::SOUTH - 6. - SOUTH) / STEP) as usize + 1;
const CELLS: usize = WIDTH * ROWS;
const X: usize = (FIELD_HALF.x / STEP) as usize;
const Z: usize = (FIELD_HALF.z / STEP) as usize;

fn point(i: usize) -> P {
    p(
        WEST + (i % WIDTH) as f32 * STEP,
        SOUTH + (i / WIDTH) as f32 * STEP,
    )
}

/// The same grid that supplies collision to the cart supplies the grade
/// and the water mask. Keep this first search independent of planted trees.
fn haul(start: P, levels: &[f32]) -> Vec<u32> {
    let origin = ((start.z - SOUTH) / STEP).round() as usize * WIDTH
        + ((start.x - WEST) / STEP).round() as usize;
    assert!(point(origin).dist(start) < 0.001 && levels[origin].is_finite());
    let mut cost = vec![u32::MAX; CELLS];
    cost[origin] = 0;
    let mut queue = BinaryHeap::from([Reverse((0u32, origin))]);
    while let Some(Reverse((d, i))) = queue.pop() {
        if cost[i] != d {
            continue;
        }
        let x = i % WIDTH;
        if x == 0 || x + 1 == WIDTH || i < WIDTH || i >= CELLS - WIDTH {
            continue;
        }
        for dx in [-1isize, 0, 1] {
            for dz in [-1isize, 0, 1] {
                let j = i.wrapping_add_signed(dx + dz * WIDTH as isize);
                let rise = (levels[j] - levels[i]).abs();
                let diagonal = dx != 0 && dz != 0;
                let run = if diagonal {
                    STEP * std::f32::consts::SQRT_2
                } else {
                    STEP
                };
                if rise > run * 0.48
                    || (diagonal
                        && (!levels[i.wrapping_add_signed(dx)].is_finite()
                            || !levels[i.wrapping_add_signed(dz * WIDTH as isize)].is_finite()))
                {
                    continue;
                }
                let next =
                    d + ((run + rise * rise * 3.8 / run + 0.64 * rise) * 1000.).round() as u32;
                if next < cost[j] {
                    cost[j] = next;
                    queue.push(Reverse((next, j)));
                }
            }
        }
    }
    cost
}

// A summed area table lets every two-metre alignment compete without
// sampling just the corners of a possible gully or scoring each furrow twice.
fn integral(mut cells: Vec<i64>) -> Vec<i64> {
    for i in 0..CELLS {
        if i % WIDTH > 0 {
            cells[i] += cells[i - 1];
        }
    }
    for i in WIDTH..CELLS {
        cells[i] += cells[i - WIDTH];
    }
    cells
}
fn field_sum(table: &[i64], i: usize) -> i64 {
    let a = i - WIDTH * (Z + 1);
    let b = i + WIDTH * Z;
    table[b + X] - table[b - X - 1] - table[a + X] + table[a - X - 1]
}

pub(super) fn choose(seed: u64, forest: P, plain: P) -> P {
    let site = inlet::site(seed);
    let mut h = vec![f32::INFINITY; CELLS];
    let mut risk = vec![1; CELLS];
    let mut toil = vec![0; CELLS];
    for (i, y) in h.iter_mut().enumerate() {
        let q = point(i);
        let b = q - site.origin;
        let yard = b.x.abs() <= inlet::HALF.x && b.z.abs() <= inlet::HALF.z;
        if yard && (q.x != site.exit.x || q.z < site.exit.z) {
            continue;
        }
        let ground = region::source_sample(seed, q.x, q.z);
        if ground < harbor::SEA + 0.55
            || inlet::water(seed, q).is_some()
            || q.dist(site.beacon) < 4.
        {
            continue;
        }
        *y = ground;
        if !yard && q.dist(forest) > 84. && q.dist(plain) > 72. {
            risk[i] = 0;
        }
    }
    let cost = haul(site.exit, &h);
    for i in WIDTH + 1..CELLS - WIDTH - 1 {
        if risk[i] > 0 {
            continue;
        }
        let q = point(i);
        let grade = [i - 1, i + 1, i - WIDTH, i + WIDTH]
            .map(|j| (h[j] - h[i]).abs() / STEP)
            .into_iter()
            .fold(0., f32::max);
        if grade > 0.54 || cost[i] == u32::MAX {
            risk[i] = 1;
            continue;
        }
        let (moisture, fertility, flood) = if inlet::inside(q) {
            let soil = inlet::soil(seed, q);
            (soil.moisture, soil.fertility, soil.flood)
        } else {
            let soil = basin::island_soil(seed, q.x, q.z).unwrap();
            (soil.damp, 1. - (soil.damp - 0.56).abs(), soil.runoff)
        };
        let effort = grade * grade * 11.
            + 0.40 * (moisture - 0.58).abs()
            + 0.42 * (1. - fertility)
            + 1.6 * flood.powi(2);
        toil[i] = (effort * 1000.).round() as i64;
    }
    let risk = integral(risk);
    let toil = integral(toil);
    let mut best = None;
    for z in Z + 1..ROWS - Z - 1 {
        for x in X + 1..WIDTH - X - 1 {
            let i = z * WIDTH + x;
            if field_sum(&risk, i) != 0 {
                continue;
            }
            let score = field_sum(&toil, i) + 6 * i64::from(cost[i]);
            if best.is_none_or(|(old, _)| score < old) {
                best = Some((score, i));
            }
        }
    }
    let (_, i) = best
        .unwrap_or_else(|| panic!("island {seed} has no dry reachable field on workable grades"));
    let field = point(i);
    println!(
        "farm {seed} {field:?} cart effort {:.1} m",
        cost[i] as f32 * 0.001
    );
    field
}

#[test]
fn no_flooded_plot_survives_the_summed_area_test() {
    let i = CELLS / 2;
    for d in [0, X, X + Z * WIDTH, WIDTH * Z] {
        let mut v = vec![0; CELLS];
        v[i + d] = 1;
        v[i - d] = 1;
        let a = integral(v);
        assert_eq!(field_sum(&a, i), if d == 0 { 1 } else { 2 });
        assert_eq!(field_sum(&a, i + 2 * X + 1), 0);
    }
}
