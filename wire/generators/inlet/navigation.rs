//! Score actual sea approaches and the coastal watch long after erosion.
use super::*;
use access::{Walk, contains, patch};

// Survey dimensions in metres, shore to bow, moving arrival, minimum
// draft plus 20 cm. The last two agree with harbor and basin::landing.
pub(super) const PIER: f32 = harbor::PIER_HALF.z * 2.;
pub(super) const RUN: f32 = 27.;
pub(super) const HEADINGS: usize = 36;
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
    pub heading: usize,
    pub frame: Frame,
    pub catchment: usize,
    pub score: f32,
    pub fetch: f32,
    pub depth: f32,
    pub fresh: f32,
    pub dry: f32,
    pub grade: f32,
    pub fertility: f32,
    pub supply: f32,
}

impl Landing {
    pub fn geographic(self) -> P {
        self.frame.geographic(self.at)
    }
}

#[derive(Default)]
pub(super) struct Coast {
    pub ranked: Vec<Landing>,
    pub tested: [usize; 8],
    pub navigable: [usize; 8],
    pub dry: usize,
    pub fresh: usize,
    interleaved_at: Option<usize>,
}

impl Coast {
    pub fn primary(&self) -> &[Landing] {
        &self.ranked[..self.interleaved_at.unwrap_or(self.ranked.len())]
    }

    // Keep the first ranking intact for the closure experiment. A second
    // search over this coast must apply the same order and exclusion to
    // both sets of bearings without sounding or counting the coast twice.
    pub fn interleave(&mut self, survey: &Survey) -> &[Landing] {
        let first = self.primary().len();
        if self.interleaved_at.is_none() {
            self.interleaved_at = Some(first);
            sound(survey, self, 0.5);
        }
        &self.ranked[first..]
    }
}

// A loaded cutter needs room to turn on the way into the roadstead.
// Erode the depth mask by the circumscribed radius, then flood from the
// open sea. A deep inland pool or a basin behind a bar cannot qualify.
fn chart(land: &Land) -> Vec<bool> {
    let hull = (harbor::HALF.len() / STEP).ceil() as usize;
    let deep = |i: usize| SEA - land.cells[i].h >= DRAFT;
    let room = (0..CELLS)
        .map(|i| deep(i) && around(i, hull).all(deep))
        .collect::<Vec<_>>();
    river::ocean(|i| room[i])
}

// The final game grid will retain every one of these supporting vertices.
// The geographic preflight is conservative to within the 1 mm roundoff.
fn approach(land: &Land, frame: Frame, at: P, chart: &[bool]) -> Option<f32> {
    let start = frame.geographic(berth(at) - p(0., RUN));
    if !inside(start) || !chart[node(start)] {
        return None;
    }
    let port = berth(at);
    let lo = port - harbor::HALF - p(0., RUN);
    let hi = port + harbor::HALF;
    if !inside(lo) || !inside(hi) {
        return None;
    }
    let mut depth = f32::INFINITY;
    for z in ((lo.z / STEP).floor() as i32..=(hi.z / STEP).ceil() as i32).rev() {
        for x in (lo.x / STEP).floor() as i32..=(hi.x / STEP).ceil() as i32 {
            let q = frame.geographic(p(x as f32, z as f32) * STEP);
            if inside(q) {
                depth = depth.min(SEA - land.height(q));
                if depth < DRAFT + 0.001 {
                    return None;
                }
            }
        }
    }
    Some(depth)
}

fn quay(land: &Land, frame: Frame, at: P) -> Option<f32> {
    let sample = |x, z| frame.geographic(at + p(x, z));
    for j in 2..=15 {
        for side in [-harbor::PIER_HALF.x, 0., harbor::PIER_HALF.x] {
            let q = sample(side, -(j as f32));
            if inside(q) && land.height(q) > DECK + 0.12 {
                return None;
            }
        }
    }
    let mut grade = 0f32;
    for j in 0..=3 {
        for x in [-2., 0., 2.] {
            let z = STEP * j as f32;
            let q = sample(x, z);
            if !access::dry(land, q, 0.19) {
                return None;
            }
            let h = land.height(q);
            if j > 0 {
                grade = grade.max((h - land.height(sample(x, z - STEP))).abs() / STEP);
            }
            if x > -2. {
                grade = grade.max((h - land.height(sample(x - STEP, z))).abs() / STEP);
            }
        }
    }
    (grade <= 0.34).then_some(grade)
}

// Sample all dry deck-height banks with a full compass of approaches.
// The prevailing weather sets the zero of a ten-degree compass rose.
// No geographic quadrant, laboratory route or port is favoured.
pub(super) fn harbors(survey: &Survey) -> Coast {
    let mut coast = Coast::default();
    sound(survey, &mut coast, 0.);
    coast
}

// Phase is a fraction of the compass interval. Heading indices identify
// frames within a single pass. Only that pass competes on score.
fn sound(survey: &Survey, coast: &mut Coast, phase: f32) {
    let land = &survey.land;
    let soundings = chart(land);
    let first = coast.ranked.len();
    let mut tested = vec![false; HEADINGS * CELLS];
    let turns: [P; HEADINGS] = std::array::from_fn(|i| {
        let (x, z) = ((i as f32 + phase) * std::f32::consts::TAU / HEADINGS as f32).sin_cos();
        land.wind * z + p(land.wind.z, -land.wind.x) * x
    });
    let supply: Vec<Vec<_>> = land
        .rivers
        .iter()
        .map(|course| {
            course
                .iter()
                .map(|s| {
                    let i = course.partition_point(|r| r.distance < s.distance + 16.);
                    if i == course.len() || s.level < SEA + 0.60 {
                        return 0.;
                    }
                    let up = course[i - 1].interpolate(
                        course[i],
                        (s.distance + 16. - course[i - 1].distance)
                            / (course[i].distance - course[i - 1].distance),
                    );
                    let head = up.level - s.level;
                    if head < 0.48 {
                        return 0.;
                    }
                    9.81 * head * s.discharge
                })
                .collect()
        })
        .collect();
    for (i, cell) in land.cells.iter().enumerate() {
        let q = point(i);
        if cell.h < SEA + 0.33 || (cell.h - DECK).abs() > 0.50 || land.water(q).is_some() {
            continue;
        }
        let sector = ((q - survey.origin).yaw().rem_euclid(std::f32::consts::TAU) * 8.
            / std::f32::consts::TAU) as usize;
        for (heading, forward) in turns.into_iter().enumerate() {
            let frame = Frame {
                origin: survey.origin,
                north: p(-forward.x, forward.z),
            };
            let local = frame.game(q);
            if !inside(local) {
                continue;
            }
            let j = node(local);
            let index = heading * CELLS + j;
            if tested[index] {
                continue;
            }
            tested[index] = true;
            coast.tested[sector.min(7)] += 1;
            let at = point(j);
            let geo = frame.geographic(at);
            if !access::dry(land, geo, 0.33) {
                continue;
            }
            let mismatch = (land.height(geo) - DECK).abs();
            if mismatch > 0.50 {
                continue;
            }
            let Some(depth) = approach(land, frame, at, &soundings) else {
                continue;
            };
            coast.navigable[sector.min(7)] += 1;
            let Some(grade) = quay(land, frame, at) else {
                continue;
            };
            coast.dry += 1;
            let mut nearby = vec![];
            for (catchment, river) in land.rivers.iter().enumerate() {
                let mut fresh = f32::INFINITY;
                let mut power = 0f32;
                let mut bearing = (f32::INFINITY, f32::NEG_INFINITY);
                for (k, s) in river.iter().enumerate() {
                    if s.level > SEA + 0.72 {
                        fresh = fresh.min(s.at.dist(geo));
                    }
                    let d = frame.game(s.at) - at;
                    if d.x.abs() < 76. && d.z > -14. && d.z < 82. {
                        let v =
                            river[(k + 1).min(river.len() - 1)].at - river[k.saturating_sub(1)].at;
                        let alignment = forward.dot(v.unit());
                        if alignment > 0.69 {
                            bearing.0 = bearing.0.min(s.distance);
                            bearing.1 = bearing.1.max(s.distance);
                            if supply[catchment][k] >= 1. {
                                power = power.max(supply[catchment][k].sqrt() * alignment.powi(3));
                            }
                        }
                    }
                }
                if fresh <= 54. && power > 0. && bearing.1 - bearing.0 > 8. {
                    nearby.push((catchment, fresh, power));
                }
            }
            if nearby.is_empty() {
                continue;
            }
            coast.fresh += 1;
            let fetch = habitat::fetch(land, frame.geographic(berth(at)));
            let mut dry = 0.;
            let mut fertility = 0.;
            let mut total = 0.;
            for z in (6..=76).step_by(6) {
                for x in (-42..=42).step_by(6) {
                    let g = frame.geographic(at + p(x as f32, z as f32));
                    total += 1.;
                    if !inside(g) {
                        continue;
                    }
                    let j = node(g);
                    let c = &land.cells[j];
                    if c.h > SEA + 0.88
                        && c.soil.flood < 0.25
                        && land.grade(j) < 0.23
                        && land.water(g).is_none()
                    {
                        dry += 1.;
                        fertility += c.soil.fertility;
                    }
                }
            }
            dry /= total;
            fertility /= total;
            for (catchment, fresh, supply) in nearby {
                // An outlying port leaves open country between the
                // waterfront and the interior uplands. This is a soft
                // preference in all directions, never a coordinate gate.
                let country = ease((at.len() - 272.) / 108.);
                let inland = -at.z / at.len().max(1.);
                let score = 0.68 * (100. - fetch)
                    + 37. * country
                    + 19. * inland
                    + 46. * dry
                    + 10. * fertility
                    + 2.3 * depth.min(3.3)
                    + 4. * supply.min(3.)
                    - 0.32 * fresh
                    - 19. * grade
                    - 15. * mismatch
                    - 3. * cell.soil.flood;
                coast.ranked.push(Landing {
                    heading,
                    frame,
                    at,
                    catchment,
                    score,
                    fetch,
                    depth,
                    fresh,
                    dry,
                    grade,
                    fertility,
                    supply,
                });
            }
        }
    }
    coast.ranked[first..].sort_by(|a, b| b.score.total_cmp(&a.score));
}

// Terrain is linear inside every triangle. Check the segment endpoints
// on every grid line in x, z and x-z, including the internal diagonals.
pub(super) fn clear(a: P, b: P, test: impl Fn(P, f32) -> bool) -> bool {
    for (lo, hi) in [(a.x, b.x), (a.z, b.z), (a.x - a.z, b.x - b.z)] {
        let start = (lo.min(hi) / STEP).floor() as i32 + 1;
        let end = (lo.max(hi) / STEP).ceil() as i32;
        for k in start..end {
            let t = (k as f32 * STEP - lo) / (hi - lo);
            if !test(a + (b - a) * t, t) {
                return false;
            }
        }
    }
    true
}

pub(super) fn visible(land: &Land, a: P, y: f32, b: P, h: f32) -> bool {
    clear(a, b, |q, t| land.height(q) < mix(y, h, t))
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
    for i in around(node(s.landing), 67) {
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
            && [
                s.market,
                s.well,
                s.wheel,
                s.wheel + MILL_OFFSET,
                s.exit,
                s.bridge,
            ]
            .into_iter()
            .any(|a| q.dist(a) < 10.)
        {
            continue;
        }
        let delta = q - s.bridge;
        if delta.x.abs() < 11.2 && delta.z.abs() < 3.85 {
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
