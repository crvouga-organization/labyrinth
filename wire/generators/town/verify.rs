//! Reject an invalid site before a single byte reaches the output file.
//! Flood the final worn ground independently of the growth search.
use super::*;
use std::collections::VecDeque;

pub(super) fn reach(land: &Land, plan: &Plan) -> Vec<bool> {
    let open: Vec<_> = (0..CELLS)
        .map(|i| land.open[i] && !plan.lots.iter().any(|l| l.block.contains(point(i), PAD)))
        .collect();
    let origin = node(LANDING);
    assert!(open[origin]);
    let mut queue = VecDeque::from([origin]);
    let mut seen = vec![false; CELLS];
    seen[origin] = true;
    while let Some(i) = queue.pop_front() {
        for (j, diag) in land::neighbors(i) {
            if seen[j] || plan.wear[j] < 64 || !open[j] {
                continue;
            }
            if diag
                && (!open[i / WIDTH * WIDTH + j % WIDTH] || !open[j / WIDTH * WIDTH + i % WIDTH])
            {
                continue;
            }
            seen[j] = true;
            queue.push_back(j);
        }
    }
    seen
}

fn border(land: &Land, seed: u64) {
    for (i, &height) in land.height.iter().enumerate() {
        if i % WIDTH != 0 && i % WIDTH != WIDTH - 1 && i / WIDTH != 0 && i / WIDTH != ROWS - 1 {
            continue;
        }
        let q = point(i);
        let step = region::STEP;
        let a = p((q.x / step).floor() * step, (q.z / step).floor() * step);
        let axis = if q.x == a.x { p(0., step) } else { p(step, 0.) };
        let t = q.dist(a) / step;
        let sample = |at: P| region::source_sample(seed, at.x, at.z);
        let expected = sample(a) * (1. - t) + sample(a + axis) * t;
        assert_eq!(height, expected, "page {seed}, seam at {q:?}");
    }
}

#[derive(Default)]
pub(super) struct Batch {
    previous: Vec<(u64, Vec<P>, Vec<u8>)>,
}

// Compare the mass of neighbourhoods even when the same row was shifted
// or divided into smaller houses. Omit only the fixed mill. Equal bins
// measure about eight metres across, enough for two small frontages.
fn density(centers: &[P]) -> [usize; 42] {
    let mut cells = [0; 42];
    for center in &centers[1..] {
        let col = (7. * (center.x + BANK) / (2. * BANK)) as usize;
        let row = (6. * (center.z - region::MILL_START) / (region::MILL_END - region::MILL_START))
            as usize;
        cells[row * 7 + col] += 1;
    }
    cells
}

impl Batch {
    pub fn check(&mut self, land: &Land, seed: u64, plan: &Plan) {
        border(land, seed);
        let lots = &plan.lots;
        assert!(
            (MIN..=MAX).contains(&lots.len()),
            "page {seed}, only {} lots",
            lots.len()
        );
        let seen = reach(land, plan);
        let reachable = |q: P| assert!(seen[node(q)], "page {seed}, unreachable {q:?}");
        for at in [
            START,
            STALL,
            WELL_SIDE,
            BRIDGE,
            LIGHT_DOOR,
            INTAKE,
            exit(),
            land.beach,
            land.west,
        ] {
            reachable(at);
        }
        // Flood both shoulders of the loaded route after the last claim.
        for row in node(LANDING) / WIDTH..ROWS {
            let z = point(row * WIDTH).z;
            for side in [-PAD, 0., PAD] {
                reachable(p(lane(z + COUNTRY) + side, z));
            }
        }
        let mut frontage = [0; 4];
        let mut back = 0;
        let mut hidden = 0;
        let mut dry = f32::INFINITY;
        for (i, &lot) in lots.iter().enumerate() {
            let b = lot.block;
            let d = lot.door - b.center;
            let face = DIRECTIONS
                .iter()
                .position(|&v| (v - d.unit()).len() < 0.001)
                .expect("cardinal facade");
            let gap = d.len() - if face < 2 { b.half.x } else { b.half.z };
            assert!((gap - 1.).abs() < 0.001, "page {seed}, door gap {i}: {gap}");
            reachable(lot.door);
            assert!(
                !civic()
                    .iter()
                    .any(|&o| overlaps(b, o, -0.001) || o.contains(lot.door, PAD)),
                "page {seed}, public obstruction {lot:?}"
            );
            assert!(
                lots[..i].iter().all(
                    |&other| !overlaps(b, other.block, 1.13) && lot.door.dist(other.door) >= 1.
                )
            );
            assert!(lots.iter().all(|l| !l.block.contains(lot.door, PAD)));
            for k in patch(lot.door, lot.yard().half) {
                assert!(land.open[k] && !lots.iter().any(|l| l.block.contains(point(k), 0.)));
                assert!(land.slope[k] <= 0.32, "page {seed}, steep yard {i}");
                dry = dry.min(land.height[k] - harbor::SEA);
            }
            let wall = b.top - land.level(b.center);
            assert!((3.0..=5.8).contains(&wall));
            if (lot.door.x - lane(lot.door.z + COUNTRY)).abs() > 8. {
                back += 1;
            }
            let x = lane(lot.door.z + COUNTRY);
            if lots.iter().enumerate().any(|(j, other)| {
                let wall = other.block;
                i != j
                    && (lot.door.z - wall.center.z).abs() < wall.half.z
                    && (wall.center.x - x) * (wall.center.x - lot.door.x) < 0.
            }) {
                hidden += 1;
            }
            frontage[face] += 1;
        }
        assert!(
            hidden >= 3 && back >= 4 && frontage.iter().filter(|&&n| n > 0).count() >= 3,
            "page {seed} is one street, {back} back doors, faces {frontage:?}"
        );
        // Compare ground occupation and tread independently of plot order
        // and sub-metre shifts in the footprint centres.
        let centers: Vec<_> = lots.iter().map(|lot| lot.block.center).collect();
        for (earlier, old, wear) in &self.previous {
            let similar = centers
                .iter()
                .filter(|&&q| old.iter().any(|&v| q.dist(v) <= 1.))
                .count();
            let changed = wear
                .iter()
                .zip(&plan.wear)
                .filter(|&(&a, &b)| (a >= 100) != (b >= 100))
                .count();
            assert!(
                3 * similar < 2 * centers.len().min(old.len()) && changed >= CELLS / 20,
                "pages {earlier}/{seed} share {similar} centres, only {changed} differing path samples"
            );
        }
        self.previous.push((seed, centers, plan.wear.clone()));
        let busiest = plan.wear.iter().filter(|&&v| v >= 192).count();
        let steepest = (0..CELLS)
            .filter(|&i| seen[i])
            .map(|i| land.slope[i])
            .fold(0., f32::max);
        println!(
            "page {seed:2}  {} lots, {hidden} screened from cartway, faces {frontage:?}, lowest yard +{dry:.2} m, steepest tread {steepest:.3}, {busiest} busy samples",
            lots.len()
        );
    }

    pub fn compare_density(&self) {
        let mut pairs = vec![];
        for (i, (seed, current, _)) in self.previous.iter().enumerate() {
            let cells = density(current);
            for (other, previous, _) in &self.previous[..i] {
                let shared: usize = cells
                    .into_iter()
                    .zip(density(previous))
                    .map(|(a, b)| a.min(b))
                    .sum();
                let union = current.len() + previous.len() - 2 - shared;
                pairs.push((shared as f32 / union as f32, other, seed));
            }
        }
        pairs.sort_by(|a, b| a.0.total_cmp(&b.0));
        let (peak, a, b) = pairs.last().unwrap();
        let median = (pairs[(pairs.len() - 1) / 2].0 + pairs[pairs.len() / 2].0) * 0.5;
        println!(
            "{} pairs, neighbourhood overlap median {median:.3}, highest {peak:.3} on {a}/{b}",
            pairs.len()
        );
        assert!(
            median < 0.59,
            "repeated settlement pattern across the batch"
        );
    }

    pub fn finish(self) {
        self.compare_density();
        let mut counts: Vec<_> = self
            .previous
            .iter()
            .map(|(_, lots, _)| lots.len())
            .collect();
        assert_eq!(counts.len(), valley::PAGES);
        counts.sort_unstable();
        let min = counts[0];
        let median = (counts[counts.len() / 2] + counts[(counts.len() - 1) / 2]) as f32 * 0.5;
        let max = counts[counts.len() - 1];
        let doors = counts.iter().sum::<usize>();
        assert!(
            doors >= 835,
            "fewer accessible doors than the original survey"
        );
        assert!(max - min >= 3);
        println!(
            "{} distinct towns, {min}–{max} buildings, median {median}, {doors} reachable doors",
            counts.len()
        );
    }
}

pub(super) fn trunk(land: &Land) {
    for offset in [-1.5, -1., -0.5, 0., 0.5, 1., 1.5] {
        let q = LANDING + p(offset, 0.);
        assert_eq!(land.level(q), harbor::DECK, "gap under pier end");
    }
    let mut peak = 0f32;
    for row in node(LANDING) / WIDTH..ROWS {
        let z = point(row * WIDTH).z;
        for side in [-0.6, 0., 0.6] {
            let q = p(lane(z + COUNTRY) + side, z);
            let i = node(q);
            assert!(
                land.open[i],
                "blocked cartway {q:?}, slope {}",
                land.slope[i]
            );
            peak = peak.max(land.slope[i]);
        }
    }
    assert!(peak < 0.42);
    assert!(land.height[node(land.beach)] < harbor::SEA + 0.90);
    assert!(land.west.z < START.z);
    assert!(land.level(harbor::BEACON) > harbor::SEA + 2.);
    println!(
        "loaded cartway peak grade {peak:.3}, west shingle at {:?}",
        land.beach
    );
}
