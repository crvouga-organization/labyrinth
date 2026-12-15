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
    pub rank: usize,
    pub prospects: usize,
    pub rejected: Rejections,
    pub reach: plateau::Reach,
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

// Chainage, in half metres, along the measured river. This remains valid
// on bends and on streams which double back relative to the approaching boat.
fn stations(course: &[river::Section]) -> Vec<river::Section> {
    let mut i = 1;
    let mut result = vec![];
    let end = (course.last().unwrap().distance * 2.).floor() as usize;
    for k in 0..=end {
        let d = k as f32 * 0.5;
        while course[i].distance < d {
            i += 1;
        }
        let (a, b) = (course[i - 1], course[i]);
        result.push(a.interpolate(b, (d - a.distance) / (b.distance - a.distance)));
    }
    result
}

// Match the undershot paddle envelope fitted by port::current. A centred
// wet sample alone cannot establish that both outside corners clear rock.
pub(super) fn sweep(land: &Land, at: P) -> bool {
    let Some(surface) = land.water(at) else {
        return false;
    };
    let radius = 1.96f32;
    let half_span = 0.95 * 0.67;
    let mut dip = radius * 0.18;
    for j in -6..=6 {
        let z = radius * j as f32 / 6.;
        let lift = radius - (radius * radius - z * z).max(0.).sqrt();
        for x in [-half_span, 0., half_span] {
            dip = dip.min(surface + lift - land.height(at + p(x, z)) - 0.045);
        }
    }
    if dip < 0.075 {
        return false;
    }
    for j in -32..=32 {
        let angle = std::f32::consts::FRAC_PI_2 * j as f32 / 32.;
        let bottom = surface + radius - dip - radius * angle.cos();
        for i in -8..=8 {
            let q = at + p(half_span * i as f32 / 8., radius * angle.sin());
            if land.height(q) > bottom - 0.026 {
                return false;
            }
        }
    }
    true
}

fn mills(land: &Land, course: &[river::Section], origin: P, landing: P) -> Vec<Mill> {
    let mut candidates = vec![];
    for (i, r) in course.iter().enumerate().skip(12) {
        let Some(up) = course.get(i + 32) else {
            continue;
        };
        let head = up.level - r.level;
        let flow = r.discharge;
        // Gross kW in this 16 m upstream reach before leat and shaft losses.
        let power = 9.81 * head * flow;
        let axis = course[i + 4].at - course[i - 4].at;
        if head < 0.48 || power < 1.0 || r.level < SEA + 0.6 || axis.z < 3.4 {
            continue;
        }
        for dx in [0., -0.5, 0.5] {
            let at = snap(r.at) + p(dx, 0.);
            if at.dist(landing) < 14.
                || !contains(origin, at, 10.)
                || !contains(origin, door(at), 5.)
            {
                continue;
            }
            if [-1.7, -0.8, 0., 0.8, 1.7].into_iter().any(|z| {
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
            let score = power.sqrt()
                - 1.7 * relief
                - 1.3 * grade
                - 0.9 * axis.x.abs()
                - 0.45 * r.at.dist(at)
                - 2. * land.cells[node(at + MILL_OFFSET)].soil.flood;
            candidates.push((
                score,
                Mill {
                    at,
                    flow,
                    head,
                    power,
                },
            ));
        }
    }
    candidates.sort_by(|a, b| b.0.total_cmp(&a.0));
    let mut found = vec![];
    for (_, mill) in candidates {
        if found.iter().all(|m: &Mill| m.at.dist(mill.at) >= 4.) && sweep(land, mill.at) {
            found.push(mill);
        }
    }
    found
}

// Inland trade continues through both watersheds. Prefer the drier,
// gentler sill with viable hinterland. A side can be left without an exit.
fn exits(land: &Land, walk: &Walk, s: Site) -> Vec<P> {
    let mut result = vec![];
    for x in (-48..=48).step_by(2) {
        let q = s.origin + p(x as f32, HALF.z - 4.);
        if q.dist(s.wheel + MILL_OFFSET) < 10. || q.dist(s.wheel) < 9. {
            continue;
        }
        if !walk.inland(q + p(0., 6.)) || land.rivers.iter().flatten().any(|r| r.at.dist(q) < 6.) {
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
            + 0.5 * q.len()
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

fn spans(land: &Land, course: &[river::Section], s: Site) -> Vec<(P, f32)> {
    let mut spans = vec![];
    for (k, r) in course
        .iter()
        .enumerate()
        .skip(8)
        .take(course.len().saturating_sub(16))
    {
        let q = snap(r.at);
        let axis = course[k + 4].at - course[k - 4].at;
        let skew = axis.x.abs();
        let house = s.wheel + MILL_OFFSET - q;
        if !contains(s.origin, q, 10.)
            || q.dist(s.wheel) < 11.
            || q.dist(s.landing) < 11.
            || skew > 1.4
            || axis.z < 3.25
            || (house.x.abs() < 9. + MILL_HALF.x && house.z.abs() < 1.65 + MILL_HALF.z)
        {
            continue;
        }
        let across = p(1., 0.);
        let Some(relief) = banks(land, q, across) else {
            continue;
        };
        spans.push((q, 5. * relief + 2.7 * skew));
    }
    spans
}

fn crossing(
    spans: &[(P, f32)],
    s: Site,
    costs: [&Cost; 3],
    loaded: [&[bool]; 2],
) -> Option<(P, P, f32)> {
    let trips = [(0, 1, 11.), (1, 2, 8.), (0, 2, 9.)];
    let stops = [s.landing, door(s.wheel), s.exit];
    let mut best = f32::INFINITY;
    let mut found = None;
    for &(q, work) in spans {
        if q.dist(s.exit) < 10. {
            continue;
        }
        let across = p(1., 0.);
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
        let price = trade / 28. + work;
        if price < best {
            best = price;
            found = Some((q, across, demand));
        }
    }
    found
}

fn court(land: &Land, walk: &Walk, s: Site, costs: [&Cost; 3], spring: bool) -> Option<P> {
    let mut best = f32::INFINITY;
    let mut found = None;
    for i in around(node(s.origin), (HALF.x / STEP) as usize) {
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
        let clearance = q - s.bridge;
        if (clearance.x.abs() < 10.2 && clearance.z.abs() < 3.15)
            || ends(s.bridge, s.across).iter().any(|&e| q.dist(e) < 6.)
        {
            continue;
        }
        let c = &land.cells[i];
        if c.h < SEA + 1.2 || c.soil.flood > 0.18 {
            continue;
        }
        let [dock, grist, field] = costs.map(|f| f.to(q));
        let price = if spring {
            let fresh = walk.fresh[i];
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
pub(super) enum Rejection {
    Bounds,
    Sweep,
    Power,
    Crossing,
    FreshWater,
    Court,
    Visibility,
    Capacity,
    Upland,
    Gap,
    GateAccess,
    Exterior,
    Field,
    Closed,
}

pub(super) type Rejections = [usize; Rejection::Closed as usize + 1];

fn plan(
    land: &Land,
    walk: &Walk,
    port: Landing,
    reserve: &reserve::Reserve,
    cache: &mut [Option<bool>],
) -> Result<Plan, Rejection> {
    let landing = port.at;
    if navigation::depth(land, landing) < navigation::DRAFT
        || (land.height(landing) - DECK).abs() > 0.50
        || !patch(land, landing + p(0., 3.), p(harbor::PIER_HALF.x, 3.), 0.19)
            .is_some_and(|(_, g)| g < 0.35)
    {
        return Err(Rejection::Sweep);
    }
    let course = stations(&land.rivers[port.catchment]);
    let reach = course
        .iter()
        .map(|r| r.at.z - landing.z)
        .fold(0f32, f32::max);
    let mid = landing + p(0., (0.5 * reach).clamp(26., 42.));
    let river = course
        .iter()
        .min_by(|a, b| a.at.dist(mid).total_cmp(&b.at.dist(mid)))
        .unwrap();
    // The fine survey can extend either way along the shore. Useful dry
    // area competes with haul distance to the quay and the working river.
    let mut centers = Vec::with_capacity(540);
    for z in (20..=42).step_by(2) {
        for x in (-44..=44).step_by(2) {
            let q = landing + p(x as f32, z as f32);
            if !inside(q - HALF) || !inside(q + HALF) || !contains(q, river.at, 13.) {
                continue;
            }
            let score = walk.usable(q) - 34. * q.dist(river.at) - 19. * q.dist(mid);
            centers.push((score, q));
        }
    }
    if centers.is_empty() {
        return Err(Rejection::Bounds);
    }
    centers.sort_by(|a, b| b.0.total_cmp(&a.0));
    // A good piece of farmland on the inland side does not entitle the
    // town to creep into the old district's approach. Try the alternative
    // window along the same shore before dropping the port altogether.
    let origin = centers
        .into_iter()
        .map(|(_, q)| q)
        .find(|&q| {
            *cache[node(q)]
                .get_or_insert_with(|| reserve.choices.iter().any(|u| u.gap(q) >= reserve::GAP))
        })
        .ok_or(Rejection::Gap)?;
    let sites = mills(land, &course, origin, landing);
    if sites.is_empty() {
        return Err(Rejection::Power);
    }
    let haul = walk.loaded(landing, origin);
    if !haul[node(landing)] {
        return Err(Rejection::Crossing);
    }
    let mut why = Rejection::Power;
    for mill in sites {
        match connect(land, walk, &course, port, origin, mill, &haul) {
            Ok(plan) => return Ok(plan),
            Err(reason) => why = reason,
        }
    }
    Err(why)
}

fn connect(
    land: &Land,
    walk: &Walk,
    course: &[river::Section],
    port: Landing,
    origin: P,
    mill: Mill,
    haul: &[bool],
) -> Result<Plan, Rejection> {
    let landing = port.at;
    let mut site = Site {
        origin,
        landing,
        wheel: mill.at,
        ..Default::default()
    };
    let bounds = Some(origin);
    let spans = spans(land, course, site);
    if spans.is_empty() {
        return Err(Rejection::Crossing);
    }
    let dock = walk.cost(landing, bounds, None);
    let grist = walk.cost(door(mill.at), bounds, None);
    let mut bridge = None;
    for q in exits(land, walk, site) {
        site.exit = q;
        let field = walk.cost(q, bounds, None);
        let loaded = walk.loaded(q, origin);
        if let Some(found) = crossing(&spans, site, [&dock, &grist, &field], [haul, &loaded]) {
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
    site.well = court(land, walk, site, costs, true).ok_or(Rejection::FreshWater)?;
    site.market = court(land, walk, site, costs, false).ok_or(Rejection::Court)?;
    let (light, marked, hazards) =
        navigation::beacon(land, site, walk).ok_or(Rejection::Visibility)?;
    site.beacon = light;
    let lots = access::capacity(land, site, &visits[0]);
    (lots >= 26)
        .then_some(Plan {
            site,
            port,
            mill,
            lots,
            hazards,
            marked,
            trade,
            rank: 0,
            prospects: 0,
            rejected: Rejections::default(),
            reach: Default::default(),
        })
        .ok_or(Rejection::Capacity)
}

pub(super) fn settle(
    survey: &Survey,
    coast: &mut navigation::Coast,
    closed: Option<P>,
) -> Result<(Land, Plan), Rejections> {
    let primary = coast.primary();
    let first = match search(survey, primary, closed, false) {
        Ok(result) => return Ok(result),
        Err(rejected) => rejected,
    };
    eprintln!("REFINE {first:?}");
    let exhausted = match search(survey, primary, closed, true) {
        Ok(result) => return Ok(result),
        Err(rejected) => rejected,
    };
    // Rotating the boat also rotates the bay grid and its apron. In a
    // narrow valley an intermediate heading can leave a pass intact.
    // Retain each earlier proposal once, using its fine-grid decision.
    eprintln!("INTERLEAVE {exhausted:?}");
    let earlier = primary.len();
    let extra = coast.interleave(survey);
    let totals = |counts: Rejections| std::array::from_fn(|i| exhausted[i] + counts[i]);
    let (land, mut plan) = search(survey, extra, closed, true).map_err(totals)?;
    plan.rank += earlier;
    plan.prospects += earlier;
    plan.rejected = totals(plan.rejected);
    Ok((land, plan))
}

pub(super) fn search(
    survey: &Survey,
    ports: &[Landing],
    closed: Option<P>,
    fine: bool,
) -> Result<(Land, Plan), Rejections> {
    let prospects = ports.len();
    // Group identical frames to reuse the projection and walking graph.
    // A lower-ranking solution cannot displace a better one, regardless
    // of evaluation order. Count rejections only up to the actual winner.
    let mut reasons = vec![None; prospects];
    let mut done = [false; navigation::HEADINGS];
    let mut best = prospects;
    let mut result = None;
    for (i, a) in ports.iter().enumerate() {
        if i >= best {
            break;
        }
        if done[a.heading] {
            continue;
        }
        done[a.heading] = true;
        let mut land = survey.project(a.frame);
        // The uninhabited frame is surveyed before a town is tested.
        let reserve = if fine {
            reserve::Reserve::survey(&land, 1)
        } else {
            reserve::Reserve::measure(&land)
        };
        if reserve.choices.is_empty() {
            for rank in i..best {
                if ports[rank].heading == a.heading {
                    reasons[rank] = Some(Rejection::Upland as usize);
                }
            }
            continue;
        }
        let walk = Walk::survey(&land, &reserve);
        let mut room = vec![None; CELLS];
        for rank in i..best {
            let port = ports[rank];
            if port.heading != a.heading {
                continue;
            }
            if closed.is_some_and(|q| port.geographic().dist(q) < 12.) {
                reasons[rank] = Some(Rejection::Closed as usize);
                continue;
            }
            match plan(&land, &walk, port, &reserve, &mut room) {
                Ok(mut plan) => {
                    let (origin, reach) = match plateau::choose(&land, plan.site, &reserve) {
                        Ok(v) => v,
                        Err(reason) => {
                            reasons[rank] = Some(reason as usize);
                            continue;
                        }
                    };
                    plateau::translate(&mut land, &mut plan, origin);
                    plan.reach = reach;
                    best = rank;
                    result = Some((land, plan));
                    break;
                }
                Err(reason) => reasons[rank] = Some(reason as usize),
            }
        }
    }
    let mut rejected = Rejections::default();
    for &i in reasons[..best].iter().flatten() {
        rejected[i] += 1;
    }
    assert_eq!(rejected.iter().sum::<usize>(), best);
    result
        .map(|(land, plan)| {
            (
                land,
                Plan {
                    rank: best + 1,
                    prospects,
                    rejected,
                    ..plan
                },
            )
        })
        .ok_or(rejected)
}
