//! Top-down D8. A cell contributes exactly once to the steepest strictly
//! descending neighbour. Pits and level ground hold water, never form cycles.
use super::Sample;

#[derive(Clone, Copy, Default)]
pub(super) struct Soil {
    pub area: u32,
    pub silt: f32,
    damp: f32,
    grade: f32,
    downhill: Option<usize>,
}

impl Soil {
    pub fn change(self) -> f32 {
        // Convex shoulders dry first. Finer material left at a break of
        // slope holds moisture after the channel itself has dried.
        0.36 * (self.damp - 0.35) + 0.14 * self.silt - 0.11 * self.grade.min(0.6)
    }
}

fn outlet(grid: &[Sample], width: usize, i: usize, seed: u64) -> Soil {
    let mut cell = Soil {
        area: 1,
        ..Default::default()
    };
    let mut best = 0;
    for row in (i / width).saturating_sub(1)..=(i / width + 1).min(grid.len() / width - 1) {
        for col in (i % width).saturating_sub(1)..=(i % width + 1).min(width - 1) {
            let j = row * width + col;
            let drop = grid[i].h - grid[j].h;
            if drop <= 0. {
                continue;
            }
            let distance = if row == i / width || col == i % width {
                2.
            } else {
                2. * std::f32::consts::SQRT_2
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
    }
    cell
}

pub(super) fn history(grid: &[Sample], width: usize, seed: u64) -> Vec<Soil> {
    let mut land: Vec<_> = (0..grid.len())
        .map(|i| outlet(grid, width, i, seed))
        .collect();
    let mut order: Vec<_> = (0..grid.len()).collect();
    order.sort_by(|&a, &b| grid[b].h.total_cmp(&grid[a].h));
    for &i in &order {
        if let Some(next) = land[i].downhill {
            land[next].area += land[i].area;
        }
    }

    // Relative storm intensities. The winter flush carries loose earth
    // farther than the two later showers. Water and suspended load leave
    // the system between events, trapped fines and root moisture persist.
    for rain in [1., 0.64, 0.31] {
        let mut water = vec![0f32; grid.len()];
        let mut suspended = vec![0f32; grid.len()];
        for &i in &order {
            let cell = &mut land[i];
            let climate = grid[i].climate;
            let steep = cell.grade / (cell.grade + 0.15);
            let volume = water[i] + rain * (0.3 + 0.7 * climate);
            let load = suspended[i] + rain * steep * (1. - 0.5 * climate);
            // The carrying capacity drops at a footslope. Only excess
            // sediment settles. A closed basin retains the entire load.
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
        let mut grid = [sample(10.); 9];
        grid[0].h = 8.7;
        grid[7].h = 9.;
        // Diagonal drop is greater, but the cardinal descent is steeper.
        assert_eq!(outlet(&grid, 3, 4, 7).downhill, Some(7));
        grid[0].h = 8.4;
        assert_eq!(outlet(&grid, 3, 4, 7).downhill, Some(0));
        grid[0].h = 10.;
        grid[3].h = 9.;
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
}
