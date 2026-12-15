//! Here and only here do people enter the model. Assess the finished
//! landscape by read-only reference. An infeasible port leaves it untouched.
use super::*;
use access::{Cost, Walk, contains, patch};
use navigation::Landing;

#[derive(Clone, Copy, Debug)]
pub(super) struct Mill {
    pub at: P,
    pub flow: f32,
    pub head: f32,
    pub power: f32,
}

#[derive(Clone, Copy, Debug)]
pub(super) struct Plan {
    pub site: Site,
    pub port: Landing,
    pub mill: Mill,
    pub lots: usize,
    pub hazards: usize,
    pub marked: usize,
    pub trade: f32,
}

pub(super) fn door(wheel: P) -> P {
    wheel + MILL_OFFSET - p(MILL_HALF.x + 1., 0.)
}

pub(super) fn ends(center: P, across: P) -> [P; 2] {
    [center - across * 5., center + across * 5.]
}

fn snap(q: P) -> P {
    p((q.x * 2.).round() * 0.5, (q.z * 2.).round() * 0.5)
}

fn mill(land: &Land, origin: P, landing: P) -> Option<Mill> {
    let mut best = f32::NEG_INFINITY;
    let mut found = None;
    for (i, r) in land.river.iter().enumerate().skip(3) {
        let at = snap(r.at);
        let Some(up) = land.river.get(i + 8) else {
            continue;
        };
        let head = up.level - r.level;
        let flow = r.discharge;
        // Gross kW in this 16 m upstream reach before leat and shaft losses.
        let power = 9.81 * head * flow;
        if head < 0.48
            || power < 1.0
            || r.level < SEA + 0.6
            || at.dist(landing) < 14.
            || !contains(origin, at, 10.)
            || !contains(origin, door(at), 5.)
        {
            continue;
        }
        if [-1.7, 0., 1.7].into_iter().any(|z| {
            let q = at + p(0., z);
            land.water(q).is_none_or(|h| h - land.height(q) < 0.13)
        }) {
            continue;
        }
        let Some((relief, grade)) = patch(land, at + MILL_OFFSET, MILL_HALF, 0.67) else {
            continue;
        };
        if relief > 1.7 || grade > 0.58 {
            continue;
        }
        if !patch(land, door(at), p(1., 1.), 0.63).is_some_and(|(_, g)| g < 0.31) {
            continue;
        }
        let drift = (land.river[i + 1].at.x - land.river[i - 1].at.x).abs();
        let score = power
            - 1.7 * relief
            - 1.3 * grade
            - 0.9 * drift
            - 2. * land.cells[node(at + MILL_OFFSET)].soil.flood;
        if score > best {
            best = score;
            found = Some(Mill {
                at,
                flow,
                head,
                power,
            });
        }
    }
    found
}

pub(super) fn river_x(land: &Land, q: P) -> f32 {
    let row = ((q.z - land.river[0].at.z) / STEP).round() as usize;
    land.river[row.min(land.river.len() - 1)].at.x
}

// Inland trade continues through both watersheds. Prefer the drier,
// gentler sill with viable hinterland. A side can be left without an exit.
fn exits(land: &Land, s: Site) -> Vec<P> {
    let mut result = vec![];
    for x in (-48..=48).step_by(2) {
        let q = s.origin + p(x as f32, HALF.z - 4.);
        if q.dist(s.wheel + MILL_OFFSET) < 10. || q.dist(s.wheel) < 9. {
            continue;
        }
        let dx = q.x - river_x(land, q);
        if dx.abs() < 6. {
            continue;
        }
        let Some((_, grade)) = patch(land, q - p(0., 1.), p(2., 5.), 0.32) else {
            continue;
        };
        if grade > 0.34 {
            continue;
        }
        let slope = (0..=6)
            .filter_map(|j| {
                let a = q + p(0., STEP * j as f32);
                inside(a).then(|| land.grade(node(a)))
            })
            .fold(0., f32::max);
        let soil = land.cells[node(q)].soil;
        let effort = 1.1 * s.landing.dist(q)
            + 0.46 * s.wheel.dist(q)
            + 94. * slope
            + 20. * soil.flood
            + 8. * soil.cover
            - 12. * soil.fertility;
        result.push((effort, q));
    }
    result.sort_by(|a, b| a.0.total_cmp(&b.0));
    result.into_iter().map(|(_, q)| q).collect()
}

pub(super) fn banks(land: &Land, at: P, across: P) -> Option<f32> {
    let along = p(-across.z, across.x);
    let stage = land.water(at)?;
    let mut lo = f32::INFINITY;
    let mut hi = f32::NEG_INFINITY;
    for sign in [-1., 1.] {
        for offset in [-1.65, 0., 1.65] {
            for d in [4., 4.5, 5., 6., 7., 8., 9.] {
                let q = at + across * (d * sign) + along * offset;
                if !access::dry(land, q, 0.55) {
                    return None;
                }
                let h = land.height(q);
                if d > 5. && (h - land.height(q - across * sign)).abs() > 0.34 {
                    return None;
                }
                if d <= 5. {
                    if h < stage + 0.22 {
                        return None;
                    }
                    lo = lo.min(h);
                    hi = hi.max(h);
                }
            }
        }
    }
    (hi - lo < 1.).then_some(hi - lo)
}

fn crossing(land: &Land, s: Site, costs: [&Cost; 3], loaded: [&[bool]; 2]) -> Option<(P, P, f32)> {
    let trips = [(0, 1, 11.), (1, 2, 8.), (0, 2, 9.)];
    let stops = [s.landing, door(s.wheel), s.exit];
    let mut best = f32::INFINITY;
    let mut found = None;
    for (k, r) in land
        .river
        .iter()
        .enumerate()
        .skip(2)
        .take(land.river.len().saturating_sub(4))
    {
        let q = snap(r.at);
        let skew = (land.river[k - 1].at.x - land.river[k + 1].at.x).abs();
        if !contains(s.origin, q, 10.)
            || q.dist(s.wheel) < 11.
            || q.dist(s.landing) < 11.
            || q.dist(s.exit) < 10.
            || skew > 1.4
        {
            continue;
        }
        let across = p(1., 0.);
        let Some(relief) = banks(land, q, across) else {
            continue;
        };
        let [dock, field] = loaded;
        let west = node(q - across * 6.);
        let east = node(q + across * 6.);
        if !(dock[node(s.exit)] || (dock[west] && field[east]) || (dock[east] && field[west])) {
            continue;
        }
        let ends = ends(q, across);
        let mut trade = 0.;
        let mut demand = 0.;
        for (a, b, weight) in trips {
            let before = costs[a].to(stops[b]);
            let over = (costs[a].to(ends[0]) + costs[b].to(ends[1]))
                .min(costs[a].to(ends[1]) + costs[b].to(ends[0]))
                + 10.;
            // If a spring can be rounded cheaply, there is no reason to
            // bridge the water. Require a saving above grid and ramp costs.
            if over + 10. < before && over < before * 0.86 {
                demand += weight;
            }
            trade += weight * before.min(over);
        }
        if demand == 0. {
            continue;
        }
        let price = trade / 28. + 5. * relief + 2.7 * skew;
        if price < best {
            best = price;
            found = Some((q, across, demand));
        }
    }
    found
}

fn court(land: &Land, s: Site, costs: [&Cost; 3], spring: bool) -> Option<P> {
    let mut best = f32::INFINITY;
    let mut found = None;
    for i in 0..CELLS {
        let q = point(i);
        if !contains(s.origin, q, 6.)
            || q.dist(s.landing) < 10.
            || q.dist(s.exit) < 9.
            || q.dist(s.bridge) < 8.
            || q.dist(s.wheel + MILL_OFFSET) < 9.
            || q.dist(s.wheel) < 7.
            || (!spring && q.dist(s.well) < 8.)
        {
            continue;
        }
        if ends(s.bridge, s.across).iter().any(|&e| q.dist(e) < 6.) {
            continue;
        }
        let c = &land.cells[i];
        if c.h < SEA + 1.2 || c.soil.flood > 0.18 {
            continue;
        }
        let [dock, grist, field] = costs.map(|f| f.to(q));
        let price = if spring {
            let fresh = land
                .river
                .iter()
                .filter(|r| r.level > SEA + 0.94)
                .map(|r| q.dist(r.at))
                .fold(f32::INFINITY, f32::min);
            if fresh > 16. {
                continue;
            }
            0.3 * dock + 0.24 * grist + 0.18 * field + fresh - 14. * c.soil.moisture
        } else {
            // Minimise the haul from fish, flour and the inland trade.
            0.44 * dock + 0.28 * grist + 0.23 * field + 0.12 * q.dist(s.well)
        } + 21. * c.soil.flood
            + 2.2 * c.soil.cover;
        if price >= best {
            continue;
        }
        let Some((relief, grade)) = patch(land, q, p(3., 3.), 0.81) else {
            continue;
        };
        if grade > 0.27 || relief > 1.35 {
            continue;
        }
        let score = price + 3.4 * relief + 4. * grade;
        if score < best {
            best = score;
            found = Some(q);
        }
    }
    found
}

// Keep the window inland of the arrival. It merely bounds the downstream
// half-metre survey and never modifies a vertex of the natural landscape.
#[derive(Debug)]
enum Rejection {
    Bounds,
    Power,
    Crossing,
    FreshWater,
    Court,
    Visibility,
    Capacity,
}

fn plan(land: &Land, walk: &Walk, port: Landing) -> Result<Plan, Rejection> {
    let landing = port.at;
    let mid = landing + p(0., 38.);
    let origin = p(
        (mix(landing.x, river_x(land, mid), 0.56) / STEP).round() * STEP,
        mid.z.min(NORTH - HALF.z - 2.),
    );
    if !inside(origin - HALF) || !inside(origin + HALF) || !contains(origin, landing, 4.) {
        return Err(Rejection::Bounds);
    }
    let mill = mill(land, origin, landing).ok_or(Rejection::Power)?;
    let mut site = Site {
        origin,
        landing,
        wheel: mill.at,
        ..Default::default()
    };
    let bounds = Some(origin);
    let dock = walk.cost(landing, bounds, None);
    let grist = walk.cost(door(mill.at), bounds, None);
    let mut bridge = None;
    let haul = walk.loaded(landing, origin);
    if !haul[node(landing)] {
        return Err(Rejection::Crossing);
    }
    for q in exits(land, site) {
        if landing.x <= river_x(land, landing) && q.x < river_x(land, q) {
            continue;
        }
        site.exit = q;
        let field = walk.cost(q, bounds, None);
        let loaded = walk.loaded(q, origin);
        if let Some(found) = crossing(land, site, [&dock, &grist, &field], [&haul, &loaded]) {
            bridge = Some(found);
            break;
        }
    }
    let (at, across, trade) = bridge.ok_or(Rejection::Crossing)?;
    site.bridge = at;
    site.across = across;
    let span = Some(ends(at, across));
    let visits = [landing, door(mill.at), site.exit].map(|q| walk.cost(q, bounds, span));
    let costs = visits.each_ref();
    site.well = court(land, site, costs, true).ok_or(Rejection::FreshWater)?;
    site.market = court(land, site, costs, false).ok_or(Rejection::Court)?;
    let (light, marked, hazards) =
        navigation::beacon(land, site, walk).ok_or(Rejection::Visibility)?;
    site.beacon = light;
    let lots = access::capacity(land, site, &visits[0]);
    (lots >= 20)
        .then_some(Plan {
            site,
            port,
            mill,
            lots,
            hazards,
            marked,
            trade,
        })
        .ok_or(Rejection::Capacity)
}

pub(super) fn settle(land: &Land, closed: Option<P>) -> Option<Plan> {
    let walk = Walk::survey(land);
    let mut rejected = [0; 7];
    for port in navigation::harbors(land)
        .into_iter()
        .filter(|port| closed.is_none_or(|q| port.at.dist(q) >= 12.))
    {
        match plan(land, &walk, port) {
            Ok(plan) => return Some(plan),
            Err(reason) => rejected[reason as usize] += 1,
        }
    }
    eprintln!(
        "Rejected all shores (bounds, power, crossing, fresh, court, visibility, capacity): {rejected:?}"
    );
    None
}
