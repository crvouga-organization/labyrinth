//! Daily walks between the town sill, working beds, fold and water.
//! Survey coordinates and clearances are in metres. Only a live obstruction
//! needs a detour. All ordinary headings and ground checks are baked.
use crate::{P, lanes, p, worlds};
use std::sync::OnceLock;

#[doc(hidden)]
pub mod format;
pub mod journey;
use format::{Cell, GOALS, MAGIC, STEP};

pub(crate) static BUNDLED: &[u8] = include_bytes!("../../content/current/husbandry.pack");

/// A historical footway. Keep the same smooth shoulders for pigment,
/// grass suppression and contact sound. Avoid double pressure at joins.
#[derive(Clone, Copy, Debug)]
pub struct Tread {
    pub a: P,
    pub b: P,
    pub half_width: f32,
    pub pressure: f32,
}

impl Tread {
    pub fn wear(self, at: P) -> f32 {
        let u = (distance(at, self.a, self.b) / self.half_width).min(1.);
        self.pressure * (1. - u * u * (3. - 2. * u))
    }
}

fn distance(q: P, a: P, b: P) -> f32 {
    let axis = b - a;
    let t = (q - a).dot(axis) / axis.dot(axis).max(0.000001);
    q.dist(a + axis * t.clamp(0., 1.))
}

pub struct Farm {
    /// First claim on a day's work, from the installed household ledger.
    pub farmer: usize,
    /// Unit X direction to the more productive drill. The other verge
    /// carries passing traffic so people can meet without trampling ears.
    pub crop_side: f32,
    /// The town's street field takes over here, in either direction.
    pub town: P,
    pub gate: P,
    /// Near drills, harvest contact and far drills, in walking order.
    pub rows: [P; 3],
    pub pasture: P,
    pub graze: [P; 6],
    pub shelter: P,
    /// Unit vector down the open aisle toward the pasture.
    pub outward: P,
    /// Hoof support is dry. The muzzle reaches the adjacent wet point.
    pub drink: P,
    pub water: P,
    pub water_y: f32,
    cells: Box<[Cell]>,
    treads: Box<[Tread]>,
    tread_min: P,
    tread_max: P,
    tread_reach: f32,
}

pub fn site(seed: u64) -> &'static Farm {
    static BANK: OnceLock<Box<[Farm]>> = OnceLock::new();
    let id = worlds::slot(seed);
    &BANK.get_or_init(|| {
        let bytes = crate::content::read("husbandry", BUNDLED, MAGIC, format::LIMIT)
            .expect("validate farm walks with python3 tools/content.py check");
        assert!(
            crate::content::compatible("husbandry", &bytes, BUNDLED),
            "incompatible livestock survey"
        );
        let mut data = bytes.as_ref();
        let farms = worlds::installed()
            .iter()
            .map(|&id| format::read(id, &mut data))
            .collect();
        assert!(data.is_empty(), "trailing farm data");
        farms
    })[id]
}

impl Farm {
    pub fn segments(&self) -> impl Iterator<Item = (P, P)> + '_ {
        self.treads().map(|t| (t.a, t.b))
    }

    pub fn treads(&self) -> impl Iterator<Item = Tread> + '_ {
        self.treads.iter().copied()
    }

    pub fn wear(&self, at: P) -> f32 {
        if at.x < self.tread_min.x
            || at.x > self.tread_max.x
            || at.z < self.tread_min.z
            || at.z > self.tread_max.z
        {
            return 0.;
        }
        // Edges are written in survey row order. Include the full step
        // as well as the widest shoulder, even outside the walking cells.
        let r = self.tread_reach;
        let first = self.treads.partition_point(|t| t.a.z < at.z - r);
        self.treads[first..]
            .iter()
            .take_while(|t| t.a.z <= at.z + r)
            .filter(|t| (t.a.x - at.x).abs() <= r)
            .map(|t| t.wear(at))
            .fold(0., f32::max)
    }

    fn goals(&self) -> [P; GOALS] {
        let [near, crop, far] = self.rows;
        [
            self.town,
            self.gate,
            near,
            crop,
            far,
            self.pasture,
            self.shelter,
            self.drink,
        ]
    }

    fn destination(&self, q: P) -> usize {
        // A grass tuft can be nearer the river than the patch centre.
        // Every tuft has a certified approach through its own pasture.
        if self.graze.contains(&q) {
            return 5;
        }
        let goals = self.goals();
        (0..GOALS)
            .min_by(|&i, &j| goals[i].dist(q).total_cmp(&goals[j].dist(q)))
            .unwrap()
    }

    fn cell(&self, q: P) -> Option<usize> {
        if !crate::inlet::inside(q) {
            return None;
        }
        let key = format::key(q);
        self.cells.binary_search_by_key(&key, |cell| cell.key).ok()
    }

    /// Includes the clear shoulders of working trails and the grazing
    /// ground. The compiler erodes solids by the body and half cell diagonal.
    pub fn clear(&self, at: P) -> bool {
        self.cell(at).is_some()
    }

    fn step(&self, i: usize, d: u8) -> Option<usize> {
        let &(x, z) = lanes::DIRECTIONS.get(d as usize)?;
        let cell = self.cells[i];
        if cell.exits & (1 << d) == 0 {
            return None;
        }
        self.cell(cell.at() + p(x as f32, z as f32) * STEP)
    }

    /// A walking sweep, including diagonal corner clearance. This says
    /// nothing about optical visibility beyond the surveyed paths.
    pub fn clear_line(&self, a: P, b: P) -> bool {
        let Some(mut i) = self.cell(a) else {
            return false;
        };
        if !self.clear(b) {
            return false;
        }
        let n = (a.dist(b) / (0.5 * STEP)).ceil() as usize;
        for k in 1..=n {
            let Some(j) = self.cell(a + (b - a) * (k as f32 / n as f32)) else {
                return false;
            };
            if i != j {
                let delta = (self.cells[j].at() - self.cells[i].at()) * (1. / STEP);
                let dir = (delta.x as i32, delta.z as i32);
                let Some(d) = lanes::DIRECTIONS.iter().position(|&v| v == dir) else {
                    return false;
                };
                if self.cells[i].exits & (1 << d) == 0 {
                    return false;
                }
                i = j;
            }
        }
        true
    }

    /// Horizontal trail length, including the approach from a grazing or
    /// resting point. Inaccessible trips cannot pass a daylight budget.
    pub fn metres(&self, from: P, to: P) -> f32 {
        let Some(mut i) = self.cell(from) else {
            return f32::INFINITY;
        };
        let goal = self.destination(to);
        if (from == to || to != self.goals()[goal] && from.dist(to) <= 8.)
            && self.clear_line(from, to)
        {
            return from.dist(to);
        }
        let mut length = from.dist(self.cells[i].at());
        for _ in 0..self.cells.len() {
            let q = self.cells[i].at();
            if q == self.goals()[goal] && self.clear_line(q, to) {
                return length + q.dist(to);
            }
            let Some(j) = self.step(i, self.cells[i].dir(goal)) else {
                break;
            };
            length += q.dist(self.cells[j].at());
            i = j;
        }
        f32::INFINITY
    }

    /// A short look-ahead position. A temporary obstacle is supplied by
    /// the traveller's own observations. An occupied narrow neck can require
    /// waiting when neither shoulder connects around it.
    pub fn lead(&self, at: P, goal: P, blocked: Option<P>) -> Option<P> {
        let start = self.cell(at)?;
        if !self.clear(goal) {
            return None;
        }
        let dir = self.destination(goal);
        // A tuft or bed can sit beyond the three-step look-ahead from
        // its anchor. Once it is in reach, stay on its own clear line.
        if goal != self.goals()[dir]
            && at.dist(goal) <= 8.
            && blocked.is_none_or(|q| distance(q, at, goal) >= BYPASS)
            && self.clear_line(at, goal)
        {
            return Some(goal);
        }
        let mut i = start;
        let mut aim = self.cells[i].at();
        let mut a = at;
        let obstruction = blocked.filter(|&q| q.dist(at) < 4.);
        for k in 0..if obstruction.is_some() { 8 } else { 3 } {
            let j = self.step(i, self.cells[i].dir(dir));
            let b = j.map_or(goal, |next| self.cells[next].at());
            if let Some(q) = obstruction
                && distance(q, a, b) < BYPASS
            {
                // A real footfall starts between cell centres. If the
                // diagonal from it clips the obstacle, regain the survey
                // line before trying to turn round the obstruction.
                return self.detour(at, start, q, dir, goal).or_else(|| {
                    let centre = self.cells[start].at();
                    (centre.dist(at) > 0.015
                        && distance(q, at, centre) >= BYPASS.min(q.dist(at))
                        && self.clear_line(at, centre)
                        && self.detour(centre, start, q, dir, goal).is_some())
                    .then_some(centre)
                });
            }
            if k < 3
                && self.clear_line(at, b)
                && obstruction.is_none_or(|q| distance(q, at, b) >= BYPASS)
            {
                aim = b;
            }
            let Some(next) = j else { break };
            a = b;
            i = next;
        }
        Some(aim)
    }

    fn detour(&self, at: P, start: usize, q: P, goal: usize, end: P) -> Option<P> {
        // Find a downstream point beyond the obstruction. A search is
        // needed only in the traveller's neighbourhood, never island-wide.
        let mut join = start;
        let mut passed = false;
        for _ in 0..16 {
            let Some(next) = self.step(join, self.cells[join].dir(goal)) else {
                break;
            };
            let b = self.cells[next].at();
            passed |= distance(q, self.cells[join].at(), b) < BYPASS;
            join = next;
            if passed && b.dist(q) > 1.45 {
                break;
            }
        }
        let target = if self.cells[join].at() == self.goals()[goal] {
            self.cell(end)?
        } else {
            join
        };
        if self.cells[target].at().dist(q) < BYPASS {
            return None;
        }
        // Half-metre cells within five metres of the observed blocker.
        const R: i32 = 10;
        const W: usize = (2 * R + 1) as usize;
        let index = |i: usize| {
            let r = (self.cells[i].at() - q) * (1. / STEP);
            let (x, z) = (r.x.round() as i32 + R, r.z.round() as i32 + R);
            (x >= 0 && x < W as i32 && z >= 0 && z < W as i32).then(|| z as usize * W + x as usize)
        };
        let mut seen = [false; W * W];
        let mut queue = [(0u16, 0u16); W * W];
        seen[index(start)?] = true;
        queue[0] = (start as u16, start as u16);
        let mut tail = 1;
        for head in 0..W * W {
            if head == tail {
                break;
            }
            let (i, first) = queue[head];
            let i = i as usize;
            let a = if i == start { at } else { self.cells[i].at() };
            for d in 0..8 {
                let Some(j) = self.step(i, d) else { continue };
                let Some(k) = index(j) else { continue };
                if seen[k] {
                    continue;
                }
                let b = self.cells[j].at();
                if distance(q, a, b) < BYPASS.min(q.dist(a))
                    || (q.dist(a) < BYPASS && q.dist(b) <= q.dist(a))
                    || (i == start && !self.clear_line(a, b))
                {
                    continue;
                }
                let first = if i == start { j as u16 } else { first };
                if j == target {
                    return Some(self.cells[first as usize].at());
                }
                seen[k] = true;
                queue[tail] = (j as u16, first);
                tail += 1;
            }
        }
        None
    }
}

pub const BYPASS: f32 = 2. * crate::stock::BODY_RADIUS + 0.12;
/// The loaded lane must leave a clear shoulder even when the blocker
/// stops right in the middle. Round both shoulders out to whole cells.
pub const PASSING_WIDTH: f32 = 2. * (BYPASS / STEP).ceil() * STEP;
