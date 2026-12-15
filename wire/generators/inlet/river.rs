//! Outlet competition on the undisturbed terrain. Spring water follows
//! permeable fractures and old storm channels to the connected sea.
use super::*;
use geology::Rock;
use std::{cmp::Reverse, collections::BinaryHeap};

#[derive(Clone, Copy, Debug)]
pub(super) struct Section {
    pub at: P,
    pub level: f32,
    pub discharge: f32,
    pub distance: f32,
    radius: f32,
    depth: f32,
}

impl Section {
    pub fn interpolate(self, b: Self, t: f32) -> Self {
        Self {
            at: self.at + (b.at - self.at) * t,
            level: mix(self.level, b.level, t),
            discharge: mix(self.discharge, b.discharge, t),
            distance: mix(self.distance, b.distance, t),
            radius: mix(self.radius, b.radius, t),
            depth: mix(self.depth, b.depth, t),
        }
    }
}

pub(super) fn ocean(wet: impl Fn(usize) -> bool) -> Vec<bool> {
    let mut seen = vec![false; CELLS];
    if !wet(0) {
        return seen;
    }
    seen[0] = true;
    let mut front = vec![0];
    while let Some(i) = front.pop() {
        for j in neighbors(i) {
            if !seen[j] && (i % WIDTH == j % WIDTH || i / WIDTH == j / WIDTH) && wet(j) {
                seen[j] = true;
                front.push(j);
            }
        }
    }
    seen
}

#[derive(Clone, Copy, Default)]
struct Drain {
    next: usize,
    mouth: usize,
    length: f32,
    area: f32,
}

// Multi-source least-work drainage. Reverse the edges to search inland
// from every tidal outfall at once. Each link has strictly positive cost,
// so a reverse visit accumulates each square metre exactly once.
fn routes(rock: &[Rock]) -> Vec<Drain> {
    let sea = ocean(|i| rock[i].h <= SEA);
    let mut cost = vec![u32::MAX; CELLS];
    let mut links = vec![Drain::default(); CELLS];
    let mut heap = BinaryHeap::new();
    for i in 0..CELLS {
        if sea[i] && neighbors(i).any(|j| !sea[j]) {
            heap.push(Reverse((0, i)));
            links[i].mouth = i;
            links[i].next = i;
            cost[i] = 0;
        }
        if rock[i].h > SEA {
            links[i].area = STEP * STEP;
        }
    }
    let mut order = vec![];
    while let Some(Reverse((work, i))) = heap.pop() {
        if work != cost[i] {
            continue;
        }
        order.push(i);
        for j in neighbors(i) {
            if cost[j] <= work || sea[j] {
                continue;
            }
            let r = rock[j];
            let run = point(j).dist(point(i));
            let sill = (rock[i].h - r.h).max(0.);
            let resistance =
                0.43 + 0.64 * r.hard + 0.57 * (1. - r.seam) + 0.58 / (r.area.max(1) as f32).sqrt();
            let effort = work + ((run * resistance + 13. * sill) * 1000.).round() as u32;
            if effort >= cost[j] {
                continue;
            }
            cost[j] = effort;
            links[j] = Drain {
                next: i,
                mouth: links[i].mouth,
                length: links[i].length + run,
                area: links[j].area,
            };
            heap.push(Reverse((effort, j)));
        }
    }
    for &i in order.iter().rev() {
        if !sea[i] {
            let j = links[i].next;
            links[j].area += links[i].area;
        }
    }
    let drained: f32 = order
        .iter()
        .filter(|&&i| sea[i])
        .map(|&i| links[i].area)
        .sum();
    assert_eq!(
        drained,
        rock.iter().filter(|r| r.h > SEA).count() as f32 * STEP * STEP
    );
    links
}

fn trace(links: &[Drain], mut i: usize) -> Vec<usize> {
    let mut path = vec![i];
    while links[i].next != i {
        i = links[i].next;
        path.push(i);
    }
    path.reverse();
    path
}

// Seepage is strongest where a permeable seam meets a wet, elevated
// outcrop. Adjacent branches compete for the same fractured aquifer.
// A dry gully still receives storm runoff and contributes to the soil.
fn springs(rock: &[Rock], links: &[Drain]) -> Vec<Vec<usize>> {
    let mut candidates = vec![];
    for (i, r) in rock.iter().enumerate() {
        let d = links[i];
        let catchment = links[d.mouth].area;
        if r.h < SEA + 4.6 || r.seam < 0.24 || d.length < 60. || catchment < 700. {
            continue;
        }
        let source = 1.2 * r.seam
            + 1.6 * r.climate
            + 0.55 * (1. - r.hard)
            + 1.3 * ease((r.h - SEA) / 16.)
            + 0.7 * ease(d.area / 500.)
            + 0.47 * ease(catchment / 5000.);
        candidates.push((source, i));
    }
    candidates.sort_unstable_by(|a, b| b.0.total_cmp(&a.0).then(a.1.cmp(&b.1)));
    let mut paths: Vec<Vec<usize>> = vec![];
    let mut used = vec![false; CELLS];
    for (_, i) in candidates {
        let mouth = links[i].mouth;
        if used[i]
            || paths.iter().any(|p| {
                point(p[0]).dist(point(mouth)) < 74.
                    || point(*p.last().unwrap()).dist(point(i)) < 78.
            })
        {
            continue;
        }
        let path = trace(links, i);
        if path
            .iter()
            .any(|&j| used[j] || rock[j].h < SEA - 0.01 && j != mouth)
        {
            continue;
        }
        for &j in &path {
            for k in around(j, 8) {
                if point(k).dist(point(j)) < 16. {
                    used[k] = true;
                }
            }
        }
        paths.push(path);
    }
    paths
}

fn profile(path: &[usize], rock: &[Rock], links: &[Drain]) -> Vec<Section> {
    let mut route: Vec<_> = path.iter().copied().map(point).collect();
    // Round raster stair steps at the scale of a gravel bar. Preserve the
    // measured spring and mouth, and retain true distances around bends.
    for _ in 0..4 {
        let old = route.clone();
        for k in 1..route.len() - 1 {
            route[k] = (old[k - 1] + old[k] * 2. + old[k + 1]) * 0.25;
        }
    }
    migration::migrate(&mut route, |at| {
        let section = Triangle::at(at).expect("room for both banks inside the survey");
        section.sample(|i| {
            let r = rock[i];
            r.h + 0.8 * r.hard - 0.45 * r.fines - 0.36 * r.seam
        })
    });
    let source = rock[*path.last().unwrap()];
    // Peak season discharge in m³/s. A spring supplies the headwater,
    // and each contributing square metre supplies 8 µm/s of runoff.
    let base = 0.098 + 0.19 * source.climate + 0.075 * source.seam;
    let mut distance = 0.;
    let mut sections = vec![];
    for (k, &at) in route.iter().enumerate() {
        if k > 0 {
            distance += at.dist(route[k - 1]);
        }
        let r = rock[path[k]];
        let bank = Triangle::at(at).unwrap().sample(|j| rock[j].h);
        let area = links[path[k]].area;
        let volume = base + 0.000008 * area;
        let load = area / (area + 2400.);
        sections.push(Section {
            at,
            distance,
            level: bank - 0.70 - 0.21 * r.seam,
            discharge: volume,
            radius: 1.96 + 0.21 * load + 0.13 * (r.fines - r.hard),
            depth: 0.72 + 0.11 * load + 0.095 * r.hard,
        });
    }
    // The longitudinal low-water surface cannot climb a sill on the way
    // out. Incise through short obstacles without raising the terrain.
    let original = sections.clone();
    let mut upstream = f32::INFINITY;
    for k in (0..sections.len()).rev() {
        let y = |j: usize| original[j.min(original.len() - 1)].level;
        let mean = (y(k.saturating_sub(1)) + 2. * y(k) + y(k + 1)) * 0.25;
        let level = if k == 0 {
            SEA
        } else {
            mean.min(y(k) + 0.13)
                .min(upstream - 0.013)
                .max(SEA + k as f32 * 0.013)
        };
        sections[k].level = elevation(code(level));
        upstream = level;
    }
    sections
}

fn cross_section(c: &Section, d: f32) -> f32 {
    if d <= c.radius {
        c.level + c.depth * ((d / c.radius).powi(2) - 1.)
    } else {
        c.level + 0.54 * (d - c.radius)
    }
}

// Project the rounded thalweg and its cross-sections onto the requested
// survey lattice. Terrain away from the cut is never modified. The stage
// strip extends beneath the banks so the wet edge can be clipped exactly.
pub(super) fn carve(land: &mut Land) {
    let mut nearest = vec![f32::INFINITY; CELLS];
    let mut cuts = vec![0.; CELLS];
    for course in &land.rivers {
        for pair in course.windows(2) {
            let (a, b) = (pair[0], pair[1]);
            let v = b.at - a.at;
            let direction = v.unit() * -1.;
            for i in around(node(a.at), 5) {
                let q = point(i);
                let t = ((q - a.at).dot(v) / v.dot(v)).clamp(0., 1.);
                let c = a.interpolate(b, t);
                let d = q.dist(c.at);
                if d >= 6.5 || d >= nearest[i] {
                    continue;
                }
                nearest[i] = d;
                let cell = &mut land.cells[i];
                let floor = cell.h.min(cross_section(&c, d));
                cuts[i] = mix(cell.h, floor, ease((6.5 - d) / 1.7));
                cell.stage = code(c.level);
                // Integrate the parabolic section in metres. Discharge
                // divided by its area gives the depth-averaged velocity.
                let velocity = direction * (c.discharge / (4. / 3. * c.radius * c.depth));
                cell.velocity = [speed(velocity.x), speed(velocity.z)];
            }
        }
    }
    // Each vertex uses the closest segment, including around a tight bend.
    // Never let a more distant, lower section dig across the inside bank.
    for (i, cell) in land.cells.iter_mut().enumerate() {
        if nearest[i].is_finite() {
            cell.h = elevation(code(cuts[i]));
        }
    }
    // A rotated outlet can straddle a triangle with two high banks. Resolve
    // the submerged thalweg on those same triangles, so interpolation can't
    // dam a reach that the continuous discharge model says is running.
    for course in &land.rivers {
        for section in course {
            let tri = Triangle::at(section.at).unwrap();
            let level = tri.sample(|i| land.cells[i].h);
            let clearance = section.depth * 0.1;
            let excess = level - (section.level - clearance);
            if excess > 0. {
                // Least squared excavation subject to the depth constraint.
                // Vertices with no influence on this sample remain untouched.
                let norm = tri.weight.iter().map(|w| w * w).sum::<f32>();
                for (i, w) in tri.index.into_iter().zip(tri.weight) {
                    let bed = &mut land.cells[i].h;
                    *bed = elevation(code(*bed - excess * w / norm));
                }
            }
        }
    }
}

// A meandering reach reworks its banks long before the present-day
// channel is cut. Slower water leaves an apron of fines at a break of
// grade. A steep reach in resistant rock remains a gorge.
fn alluvium(rock: &mut [Rock], courses: &[Vec<Section>]) {
    let mut strength = vec![0.; CELLS];
    let mut bench = vec![0.; CELLS];
    for course in courses {
        for (k, pair) in course.windows(2).enumerate() {
            let (a, b) = (pair[0], pair[1]);
            let v = b.at - a.at;
            let lower = course[k.saturating_sub(5)];
            let upper = course[(k + 6).min(course.len() - 1)];
            let slope = (upper.level - lower.level) / (upper.distance - lower.distance);
            let slow = ease(1. - (slope - 0.04) / 0.19);
            let spread = (0.45 + 0.55 * slow) * (a.discharge / 0.34).sqrt().min(1.25);
            let width = 7. + 22. * spread;
            for i in around(node(a.at), (width / STEP).ceil() as usize + 2) {
                let r = rock[i];
                if r.h <= SEA {
                    continue;
                }
                let q = point(i);
                let t = ((q - a.at).dot(v) / v.dot(v)).clamp(0., 1.);
                let d = q.dist(a.at + v * t);
                if d >= width {
                    continue;
                }
                let h = mix(a.level, b.level, t) + 0.94 + d * 0.021;
                let strength_here = ease(1. - (d - 3.) / (width - 3.))
                    * ease((r.h - SEA) / 1.25)
                    * ease(1. - (h - r.h).abs() / 5.)
                    * (0.86 - 0.38 * r.hard)
                    * (0.41 + 0.59 * slow);
                if strength_here > strength[i] {
                    strength[i] = strength_here;
                    bench[i] = h;
                }
            }
        }
    }
    for (i, r) in rock.iter_mut().enumerate() {
        r.h = mix(r.h, bench[i], strength[i]);
        r.fines = (r.fines + 0.38 * strength[i]).min(1.);
    }
}

pub(super) fn drain(seed: u64, rock: &mut [Rock]) -> Land {
    let links = routes(rock);
    let rivers: Vec<_> = springs(rock, &links)
        .iter()
        .map(|path| profile(path, rock, &links))
        .collect();
    alluvium(rock, &rivers);
    let mut land = Land {
        cells: rock.iter().map(|r| Cell::ground(r.h)).collect(),
        rivers,
        wind: geology::wind(seed),
        frame: Frame {
            origin: p(0., 0.),
            north: p(0., 1.),
        },
    };
    carve(&mut land);
    habitat::grow(seed, &mut land, rock);
    land
}
