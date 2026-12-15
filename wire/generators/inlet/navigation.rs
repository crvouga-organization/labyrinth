//! Score actual sea approaches and the coastal watch long after erosion.
use super::*;
use access::{Walk, contains, patch};

// Survey dimensions in metres, shore to bow, moving arrival, minimum
// draft plus 20 cm. The last two agree with harbor and basin::landing.
pub(super) const PIER: f32 = 14.5;
pub(super) const RUN: f32 = 27.;
pub(super) const DRAFT: f32 = SEA - (DECK - 2. * 0.97) + 0.20;

pub(super) fn berth(q: P) -> P {
    q - p(0., PIER + harbor::HALF.z)
}

// Conservative bound over the full hull sweep, including every vertex
// of a triangle touched by the hull at any time, bow and stern included.
pub(super) fn depth(land: &Land, landing: P) -> f32 {
    let a = berth(landing) - harbor::HALF - p(0., RUN);
    let b = berth(landing) + harbor::HALF;
    if !inside(a) || !inside(b) {
        return 0.;
    }
    let x = ((a.x - WEST) / STEP).floor() as usize..=((b.x - WEST) / STEP).ceil() as usize;
    let z = ((a.z - SOUTH) / STEP).floor() as usize..=((b.z - SOUTH) / STEP).ceil() as usize;
    let mut value = f32::INFINITY;
    for r in z {
        for c in x.clone() {
            value = value.min(SEA - land.cells[r * WIDTH + c].h);
        }
    }
    value
}

#[derive(Clone, Copy, Debug)]
pub(super) struct Landing {
    pub at: P,
    pub score: f32,
    pub fetch: f32,
    pub depth: f32,
    pub fresh: f32,
    pub dry: f32,
    pub grade: f32,
}

pub(super) fn harbors(land: &Land) -> Vec<Landing> {
    let mut ports = vec![];
    for (i, cell) in land.cells.iter().enumerate() {
        let at = point(i);
        if cell.h < SEA + 0.33
            || (cell.h - DECK).abs() > 0.50
            || at.z > NORTH - 45.
            || at.x.abs() > EAST - 10.
        {
            continue;
        }
        let depth = depth(land, at);
        if depth < DRAFT || land.water(at).is_some() {
            continue;
        }
        let fresh = land
            .river
            .iter()
            .filter(|s| s.level > SEA + 0.72)
            .map(|s| s.at.dist(at))
            .fold(f32::INFINITY, f32::min);
        if fresh > 54. {
            continue;
        }
        let Some((_, grade)) = patch(land, at + p(0., 3.), p(1.55, 3.), 0.19) else {
            continue;
        };
        if grade > 0.35 {
            continue;
        }
        // Pier can meet a short bank ramp. It cannot tunnel through a spit.
        if (2..=15).any(|j| {
            [-1.55, 0., 1.55]
                .into_iter()
                .any(|x| land.height(at + p(x, -(j as f32))) > DECK + 0.12)
        }) {
            continue;
        }
        let fetch = river::fetch(land, berth(at));
        let mut dry = 0.;
        let mut total = 0.;
        for z in (6..=76).step_by(6) {
            for x in (-42..=42).step_by(6) {
                let q = at + p(x as f32, z as f32);
                total += 1.;
                if !inside(q) {
                    continue;
                }
                let j = node(q);
                let c = &land.cells[j];
                if c.h > SEA + 0.88 && c.soil.flood < 0.25 && land.grade(j) < 0.23 {
                    dry += 1.;
                }
            }
        }
        dry /= total;
        let score = 0.82 * (100. - fetch) + 30. * dry + 2.3 * depth.min(3.3)
            - 0.39 * fresh
            - 15. * grade
            - 10. * (cell.h - DECK).abs()
            - 2. * cell.soil.flood;
        ports.push(Landing {
            at,
            score,
            fetch,
            depth,
            fresh,
            dry,
            grade,
        });
    }
    ports.sort_by(|a, b| b.score.total_cmp(&a.score));
    ports
}

// Terrain is linear inside every triangle. Check the segment endpoints
// on every grid line in x, z and x-z, including the internal diagonals.
pub(super) fn visible(land: &Land, a: P, y: f32, b: P, h: f32) -> bool {
    for (lo, hi) in [(a.x, b.x), (a.z, b.z), (a.x - a.z, b.x - b.z)] {
        let start = (lo.min(hi) / STEP).floor() as i32 + 1;
        let end = (lo.max(hi) / STEP).ceil() as i32;
        for k in start..end {
            let t = (k as f32 * STEP - lo) / (hi - lo);
            if land.height(a + (b - a) * t) >= mix(y, h, t) {
                return false;
            }
        }
    }
    true
}

// First shoals on both sides, viewed from along the moving approach.
pub(super) fn hazards(land: &Land, landing: P) -> Vec<P> {
    let mut shoals = vec![];
    for step in 0..=3 {
        let q = berth(landing) - p(0., step as f32 * RUN / 3.);
        for side in [-1., 1.] {
            for k in 1..=90 {
                let a = q + p(side * k as f32, 0.);
                if !inside(a) {
                    break;
                }
                if SEA - land.height(a) < DRAFT {
                    shoals.push(a);
                    break;
                }
            }
        }
    }
    shoals
}

pub(super) fn lamp(land: &Land, at: P) -> f32 {
    // Conservative during fitting for either an absolute or base-relative lamp.
    harbor::LIGHT.min(land.height(at) + harbor::LIGHT)
}

pub(super) fn seen(land: &Land, light: P, landing: P) -> bool {
    let y = lamp(land, light);
    (0..=9).all(|k| {
        let q = berth(landing) - p(0., RUN * k as f32 / 9.);
        visible(land, light, y, q, DECK + 1.6)
    })
}

pub(super) fn beacon(land: &Land, s: Site, walk: &Walk) -> Option<(P, usize, usize)> {
    let shoals = hazards(land, s.landing);
    let access = walk.cost(s.landing, None, Some(choices::ends(s.bridge, s.across)));
    let mut best = f32::NEG_INFINITY;
    let mut found = None;
    for i in 0..CELLS {
        let q = point(i);
        let d = q.dist(berth(s.landing));
        let height = land.cells[i].h;
        if height < SEA + 1.7
            || d > 115.
            || q.z > s.landing.z + 24.
            || q.dist(s.landing) < 13.
            || access.to(q) > 200.
            || height >= harbor::LIGHT - 3.
            || land.grade(i) > 0.31
        {
            continue;
        }
        if contains(s.origin, q, 0.)
            && [s.market, s.well, s.wheel, s.exit, s.bridge]
                .into_iter()
                .any(|a| q.dist(a) < 10.)
        {
            continue;
        }
        let mut sea = 0;
        for dir in [p(1., 0.), p(0.707, 0.707), p(0., 1.), p(-0.707, 0.707)] {
            for sign in [-1., 1.] {
                let w = q + dir * (sign * 24.);
                if inside(w) && land.height(w) < SEA {
                    sea += 1;
                }
            }
        }
        if sea == 0 {
            continue;
        }
        let Some((relief, grade)) = patch(land, q, p(2.2, 2.2), 1.2) else {
            continue;
        };
        if relief > 1.3 || grade > 0.36 || !seen(land, q, s.landing) {
            continue;
        }
        let marked = shoals
            .iter()
            .filter(|&&a| visible(land, q, lamp(land, q), a, SEA + 0.5))
            .count();
        if marked == 0 {
            continue;
        }
        let score = 1.3 * (height - SEA) + 3.1 * sea as f32 + 2.8 * marked as f32
            - 0.065 * access.to(q)
            - 0.039 * d
            - 1.8 * relief;
        if score > best {
            best = score;
            found = Some((q, marked, shoals.len()));
        }
    }
    found
}
