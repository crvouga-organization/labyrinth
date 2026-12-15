//! Spill levels are hydraulic heads only. Never raise the collision surface.
//! Route by D8 on slopes and follow the flood tree over a spill flat.
use super::Sample;
use std::{cmp::Reverse, collections::BinaryHeap};
use wire::{harbor::SEA, region::STEP};

#[derive(Clone, Copy, Default)]
pub(super) struct Soil {
    pub area: u32,
    pub silt: f32,
    damp: f32,
    grade: f32,
    downhill: Option<usize>,
}

impl Soil {
    fn discharge(self) -> u32 {
        if self.downhill.is_none() {
            self.area
        } else {
            0
        }
    }

    pub fn change(self) -> f32 {
        // Convex shoulders dry first. Finer material left at a break of
        // slope holds moisture after the channel itself has dried.
        0.36 * (self.damp - 0.35) + 0.14 * self.silt - 0.11 * self.grade.min(0.6)
    }
}

fn neighbours(i: usize, width: usize, len: usize) -> impl Iterator<Item = usize> {
    let (r, c) = (i / width, i % width);
    (r.saturating_sub(1)..=(r + 1).min(len / width - 1)).flat_map(move |y| {
        (c.saturating_sub(1)..=(c + 1).min(width - 1))
            .map(move |x| y * width + x)
            .filter(move |&j| j != i)
    })
}

fn outlet(level: &[f32], width: usize, i: usize, seed: u64) -> Soil {
    let mut cell = Soil {
        area: 1,
        ..Default::default()
    };
    let mut best = 0;
    for j in neighbours(i, width, level.len()) {
        let drop = level[i] - level[j];
        if drop <= 0. {
            continue;
        }
        let distance = if j / width == i / width || j % width == i % width {
            STEP
        } else {
            STEP * std::f32::consts::SQRT_2
        };
        let grade = drop / distance;
        // Equal inclines should not always feed the first compass point.
        let tie = wire::stream(seed ^ i as u64, j as u64);
        if grade > cell.grade || (grade == cell.grade && tie > best) {
            best = tie;
            cell.grade = grade;
            cell.downhill = Some(j);
        }
    }
    cell
}

// Order finite f32 heights exactly, including elevations below datum.
fn priority(h: f32) -> u32 {
    let bits = h.to_bits();
    if h.is_sign_negative() {
        !bits
    } else {
        bits | (1 << 31)
    }
}

fn route(grid: &[Sample], width: usize, seed: u64) -> (Vec<Soil>, Vec<usize>) {
    let mut level = vec![f32::INFINITY; grid.len()];
    let mut sea = Vec::new();
    for (i, s) in grid.iter().enumerate() {
        let edge = i < width || i + width >= grid.len() || i % width == 0 || i % width == width - 1;
        if edge && s.h <= SEA {
            level[i] = SEA;
            sea.push(i);
        }
    }
    // A clipped land-use study with no known outlet retains its local pits.
    if sea.is_empty() {
        let heights: Vec<_> = grid.iter().map(|s| s.h).collect();
        let mut order: Vec<_> = (0..grid.len()).collect();
        order.sort_by(|&a, &b| heights[b].total_cmp(&heights[a]));
        let land = (0..grid.len())
            .map(|i| {
                let mut cell = outlet(&heights, width, i, seed);
                cell.area = u32::from(grid[i].h > SEA);
                cell
            })
            .collect();
        return (land, order);
    }
    // A pool behind a sill can be lower than the sea without being an
    // outfall. Start the priority queue only on the connected tidal edge.
    let mut open = BinaryHeap::new();
    while let Some(i) = sea.pop() {
        let mut shore = false;
        for j in neighbours(i, width, grid.len()) {
            if grid[j].h > SEA {
                shore = true;
            } else if !level[j].is_finite() {
                level[j] = SEA;
                sea.push(j);
            }
        }
        if shore {
            open.push(Reverse((
                priority(SEA),
                0usize,
                wire::stream(seed, i as u64),
                i,
            )));
        }
    }
    let mut land = vec![Soil::default(); grid.len()];
    let mut order = Vec::with_capacity(grid.len());
    while let Some(Reverse((_, steps, _, i))) = open.pop() {
        if level[i] > SEA {
            // Every lower head is already settled. On a flat the discovery
            // parent is one step nearer the spill, so cycles are impossible.
            let mut cell = outlet(&level, width, i, seed);
            cell.area = u32::from(grid[i].h > SEA);
            cell.downhill = cell.downhill.or(land[i].downhill);
            land[i] = cell;
            order.push(i);
        }
        for j in neighbours(i, width, grid.len()) {
            if level[j].is_finite() {
                continue;
            }
            level[j] = grid[j].h.max(level[i]);
            land[j].downhill = Some(i);
            let distance = if level[j] == level[i] { steps + 1 } else { 0 };
            open.push(Reverse((
                priority(level[j]),
                distance,
                wire::stream(seed, j as u64),
                j,
            )));
        }
    }
    order.reverse();
    (land, order)
}

pub(super) fn history(grid: &[Sample], width: usize, seed: u64) -> Vec<Soil> {
    let (mut land, order) = route(grid, width, seed);
    for &i in &order {
        if let Some(next) = land[i].downhill {
            land[next].area += land[i].area;
        }
    }
    let rain = grid.iter().filter(|s| s.h > SEA).count() as u32;
    let discharge = land.iter().map(|s| s.discharge()).sum::<u32>();
    assert_eq!(
        rain, discharge,
        "lost or duplicated contributing area on page {seed}"
    );

    // Relative storm intensities. The winter flush carries loose earth
    // farther than the two later showers. Water and suspended load leave
    // the system between events, trapped fines and root moisture persist.
    for rain in [1., 0.64, 0.31] {
        let mut water = vec![0f32; grid.len()];
        let mut suspended = vec![0f32; grid.len()];
        for &i in &order {
            let cell = &mut land[i];
            let rain = if grid[i].h > SEA { rain } else { 0. };
            let climate = grid[i].climate;
            let steep = cell.grade / (cell.grade + 0.15);
            let volume = water[i] + rain * (0.3 + 0.7 * climate);
            let load = suspended[i] + rain * steep * (1. - 0.5 * climate);
            // The carrying capacity drops at a footslope. Only excess
            // sediment settles. Ponded water drops its entire load.
            let carried = load.min(volume * cell.grade * 5.);
            cell.silt = (cell.silt + load - carried).clamp(0., 1.);
            let soak = volume / (volume + 1. + 4. * steep);
            cell.damp = 0.56 * cell.damp + 0.44 * soak;
            if let Some(next) = cell.downhill {
                water[next] += volume - 0.42 * soak;
                suspended[next] += carried;
            }
        }
    }
    land
}

#[cfg(test)]
mod tests {
    use super::*;

    fn sample(h: f32) -> Sample {
        Sample { h, climate: 0.5 }
    }

    #[test]
    fn route_by_gradient_not_by_drop_or_compass_order() {
        let mut grid = [10.; 9];
        grid[0] = 8.7;
        grid[7] = 9.;
        // Diagonal drop is greater, but the cardinal descent is steeper.
        assert_eq!(outlet(&grid, 3, 4, 7).downhill, Some(7));
        grid[0] = 8.4;
        assert_eq!(outlet(&grid, 3, 4, 7).downhill, Some(0));
        grid[0] = 10.;
        grid[3] = 9.;
        let left = (0..256)
            .filter(|&seed| outlet(&grid, 3, 4, seed).downhill == Some(3))
            .count();
        assert!((90..166).contains(&left));
    }

    #[test]
    fn a_pit_catches_every_cell_and_a_level_bench_has_no_artificial_river() {
        let mut grid = [sample(1.); 9];
        assert!(
            history(&grid, 3, 7)
                .iter()
                .all(|s| s.area == 1 && s.downhill.is_none() && s.silt == 0.)
        );
        grid[4].h = 0.;
        let land = history(&grid, 3, 7);
        assert_eq!(land[4].area, 9);
        assert!(land[4].silt > 0. && land[4].change() > land[0].change());
        let grid: Vec<_> = [7., 4., 1., 0.9, 0.8].map(sample).to_vec();
        let land = history(&grid, 5, 7);
        assert_eq!(
            land.iter().map(|s| s.area).collect::<Vec<_>>(),
            [1, 2, 3, 4, 5]
        );
        assert!(land[2].silt > land[1].silt);
    }

    #[test]
    fn the_lower_lip_drains_a_flat_bottom_and_moving_one_lip_switches_the_outfall() {
        // A five-cell depression between two cols. Both ends reach the sea.
        let mut grid = [sample(10.); 45];
        let left = 18;
        let right = left + 8;
        grid[left] = sample(SEA - 2.);
        grid[right] = sample(SEA - 3.);
        grid[left + 1] = sample(2.);
        grid[right - 1] = sample(3.);
        grid[left + 2..right - 1].fill(sample(-1.));
        let first = history(&grid, 9, 11);
        grid[left + 1].h = 4.;
        let changed = history(&grid, 9, 11);
        let mouth = |land: &[Soil]| {
            let mut i = left + 4;
            for _ in 0..grid.len() {
                if let Some(next) = land[i].downhill {
                    i = next;
                } else {
                    return i;
                }
            }
            panic!("cycle at cell {i}");
        };
        assert_eq!(mouth(&first), left);
        assert_eq!(mouth(&changed), right);
        assert!(first[left].area > changed[left].area);
        assert!(first[right].area < changed[right].area);
        for state in [&first, &changed] {
            assert_eq!(state[left].area + state[right].area, 43);
        }
        assert_eq!(grid[left + 4].h, -1.);
    }

    #[test]
    fn a_tide_pool_behind_a_lip_is_not_a_second_sea() {
        let grid = [SEA - 1., 1., 0., SEA - 2., 2., 4., 6.].map(sample);
        let land = history(&grid.repeat(3), 7, 42);
        // Isolate the middle pool from both long edges.
        let mut enclosed = grid.repeat(3);
        enclosed[3] = sample(2.);
        enclosed[17] = sample(2.);
        let inland = history(&enclosed, 7, 42);
        assert_eq!(land[10].downhill, None);
        assert_eq!(inland[10].discharge(), 0);
        assert_eq!(inland.iter().map(|c| c.discharge()).sum::<u32>(), 17);
        assert_eq!(
            [0, 7, 14]
                .map(|i| inland[i].discharge())
                .iter()
                .sum::<u32>(),
            17
        );
    }
}
