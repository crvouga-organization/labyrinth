//! A spring-fed river through a south-dipping bed. Let a fresh course scour
//! the least resistant downstream connections in the old drainage network.
use super::*;
use geology::Rock;

#[derive(Clone, Copy)]
pub(super) struct Section {
    pub at: P,
    pub level: f32,
    pub discharge: f32,
}

// A directed (south, SW, SE) minimum-work path. The spring seeps through
// fractures above the salt wedge. Downcutting a sill costs much more than
// following a rill left by one of the old floods. A groundwater shift changes
// hydraulic conductivity only, never the rock or the offshore platform.
fn course(seed:u64, rock: &[Rock], shift: f32) -> Vec<P> {
    let mut cost = vec![f32::INFINITY; CELLS];
    let mut down = vec![0; CELLS];
    let mut best = f32::NEG_INFINITY;
    let mut spring = None;
    for (i, r) in rock.iter().enumerate() {
        let q = point(i);
        if r.h <= SEA {
            cost[i] = 0.;
            continue;
        }
        if q.x.abs() > EAST - 16. || q.z < SOUTH + STEP || q.z > NORTH - 14. {
            continue;
        }
        let seam = rock[node(q - p(shift, 0.))].seam;
        let resistance = 0.38 + 0.82 * r.hard + 1.42 * (1. - seam)
            + 0.33 / (r.area.max(1) as f32).sqrt();
        for j in (i - WIDTH - 1)..=(i - WIDTH + 1) {
            let sill = (rock[j].h - r.h).max(0.);
            let work = cost[j] + resistance * point(j).dist(q) + 15. * sill;
            if work < cost[i] {
                cost[i] = work;
                down[i] = j;
            }
        }
        if seam > 0.45 && cost[i].is_finite() {
            let emergence = 1.9 * seam + (r.h - SEA) * 0.49
                + 0.57 * (r.area as f32 / (30. + r.area as f32))
                + 0.7 * r.climate - 1.4 * ease((q.z - NORTH + 23.) / 9.);
            if emergence > best {
                spring = Some(i);
                best = emergence;
            }
        }
    }
    let mut i = spring.expect("no permeable outcrop above tide");
    let mut path = vec![point(i)];
    while rock[i].h > SEA {
        i = down[i];
        path.push(point(i));
    }
    path.reverse();
    let mut route = path.clone();
    // Round D8 stair steps over two channel widths, retaining the outlet.
    for (k, q) in route.iter_mut().enumerate().skip(1) {
        let x = |j: usize| path[j.min(path.len() - 1)].x;
        q.x = (x(k.saturating_sub(2)) + 2. * x(k - 1) + 3. * x(k)
            + 2. * x(k + 1) + x(k + 2)) / 9.;
    }
    migrate(seed, rock, &mut route);
    route
}

// The outside bank retreats most just downstream of the bend. Bias the
// first flood by local gravel bars, then advect curvature downstream over
// several floods. The spring and the first submerged rock stay put.
fn migrate(seed:u64,rock:&[Rock],path:&mut [P]) {
    let last=path.len()-1;
    let mobile=|k:usize|ease(k.min(last-k) as f32/4.);
    for (k,q) in path.iter_mut().enumerate() {
        let bar=geology::noise(seed^0x75cb,q.x/22.,q.z/13.);
        q.x+=mobile(k)*3.8*bar;
    }
    for _ in 0..4 {
        let before=path.to_vec();
        let mut load=0.;
        for k in (1..last).rev() {
            let x=|j:usize|before[j.min(last)].x;
            let index=node(before[k]);
            let bend=x(k)-0.5*(x(k.saturating_sub(3))+x(k+3));
            load=0.61*load+0.39*bend;
            let slip=load.clamp(-1.6,1.6)*(1.-rock[index].hard);
            let centre=0.25*(x(k-1)+2.*x(k)+x(k+1));
            path[k].x=centre+mobile(k)*slip*0.45;
        }
    }
}

fn profile(rock: &[Rock], route: &[P]) -> Vec<Section> {
    let raw: Vec<_> = route.iter().map(|&q| {
        let bank = Triangle::at(q).unwrap().sample(|i| rock[i].h);
        bank - (0.78 + 0.42 * rock[node(q)].seam)
    }).collect();
    // Preserve knickpoints in resistant beds and a low-gradient tailwater.
    let mut upper = f32::INFINITY;
    let mut reaches = Vec::with_capacity(route.len());
    for (k, &at) in route.iter().enumerate().rev() {
        let y = |i: usize| raw[i.min(raw.len() - 1)];
        let mean = (y(k.saturating_sub(1)) + 2. * y(k) + y(k+1)) * 0.25;
        let level = if k == 0 { SEA } else {
            mean.min(y(k) + 0.15).min(upper - 0.018).max(SEA + 0.018 * k as f32)
        };
        upper = level;
        reaches.push(Section { at, level: mm(level) as f32 * 0.001, discharge: 0. });
    }
    reaches.reverse();
    reaches
}

fn carve(land: &mut Land, rock: &[Rock]) {
    let n = land.river.len();
    let source=land.river[n-1].at;
    let spring=&rock[node(source)];
    let pool=2.85+spring.climate*1.8;
    for k in 0..n+4 {
        let section = land.river[k.min(n - 1)];
        let q = section.at + p(0.,STEP*k.saturating_sub(n-1) as f32);
        let r = &rock[node(q)];
        let below = land.river[k.saturating_sub(1).min(n - 1)].at;
        let above = land.river[(k + 1).min(n - 1)].at;
        let cosine = ((above - below).unit().z).max(0.65);
        let accumulation = n.saturating_sub(k) as f32 / n as f32;
        let tide=ease(1.-(section.level-SEA)/1.15);
        let bend=(2.*q.x-below.x-above.x).clamp(-1.,1.);
        let pool_weight=ease(1.-(source.z-q.z)/6.);
        let radius = 1.58 + 0.37 * accumulation + 0.26 * (r.fines - r.hard)
            + 1.6*tide+0.29*bend.abs();
        let depth = 0.53 + 0.14 * accumulation + 0.095 * r.hard + 0.37*pool_weight;
        let mid = node(q);
        for i in mid-6..=mid+6 {
            let dx = (q.x - point(i).x).abs() * cosine;
            let cell = &mut land.cells[i];
            if dx < 8. {
                cell.stage = mm(section.level);
            }
            // A scoured bowl where the spring breaks through the seam,
            // and a shoaling, spreading estuary at the foot of the river.
            let d=point(i)-source;
            let edge=p(d.x+0.21*d.z,d.z*0.8).len();
            let width=mix(radius,pool,pool_weight);
            let cross=mix(dx,edge,pool_weight);
            let f = cross / width;
            let asymmetry=0.105*bend*(point(i).x-q.x).signum();
            let face = if f <= 1. { depth * (f*f - 1.) }
                else { (cross - width) * (0.49+asymmetry-0.17*tide) };
            cell.h = cell.h.min(section.level + face);
        }
    }
}

fn current(land: &mut Land, hydro: &[flow::Soil], rock: &[Rock]) {
    let n = land.river.len();
    let source = &rock[node(land.river[n - 1].at)];
    // Seasonal aquifer boundary flux in m³/s. Sustained local runoff adds
    // eight micrometres per second over the contributing area in this reach.
    let base = 0.13 + 0.15 * source.climate + 0.035 * source.seam;
    let mut area = 0.;
    for k in (0..n).rev() {
        let q = land.river[k].at;
        let mid = node(q);
        let upstream = hydro[mid-1..=mid+1].iter().map(|s| s.area).max().unwrap();
        area = f32::max(area, upstream as f32 * STEP * STEP);
        let discharge = base + 0.000008 * area;
        land.river[k].discharge = discharge;
        // Integrate the actual wet section across the triangulated cut.
        let section: f32 = (-16..16).map(|j| {
            let a = q + p((j as f32 + 0.5) * 0.25, 0.);
            (land.river[k].level - land.height(a)).max(0.) * 0.25
        }).sum();
        let below = land.river[k.saturating_sub(1)].at;
        let above = land.river[(k + 1).min(n-1)].at;
        let direction = (below - above).unit();
        let velocity = direction * (discharge / (section * direction.z.abs()));
        for cell in &mut land.cells[mid-6..=mid+6] {
            cell.velocity = [mm(velocity.x), mm(velocity.z)];
        }
    }
}

// Maximum stage that can actually get here without overtopping a ridge.
// Tide enters from the submerged south. The freshet loses head as it spreads.
fn flood(land: &Land) -> Vec<f32> {
    use std::collections::BinaryHeap;
    let mut line = vec![i16::MIN; CELLS];
    let mut front = BinaryHeap::new();
    // Matching section by latitude is valid because this stream drains
    // strictly south. Never carry head from the upper valley to the beach.
    let tide = mm(SEA + 1.46);
    let mut ceiling = [tide; ROWS];
    for (i, level) in line.iter_mut().enumerate().take(WIDTH) {
        *level = tide;
        front.push((*level, i));
    }
    for section in &land.river {
        let i = node(section.at);
        line[i] = mm(section.level + 0.96 + 0.39 * section.discharge);
        ceiling[i / WIDTH] = tide.max(line[i]);
        front.push((line[i], i));
    }
    while let Some((h, i)) = front.pop() {
        if line[i] != h {continue;}
        for j in neighbors(i) {
            let loss = if h > tide { (32. * point(i).dist(point(j))) as i16 } else {0};
            let head = (h - loss).min(ceiling[j / WIDTH]);
            if head > line[j] && land.cells[j].h < head as f32 * 0.001 {
                line[j] = head;
                front.push((head,j));
            }
        }
    }
    line.into_iter().zip(&land.cells).map(|(level, c)| {
        ease((level as f32 * 0.001 - c.h) / 1.22)
    }).collect()
}

// Sixteen wind sectors. An unobstructed bearing sees the entire 100 m
// fetch, including sea beyond the clipped southern edge of the survey.
pub(super) fn fetch(land: &Land, q: P) -> f32 {
    let mut sum = 0.;
    let mut weight = 0.;
    for a in [p(1.,0.),p(0.92388,0.38268),p(0.707107,0.707107),p(0.38268,0.92388)] {
        for dir in [a, p(-a.z,a.x), a * -1., p(a.z,-a.x)] {
            let mut reach = 100.;
            for step in 1..=50 {
                let at = q + dir * (step as f32 * STEP);
                if !inside(at) {break;}
                if land.height(at) >= SEA {
                    reach = step as f32 * STEP;
                    break;
                }
            }
            let weather = 1. + 1.6 * (-dir.z).max(0.) + 0.36 * dir.x;
            sum += weather * reach;
            weight += weather;
        }
    }
    sum / weight
}

fn habitat(seed: u64, land: &mut Land, rock: &[Rock], hydro: &[flow::Soil]) {
    let risk = flood(land);
    let mut salt = vec![0f32; CELLS];
    for (i, cell) in land.cells.iter().enumerate() {
        if cell.h > SEA || !neighbors(i).any(|j| land.cells[j].h > SEA) { continue; }
        let exposure = fetch(land, point(i)) * 0.01;
        let (x, z) = (i % WIDTH, i / WIDTH);
        for r in z.saturating_sub(9)..=(z+9).min(ROWS-1) {
            for c in x.saturating_sub(9)..=(x+9).min(WIDTH-1) {
                let j = r * WIDTH + c;
                let spray = exposure * ease(1. - point(i).dist(point(j)) / 18.);
                salt[j] = salt[j].max(spray);
            }
        }
    }
    for i in 0..CELLS {
        let q = point(i);
        let h = land.cells[i].h;
        let slope = land.grade(i);
        let r = &rock[i];
        let s = hydro[i];
        let pocket = geology::noise(seed ^ 0x7fe4, q.x / 13., q.z / 16.);
        let channel = r.seam * ease(1. - slope * 2.);
        let moisture = (0.84 * r.climate + s.change() + 0.28 * channel
            + 0.67 * risk[i] - 0.23 * slope + 0.07 * pocket).clamp(0., 1.);
        let soil = 0.54 + 0.23 * r.fines + 0.18 * s.silt + 0.2 * channel
            - 0.31 * r.hard - 0.7 * slope;
        let fertility = (soil + 0.16 - (moisture - 0.61).abs() * 0.63
            - risk[i] * 0.53 - salt[i]).clamp(0., 1.);
        let cover = ease(0.12 + 0.92 * fertility + 0.18 * moisture + 0.25 * pocket
            - 0.42 * risk[i] - salt[i]) * ease((h - SEA) / 1.6);
        land.cells[i].soil = Soil {moisture, fertility, flood: risk[i], cover};
    }
}

pub(super) fn drain(seed: u64, rock: &[Rock], shift: f32) -> Land {
    let path = course(seed,rock, shift);
    let mut land = Land {
        river: profile(rock, &path),
        cells: rock.iter().map(|r| Cell {
            h:r.h, stage:NO_RIVER, velocity:[0;2], soil:Soil::default()
        }).collect(),
    };
    carve(&mut land, rock);
    let samples = land.cells.iter().zip(rock)
        .map(|(c,r)| Sample {h:c.h, climate:r.climate}).collect::<Vec<_>>();
    let hydro = flow::history(&samples, WIDTH, seed);
    current(&mut land, &hydro, rock);
    habitat(seed, &mut land, rock, &hydro);
    land
}
