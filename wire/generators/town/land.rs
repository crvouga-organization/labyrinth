//! Sample the same triangles as Rapier. D8 runoff approximates the cost
//! of paving across a wet hollow, even where the tide cannot reach.
use super::*;

pub(super) struct Land {
    pub height: Vec<f32>,
    pub slope: Vec<f32>,
    pub runoff: Vec<f32>,
    pub open: Vec<bool>,
    pub beach: P,
    pub west: P,
}

pub(super) fn neighbors(i: usize) -> impl Iterator<Item = (usize, bool)> {
    let (x, z) = (i % WIDTH, i / WIDTH);
    (z.saturating_sub(1)..=(z + 1).min(ROWS - 1)).flat_map(move |row| {
        (x.saturating_sub(1)..=(x + 1).min(WIDTH - 1)).filter_map(move |col| {
            let j = row * WIDTH + col;
            (j != i).then_some((j, row != z && col != x))
        })
    })
}

fn drainage(height: &[f32]) -> Vec<f32> {
    let mut order: Vec<_> = (0..CELLS).collect();
    order.sort_by(|&a, &b| height[b].total_cmp(&height[a]));
    let mut area = vec![SPACING * SPACING; CELLS];
    for i in order {
        let mut outlet = i;
        let mut best = 0.;
        for (j, diag) in neighbors(i) {
            let grade = (height[i] - height[j])
                * if diag {
                    std::f32::consts::FRAC_1_SQRT_2
                } else {
                    1.
                };
            if grade > best {
                outlet = j;
                best = grade;
            }
        }
        if outlet != i {
            area[outlet] += area[i];
        }
    }
    // A few square metres of contributing slope are ordinary garden soil.
    // Larger flows are increasingly expensive to divert beneath a house.
    area.into_iter().map(|a| a / (a + 5.)).collect()
}

impl Land {
    pub fn survey() -> Self {
        let height: Vec<_> = (0..CELLS)
            .map(|i| {
                let q = point(i);
                terrain::source_survey(q.x, q.z)
            })
            .collect();
        let runoff = drainage(&height);
        let mut slope = vec![0f32; CELLS];
        for z in 0..ROWS - 1 {
            for x in 0..WIDTH - 1 {
                let a = z * WIDTH + x;
                let b = a + WIDTH + 1;
                for corner in [a + 1, a + WIDTH] {
                    let u = height[corner] - height[a];
                    let v = height[corner] - height[b];
                    let grade = (u * u + v * v).sqrt() / SPACING;
                    for i in [a, corner, b] {
                        slope[i] = slope[i].max(grade);
                    }
                }
            }
        }
        let obstacles = civic();
        let open: Vec<_> = (0..CELLS)
            .map(|i| {
                let q = point(i);
                let channel = q.x >= -3.85 && q.x.abs() > 1.25 && (q.z - BRIDGE.z).abs() < 2.1;
                height[i] >= DRY
                    && slope[i] <= GRADE
                    && !channel
                    && !obstacles.iter().any(|b| b.contains(q, PAD))
            })
            .collect();
        // A public landing for small craft at the first dry shingle west
        // of the working pier, a boat length clear of the mooring.
        let beach = (0..ROWS)
            .map(|j| {
                p(
                    LANDING.x - 2. * harbor::HALF.z,
                    region::MILL_START + j as f32 * SPACING,
                )
            })
            .find(|&q| open[node(q)])
            .expect("west beach is inaccessible");
        // Keep a one-metre-wide exit above the tide line even after the
        // lower fishing yards have filled in behind the shingle.
        let west = (1..ROWS - 1)
            .map(|row| point(row * WIDTH))
            .find(|&q| patch(q, p(1., 0.5)).all(|i| open[i] && slope[i] < 0.45))
            .expect("no dry path around the western bank");
        Self {
            height,
            slope,
            runoff,
            open,
            beach,
            west,
        }
    }

    pub fn level(&self, at: P) -> f32 {
        sample(at, |i| self.height[i])
    }
}
