//! Check room for open country without selecting a farm, pond or road.
//! A cart may leave through the actual exit. It cannot cross the future
//! town square or slip diagonally between the banks of a stream.
use super::*;
use reserve::{Counts, cardinal};

pub(super) struct Country {
    pub linked: Vec<bool>,
    pub area: usize,
    pub low: P,
    pub high: P,
    dry: Counts,
    plots: Vec<P>,
    hollows: Vec<P>,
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
            linked,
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
            let row = i.wrapping_add_signed(z * WIDTH as isize);
            inner += self.dry.over(row, x, 0, 0) as usize;
        }
        self.area - inner * 4
    }

    pub fn capacity(&self, center: P) -> (usize, bool) {
        let far = |&&q: &&P| {
            let d = q - center;
            p((d.x.abs() - 34.).max(0.), (d.z.abs() - 20.).max(0.)).len() >= 200.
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
                    && ((q.x - low.x).abs().max((q.x - high.x).abs()) >= 72.
                        || (q.z - low.z).abs().max((q.z - high.z).abs()) >= 58.)
            });
        (plots, pond)
    }
}
