//! Check room for open country without selecting a farm, pond or road.
//! A cart may leave through the actual exit. It cannot cross the future
//! town square or slip diagonally between the banks of a stream.
use super::*;
use reserve::{Counts, cardinal};

pub(super) struct Country {
    pub cargo: Vec<u32>,
    pub area: usize,
    pub low: P,
    pub high: P,
    dry: Counts,
    plots: Vec<P>,
    hollows: Vec<P>,
}

// Cardinal strips cover a 4 m swath on the two-metre terrain lattice.
// Test longitudinal grade on all three lines and transverse grade across
// both end sections. Within each triangle the two gradients are constant,
// so no intermediate wheel or carrier contact can exceed either limit.
pub(super) fn strip(land: &Land, i: usize, j: usize) -> bool {
    let side = if i / WIDTH == j / WIDTH { WIDTH } else { 1 };
    let h = |k: usize| land.cells[k].h;
    for (a, b) in [(i - side, j - side), (i, j), (i + side, j + side)] {
        for k in [a, b] {
            let c = land.cells[k];
            if c.h < SEA + bays::FREEBOARD || (c.stage != NO_RIVER && elevation(c.stage) > c.h) {
                return false;
            }
        }
        if (h(a) - h(b)).abs() > bays::GRADE * STEP
            || (h(i) - h(a)).abs() > 0.55 * STEP
            || (h(j) - h(b)).abs() > 0.55 * STEP
        {
            return false;
        }
    }
    true
}

pub(super) fn carry(land: &Land, mut queue: Vec<usize>, linked: &[bool]) -> Vec<u32> {
    let mut steps = vec![u32::MAX; CELLS];
    for &start in &queue {
        steps[start] = 0;
    }
    let mut pos = 0;
    while pos < queue.len() {
        let i = queue[pos];
        pos += 1;
        for j in cardinal(i) {
            if steps[j] != u32::MAX || !linked[j] || !strip(land, i, j) {
                continue;
            }
            steps[j] = steps[i] + 1;
            queue.push(j);
        }
    }
    steps
}

impl Country {
    pub fn measure(land: &Land, s: Site) -> Self {
        let start = node(s.exit);
        let mut linked = vec![false; CELLS];
        let mut queue = Vec::with_capacity(CELLS / 3);
        linked[start] = true;
        queue.push(start);
        let mut low = s.exit;
        let mut high = s.exit;
        let mut pos = 0;
        while pos < queue.len() {
            let i = queue[pos];
            pos += 1;
            let q = point(i);
            low.x = low.x.min(q.x);
            low.z = low.z.min(q.z);
            high.x = high.x.max(q.x);
            high.z = high.z.max(q.z);
            for j in cardinal(i) {
                if linked[j] {
                    continue;
                }
                let p = point(j);
                let c = land.cells[j];
                if c.h <= SEA + 0.35
                    || (c.stage != NO_RIVER && elevation(c.stage) > c.h)
                    || (c.h - land.cells[i].h).abs() > STEP * 0.48
                    || p.dist(s.beacon) < 5.
                {
                    continue;
                }
                if access::contains(s.origin, p, 0.) && (p.x != s.exit.x || p.z < s.exit.z) {
                    continue;
                }
                linked[j] = true;
                queue.push(j);
            }
        }
        let dry = Counts::new(|i| linked[i]);
        let blocked = Counts::new(|i| {
            !linked[i]
                || land.cells[i].h < SEA + 0.55
                || access::contains(s.origin, point(i), 0.)
                || cardinal(i)
                    .iter()
                    .any(|&j| (land.cells[j].h - land.cells[i].h).abs() > 0.54 * STEP)
        });
        let mut plots = vec![];
        let mut hollows = vec![];
        for &i in &queue {
            let q = point(i);
            if q.x.abs() > EAST - 40. || q.z.abs() > NORTH - 40. {
                continue;
            }
            // Screen whole rectangles on the same grid as farming.
            if blocked.over(i, 17, 10, 10) == 0 {
                plots.push(q);
            }
            // An irregular pond can fit even if its catchment has a dry
            // headland. Require a clear 48 m core and at least 86% of the
            // wider 72 m catchment reachable by cart.
            if i % 4 == 0 && blocked.over(i, 12, 12, 12) == 0 && dry.over(i, 18, 18, 18) >= 1178 {
                hollows.push(q);
            }
        }
        Self {
            cargo: carry(land, vec![start], &linked),
            area: queue.len() * 4,
            low,
            high,
            dry,
            plots,
            hollows,
        }
    }

    // Count only connected vertices outside a 200 m circle. No grid
    // resampling or approximation by a containing square is necessary.
    pub fn outside(&self, q: P) -> usize {
        let i = node(q);
        let mut inner = 0;
        for z in -99isize..=99 {
            let x = ((9999 - z * z) as f32).sqrt() as usize;
            inner += self.dry.strip((i / WIDTH) as isize + z, i % WIDTH, x) as usize;
        }
        self.area - inner * 4
    }

    pub fn capacity(&self, center: P, linked: &[bool]) -> (usize, bool) {
        let reached = Counts::new(|i| linked[i]);
        let far = |&&q: &&P| {
            let d = q - center;
            p((d.x.abs() - 34.).max(0.), (d.z.abs() - 20.).max(0.)).len() >= 200.
                && reached.over(node(q), 17, 10, 10) == 35 * 21
        };
        let mut low = p(EAST, NORTH);
        let mut high = p(WEST, SOUTH);
        let mut plots = 0;
        for &q in self.plots.iter().filter(far) {
            plots += 1;
            low.x = low.x.min(q.x);
            low.z = low.z.min(q.z);
            high.x = high.x.max(q.x);
            high.z = high.z.max(q.z);
        }
        let pond = plots > 0
            && self.hollows.iter().any(|&q| {
                q.dist(center) >= 236.
                    && reached.over(node(q), 12, 12, 12) == 25 * 25
                    && reached.over(node(q), 18, 18, 18) >= 1178
                    && ((q.x - low.x).abs().max((q.x - high.x).abs()) >= 72.
                        || (q.z - low.z).abs().max((q.z - high.z).abs()) >= 58.)
            });
        (plots, pond)
    }
}
