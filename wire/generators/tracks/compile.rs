//! Trade gets a budget of porter travel. A short but steep footpath may
//! divert some trips. A useful field, pasture or woodlot can draw a spur.
use wire::{P, p, region, valley};

use wire::tracks::format;
mod land;
mod search;
#[cfg(test)]
mod tests;

use format::*;
use land::{Island, Journey, Land, measure};
use search::{Survey, Traffic};

struct Branch {
    from: usize,
    to: Option<usize>,
    path: Vec<P>,
    trips: f32,
}

struct Network {
    road: Vec<P>,
    journey: Journey,
    short: Option<Branch>,
    work: Option<Branch>,
}

fn nearest(path: &[P], q: P) -> (usize, f32) {
    path.windows(2)
        .enumerate()
        .map(|(i, edge)| {
            let (sq, t) = project(q, edge[0], edge[1]);
            (i + usize::from(t > 0.5), sq)
        })
        .min_by(|a, b| a.1.total_cmp(&b.1))
        .unwrap()
}

// Only retain a distinct branch that actually saves work on foot and
// would cost a porter more than the longer traverse. Snap both junctions
// to the main line, then remeasure the resulting chords.
fn shortcut(land: &impl Land, road: &[P], foot: &[P]) -> Option<Branch> {
    let ties: Vec<_> = foot.iter().map(|&q| nearest(road, q)).collect();
    let mut best = None;
    let mut saved = 0.;
    let mut i = 0;
    for j in 1..foot.len() {
        if ties[j].1 > 2.5 * 2.5 {
            continue;
        }
        let (from, to) = (ties[i].0, ties[j].0);
        let middle = &foot[i + 1..j];
        i = j;
        if to <= from + 1 || middle.is_empty() || !middle.iter().any(|&q| nearest(road, q).1 > 25.)
        {
            continue;
        }
        let mut path = vec![road[from]];
        path.extend_from_slice(middle);
        path.push(road[to]);
        if path.windows(2).any(|e| e[0].dist(e[1]) > 12.) {
            continue;
        }
        let Some(light) = measure(land, &path) else {
            continue;
        };
        let loaded = measure(land, &road[from..=to]).unwrap();
        if light.length < loaded.length * 0.96
            && light.foot < loaded.foot * 0.98
            && light.effort > loaded.effort * 1.02
            && loaded.foot - light.foot > saved
        {
            saved = loaded.foot - light.foot;
            best = Some(Branch {
                from,
                to: Some(to),
                path,
                trips: (0.5 * saved).min(6.),
            });
        }
    }
    best
}

// A nearby harvest can justify extra travel. A route already skirting
// suitable ground needs no spur. Leave distant or inaccessible plots alone.
fn service(land: &Island, road: &[P]) -> Option<Branch> {
    let mut closest = [(f32::INFINITY, 0, P::default()); 3];
    for (i, &q) in road.iter().enumerate() {
        for z in -20..=20 {
            for x in -20..=20 {
                let target = q + p(x as f32, z as f32) * 4.;
                let d = target.dist(q);
                let site = land.habitat;
                let usable = [
                    site.field(target),
                    site.forest(target) > 0.7,
                    site.plain(target) > 0.7,
                ];
                for (pick, yes) in closest.iter_mut().zip(usable) {
                    if yes
                        && d < pick.0
                        && land.dry(target).is_some()
                        && !valley::works(land.seed, target)
                    {
                        *pick = (d, i, target);
                    }
                }
            }
        }
    }
    let mut result = None;
    // At least one regular trip has to pay for keeping a way open.
    let mut benefit = 9.;
    for ((distance, from, target), budget) in closest.into_iter().zip([96., 76., 62.]) {
        if distance < 8. || distance >= budget - benefit {
            continue;
        }
        let mut survey = Survey::new(land, road[from], target, region::STEP);
        if let Some(path) = survey.route(land, Traffic::Goods) {
            let trip = measure(land, &path).unwrap();
            if budget - trip.effort > benefit {
                benefit = budget - trip.effort;
                result = Some(Branch {
                    from,
                    to: None,
                    path,
                    trips: (benefit / 9.).min(7.),
                });
            }
        }
    }
    result
}

// A ridge can span the entire local search box. Let the porter look two
// more terrain tiles to either side before refining a narrow crossing.
// Whole tiles preserve the original lattice, edge costs and body tests.
fn freight(land: &impl Land, a: P, b: P) -> Option<(Survey, Vec<P>)> {
    let step = region::STEP;
    let extra = 2. * region::SIZE;
    [(step, 0.), (step, extra), (step * 0.5, extra)]
        .into_iter()
        .find_map(|(spacing, margin)| {
            let mut survey = Survey::with_margin(land, a, b, spacing, margin);
            let path = survey.route(land, Traffic::Goods)?;
            Some((survey, path))
        })
}

fn plan(land: &Island) -> Option<Network> {
    let (mut survey, road) = freight(land, land.start, land.end)?;
    let journey = measure(land, &road).unwrap();
    let foot = survey.route(land, Traffic::Foot).unwrap();
    let short = shortcut(land, &road, &foot);
    let work = service(land, &road);
    Some(Network {
        road,
        journey,
        short,
        work,
    })
}

fn marks(land: &impl Land, network: &Network) -> Vec<Vec<(P, [u8; 2])>> {
    // A finite weekly effort budget (flat-equivalent metres), divided
    // between laden and unladen journeys on the same ground.
    let through = (12_000. / (network.journey.effort + network.journey.foot)).clamp(6., 24.);
    let mut main = vec![through; network.road.len()];
    let mut diverted = 0.;
    if let Some(branch) = &network.short {
        diverted = branch.trips.min(through * 0.3);
        for n in &mut main[branch.from + 1..branch.to.unwrap()] {
            *n -= diverted;
        }
    }
    if let Some(work) = &network.work {
        for n in &mut main[..=work.from] {
            *n += work.trips;
        }
    }
    let mark = |q, trips: f32| {
        let pressure = trips / (trips + 3.5);
        let spread = 0.61 + 1.32 * pressure + 0.28 * land.drag(q).min(1.);
        (
            q,
            [
                (pressure * 255.).round().max(1.) as u8,
                (spread * 100.).round() as u8,
            ],
        )
    };
    let mut ways = vec![
        network
            .road
            .iter()
            .zip(main)
            .map(|(&q, n)| mark(q, n))
            .collect(),
    ];
    if let Some(branch) = &network.short {
        ways.push(branch.path.iter().map(|&q| mark(q, diverted)).collect());
    }
    if let Some(work) = &network.work {
        ways.push(work.path.iter().map(|&q| mark(q, work.trips)).collect());
    }
    ways
}

// Every point of a square is at most r from its centre. A segment farther
// than the centre winner + 2r cannot win anywhere inside. This bound also
// retains every influence on wear (the widest verge is < r).
fn index(data: &mut Vec<u8>, edges: &[(P, P)]) {
    let (mut lo, mut hi) = (edges[0].0, edges[0].0);
    for &(a, b) in edges {
        for q in [a, b] {
            lo = p(lo.x.min(q.x), lo.z.min(q.z));
            hi = p(hi.x.max(q.x), hi.z.max(q.z));
        }
    }
    let origin = cell(lo - p(REACH, REACH));
    let size = cell(hi + p(REACH, REACH)) - origin + p(1., 1.);
    data.extend((origin.x as i16).to_le_bytes());
    data.extend((origin.z as i16).to_le_bytes());
    let (w, h) = (
        u8::try_from(size.x as usize).unwrap(),
        u8::try_from(size.z as usize).unwrap(),
    );
    data.extend([w, h]);
    let radius = CELL * std::f32::consts::FRAC_1_SQRT_2;
    let mut ids = Vec::new();
    let mut sq = vec![0.; edges.len()];
    data.extend(0u16.to_le_bytes());
    for z in 0..h {
        for x in 0..w {
            let centre = (origin + p(x as f32 + 0.5, z as f32 + 0.5)) * CELL;
            let mut best = f32::INFINITY;
            for (&(a, b), d) in edges.iter().zip(&mut sq) {
                *d = project(centre, a, b).0;
                best = best.min(*d);
            }
            let limit = (REACH + radius).min(best.sqrt() + 2. * radius) + 0.001;
            for (i, &d) in sq.iter().enumerate() {
                if d <= limit * limit {
                    ids.push(u16::try_from(i).unwrap());
                }
            }
            data.extend(
                u16::try_from(ids.len())
                    .expect("track lookup budget")
                    .to_le_bytes(),
            );
        }
    }
    for id in ids {
        data.extend(id.to_le_bytes());
    }
}

fn encode(land: &impl Land, network: &Network) -> Vec<u8> {
    let paths = marks(land, network);
    assert!((1..=MAX_PATHS).contains(&paths.len()));
    let mut data = vec![paths.len() as u8];
    let mut edges = vec![];
    for path in paths {
        assert!((2..=MAX_POINTS).contains(&path.len()));
        data.extend((path.len() as u16).to_le_bytes());
        for &(q, paint) in &path {
            data.extend(q.x.to_le_bytes());
            data.extend(q.z.to_le_bytes());
            data.extend(paint);
        }
        for pair in path.windows(2) {
            let (a, b) = (pair[0].0, pair[1].0);
            assert!((0.001..=12.).contains(&a.dist(b)));
            edges.push((a, b));
        }
    }
    index(&mut data, &edges);
    data
}

pub fn bake() -> Vec<u8> {
    let mut out = FORMAT.to_vec();
    let mut batch = Vec::new();
    for &seed in wire::worlds::installed() {
        let land = Island::new(seed);
        let Some(network) = plan(&land) else {
            eprintln!(
                "page {seed}: no dry, supported road between {:?} and {:?}",
                land.start, land.end
            );
            continue;
        };
        let trip = network.journey;
        let detour = trip.length / land.start.dist(land.end);
        let data = encode(&land, &network);
        println!(
            "page {seed:2}  length {:.1} m  effort {:.1} m  detour {:.3}  climb {:.1} m  peak grade {:.3}  cross {:.3}  shortcut {}  work {}  {} bytes",
            trip.length,
            trip.effort,
            detour,
            trip.ascent,
            trip.grade,
            trip.cross,
            network.short.is_some(),
            network.work.is_some(),
            data.len()
        );
        batch.push((
            seed,
            trip.length,
            trip.effort,
            detour,
            trip.grade,
            trip.cross,
        ));
        out.extend(data);
    }
    assert_eq!(
        batch.len(),
        wire::worlds::installed().len(),
        "disconnected islands, refusing to emit any pages"
    );
    for (i, name) in ["length", "effort", "detour", "grade", "cross"]
        .into_iter()
        .enumerate()
    {
        let mut rows: Vec<_> = batch
            .iter()
            .map(|&(s, l, e, d, g, c)| ([l, e, d, g, c][i], s))
            .collect();
        rows.sort_by(|a, b| a.0.total_cmp(&b.0));
        let (mid, worst) = (rows[rows.len() / 2], rows.last().unwrap());
        println!(
            "{name} median {:.3} (page {}), worst {:.3} (page {})",
            mid.0, mid.1, worst.0, worst.1
        );
    }
    out.extend(blake3::hash(&out).as_bytes());
    assert!(out.len() <= LIMIT, "track bank {} bytes", out.len());
    out
}

pub fn build() {
    std::fs::write(std::env::args().nth(1).unwrap(), bake()).unwrap();
}
