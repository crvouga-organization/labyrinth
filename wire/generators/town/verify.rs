//! Independent checks on the final surface and occupied lots. The compiler
//! must fail before emitting a page whose painted route has no physical walk.
use super::*;
use std::collections::VecDeque;

pub(super) fn reach(plan: &Plan, closure: Option<Block>) -> Vec<bool> {
    let land = &plan.land;
    let mut open = land.open.clone();
    for b in plan.lots.iter().map(|l| l.block).chain(closure) {
        for i in land.patch(b.center, b.half + square(PAD)) {
            if b.contains(land.point(i), PAD) {
                open[i] = false;
            }
        }
    }
    let origin = land.node(land.site.landing);
    assert!(open[origin]);
    let mut queue = VecDeque::from([origin]);
    let mut seen = vec![false; CELLS];
    seen[origin] = true;
    while let Some(i) = queue.pop_front() {
        for (j, diag) in land::neighbors(i) {
            if seen[j] || plan.wear[j] < 64 || !open[j] {
                continue;
            }
            if diag
                && (!open[i / WIDTH * WIDTH + j % WIDTH] || !open[j / WIDTH * WIDTH + i % WIDTH])
            {
                continue;
            }
            seen[j] = true;
            queue.push_back(j);
        }
    }
    seen
}

fn geometry(plan: &Plan, seed: u64) {
    let land = &plan.land;
    for i in 0..CELLS {
        let q = land.point(i);
        assert!(land.height[i].is_finite());
        if land.height[i] != land.natural[i] {
            let in_foundation = plan.lots.iter().any(|l| l.block.contains(q, 0.001))
                || rect(land.site.well, WELL_HALF).contains(q, 0.001)
                || rect(land.site.market, MARKET_HALF).contains(q, 0.001);
            let at_joint =
                land.deck.contains(q, 6.) || rect(land.site.landing, p(2., 0.5)).contains(q, 5.);
            let compacted = plan.wear[i] > 0
                && land.height[i] < land.natural[i]
                && land.natural[i] - land.height[i] <= 0.03201;
            assert!(
                in_foundation || at_joint || compacted,
                "page {seed}, unjustified earthwork at {q:?}"
            );
        }
        if land.margin(q) <= 2. || land.river[i].is_some() {
            assert_eq!(
                land.height[i],
                inlet::height(seed, q).unwrap(),
                "page {seed} changed rim or streambed at {q:?}"
            );
        }
    }
    let site = land.site;
    for side in -6..=6 {
        let q = site.landing + p(side as f32 * 0.25, 0.);
        assert!(
            (land.level(q) - harbor::DECK).abs() < 0.001,
            "page {seed} pier lip {q:?}"
        );
    }
    let deck = land.deck;
    let span = deck.half.x.max(deck.half.z);
    assert!(land.river[land.node(deck.center)].is_some());
    let across = site.across;
    let side = p(-across.z, across.x);
    for sign in [-1., 1.] {
        for k in -5..=5 {
            let q = deck.center + across * (span * sign) + side * (k as f32 * 0.25);
            assert!(
                (land.level(q) - deck.top).abs() < 0.001,
                "page {seed} bridge lip at {q:?}"
            );
        }
    }
    assert!(plan.crossings > 0, "page {seed} no crossing demand");
}

// Sweep in both directions, including the radius traced when a carrier
// rotates a load. Do not rely solely on the vertices used by the search.
fn freight(plan: &Plan, seed: u64) -> (f32, f32, f32) {
    let land = &plan.land;
    assert_eq!(plan.route[0], land.site.landing);
    assert_eq!(plan.route.last(), Some(&land.site.exit));
    assert!((2..=WAYPOINTS).contains(&plan.route.len()));
    let mut solids = civic(land.site, land.deck).to_vec();
    solids.extend(plan.lots.iter().map(|l| l.block));
    let reach = harbor::HANDS.hypot(0.19) + harbor::RADIUS;
    let mut gap = f32::INFINITY;
    let mut length = 0.;
    let mut grade = 0f32;
    for pair in plan.route.windows(2) {
        let (a, b) = (pair[0], pair[1]);
        let d = a.dist(b);
        assert!(d > 0. && d < 3.6);
        length += d;
        let steps = (d / 0.125).ceil() as usize;
        for (a, b) in [(a, b), (b, a)] {
            let mut last = land.surface(a);
            for j in 0..=steps {
                let q = a + (b - a) * (j as f32 / steps as f32);
                let floor = land.surface(q);
                let i = land.node(q);
                assert!(
                    floor >= DRY && land.open[i] && plan.wear[i] >= 64,
                    "page {seed} lost road at {q:?}"
                );
                for wall in &solids {
                    let dx = ((q.x - wall.center.x).abs() - wall.half.x).max(0.);
                    let dz = ((q.z - wall.center.z).abs() - wall.half.z).max(0.);
                    gap = gap.min((dx * dx + dz * dz).sqrt());
                }
                grade = grade.max((floor - last).abs() * steps as f32 / d);
                last = floor;
            }
        }
    }
    assert!(gap >= reach, "page {seed} loaded clearance {gap} m");
    assert!(grade <= 0.42, "page {seed} loaded grade {grade}");
    (length, grade, gap)
}

fn census(seed: u64, plan: &Plan, reach: &[bool]) {
    let h = &plan.history;
    let homes = &h.households;
    assert_eq!(h.generations.len(), economy::COHORTS as usize);
    assert_eq!(homes.len(), plan.lots.len());
    let active = homes.iter().filter(|h| h.residents > 0);
    let mut workers = [0; 6];
    for (lot, home) in plan.lots.iter().zip(homes).filter(|(_, h)| h.residents > 0) {
        workers[home.work as usize] += usize::from(home.adults());
        assert!(
            reach[plan.land.node(home.workplace)],
            "page {seed} unreachable job {home:?}"
        );
        assert!(home.trips > 0 && home.adults() >= 2);
        assert!(f32::from(home.work_m) + 1. >= lot.door.dist(home.workplace));
        if home.work == Trade::Garden {
            assert!(
                h.holdings
                    .iter()
                    .any(|field| field.gate == home.workplace && field.harvest > 0)
            );
        }
    }
    assert!(homes[terrain::MILL].residents > 0 && homes[terrain::INN].residents > 0);
    assert!(
        workers[Trade::Market as usize] > 0
            && workers[Trade::Fish as usize] > 0
            && workers[Trade::Grain as usize] > 0
            && workers.iter().sum::<usize>() >= 2 * wire::RESIDENTS
            && h.generations.last().unwrap().population as usize >= 4 * wire::RESIDENTS
            && active.count() >= wire::RESIDENTS,
        "page {seed} insufficient staffed addresses {workers:?}"
    );
    assert_eq!(
        h.generations.iter().map(|g| g.crossings).sum::<u32>(),
        plan.crossings
    );
    // An unbuilt crossing may become useful as the town expands across
    // the water. Only count trips traversing the full span. Requiring
    // founders to use it would force their jobs onto opposite banks.
    let first = h
        .generations
        .iter()
        .position(|g| g.crossings > 0)
        .expect("bridge without a crossing in the settlement history");
    eprintln!("BRIDGE {seed} {} {}", first + 1, plan.crossings);
    assert!(
        h.generations
            .iter()
            .all(|g| g.flour == g.grain * 4 / 5 && g.exports <= g.catch)
    );
    assert_eq!(
        h.generations.last().unwrap().harvest,
        h.holdings.iter().map(|f| f.harvest).sum::<u16>()
    );
    for (i, field) in h.holdings.iter().enumerate() {
        let bed = rect(field.center, field.half);
        assert!(!plan.lots.iter().any(|l| overlaps(l.block, bed, 0.)));
        assert!(
            !h.holdings[..i]
                .iter()
                .any(|p| overlaps(rect(p.center, p.half), bed, 0.))
        );
        assert!(
            plan.land
                .patch(field.center, field.half)
                .all(|j| plan.land.river[j].is_none())
        );
        if field.harvest > 0 {
            let tenant = homes[field.tenant];
            assert!(tenant.residents > 0 && tenant.work == Trade::Garden);
            assert!(bed.contains(tenant.workplace, 1.01));
        }
    }
    let mut bytes = Vec::new();
    plan.write(seed, &mut bytes);
}

#[derive(Default)]
pub(super) struct Batch {
    previous: Vec<(u64, Vec<P>, Vec<u8>)>,
    worst_grade: (f32, u64),
    narrowest: Option<(f32, u64)>,
    longest: (f32, u64),
    shortage: (u16, u64, usize),
    departures: (u16, u64, usize),
    walk: (u16, u64),
    vacancies: (u8, u64),
    reused: usize,
    full_pages: usize,
    trade_mixes: std::collections::BTreeSet<[usize; 6]>,
}

impl Batch {
    pub fn check(&mut self, seed: u64, plan: &Plan) {
        geometry(plan, seed);
        let land = &plan.land;
        let lots = &plan.lots;
        let site = land.site;
        assert!(
            (MIN..=MAX).contains(&lots.len()),
            "page {seed}, only {} lots",
            lots.len()
        );
        assert_eq!(lots[terrain::MILL].trade, Trade::Mill);
        assert_eq!(
            lots[terrain::MILL].block.center,
            site.wheel + inlet::MILL_OFFSET
        );
        assert_eq!(lots[terrain::INN].trade, Trade::Inn);
        let seen = reach(plan, None);
        census(seed, plan, &seen);
        let reachable = |q: P| assert!(seen[land.node(q)], "page {seed}, unreachable {q:?}");
        for q in [site.landing, plan.stall, plan.well, site.exit] {
            reachable(q);
        }
        assert!(land.patch(site.bridge, square(0.6)).any(|i| seen[i]));
        let mut faces = [0; 4];
        let mut trades = [0; 6];
        let mut side_streets = 0;
        let mut dry = f32::INFINITY;
        let mut step = 0f32;
        let clear = rect(site.exit + p(0., 2.), p(1.35, 2.));
        let obstacles = civic(site, land.deck);
        assert!(obstacles.iter().all(|&o| !overlaps(clear, o, 0.)));
        for (i, &lot) in lots.iter().enumerate() {
            let b = lot.block;
            let d = lot.door - b.center;
            let face = DIRECTIONS
                .iter()
                .position(|&v| (v - d.unit()).len() < 0.001)
                .expect("cardinal facade");
            let gap = d.len() - if face < 2 { b.half.x } else { b.half.z };
            assert!((gap - 1.).abs() < 0.001);
            reachable(lot.door);
            assert!(
                obstacles
                    .iter()
                    // The drive touches the mill wall. Allow roundoff at that joint.
                    .all(|&o| !overlaps(b, o, -0.0001) && !o.contains(lot.door, PAD)),
                "page {seed} public obstruction {lot:?}"
            );
            assert!(!overlaps(clear, b, 0.));
            assert!(
                lots[..i]
                    .iter()
                    .all(|&l| !overlaps(b, l.block, 1.17) && lot.door.dist(l.door) >= 1.14)
            );
            assert!(lots.iter().all(|l| !l.block.contains(lot.door, PAD)));
            assert_eq!(plan.wear[land.node(b.center)], 0);
            for k in land.patch(lot.door, lot.yard().half) {
                assert!(
                    land.river[k].is_none()
                        && land.height[k] >= DRY
                        && !lots.iter().any(|l| l.block.contains(land.point(k), 0.)),
                    "page {seed}, wet or blocked yard {lot:?}"
                );
                dry = dry.min(land.height[k] - harbor::SEA);
            }
            step = step.max((land.level(lot.door) - land.level(lot.door - d.unit())).abs());
            let wall = b.top - land.level(b.center);
            assert!((3.0..=5.8).contains(&wall));
            if plan.route.iter().all(|&q| lot.door.dist(q) > 5.) {
                side_streets += 1;
            }
            faces[face] += 1;
            trades[lot.trade as usize] += 1;
        }
        assert!(step <= 0.26, "page {seed}, doorstep rise {step:.3}");
        assert!(
            trades.iter().all(|&n| n > 0)
                && side_streets >= 4
                && faces.iter().filter(|&&n| n > 0).count() >= 3,
            "page {seed} lacks districts, {side_streets} back doors, faces {faces:?}, trades {trades:?}"
        );

        let (length, grade, gap) = freight(plan, seed);
        if grade > self.worst_grade.0 {
            self.worst_grade = (grade, seed);
        }
        if length > self.longest.0 {
            self.longest = (length, seed);
        }
        if self.narrowest.is_none_or(|(d, _)| gap < d) {
            self.narrowest = Some((gap, seed));
        }
        let centers = lots.iter().map(|lot| lot.block.center).collect::<Vec<_>>();
        for (earlier, old, tread) in &self.previous {
            let similar = centers
                .iter()
                .filter(|&&q| old.iter().any(|&v| q.dist(v) <= 1.))
                .count();
            // Compare the worn area itself. A broad bay may leave much
            // less buildable land than an inland bend of the same size.
            let mut changed = 0;
            let mut paved = 0;
            for (&a, &b) in tread.iter().zip(&plan.wear) {
                changed += usize::from((a >= 100) != (b >= 100));
                paved += usize::from(a >= 100 || b >= 100);
            }
            assert!(
                3 * similar < 2 * centers.len().min(old.len()) && 5 * changed >= paved,
                "pages {earlier}/{seed} share {similar} centres, {changed}/{paved} differing path samples"
            );
        }
        self.previous.push((seed, centers, plan.wear.clone()));
        let earth = land
            .natural
            .iter()
            .zip(&land.height)
            .map(|(a, b)| (a - b).abs())
            .sum::<f32>()
            * SPACING
            * SPACING;
        let end = plan.history.generations.last().unwrap();
        self.vacancies = self.vacancies.max((end.vacant, seed));
        self.full_pages += usize::from(lots.len() == MAX);
        self.trade_mixes.insert(trades);
        self.reused += usize::from(plan.history.generations.iter().any(|g| g.reused > 0));
        for (i, g) in plan.history.generations.iter().enumerate() {
            self.shortage = self.shortage.max((g.shortfall, seed, i + 1));
            self.departures = self.departures.max((g.departures, seed, i + 1));
        }
        for home in &plan.history.households {
            if home.residents > 0 {
                self.walk = self.walk.max((home.work_m, seed));
            }
        }
        println!(
            "page {seed:2}  {} residents, {} vacant, {} lots, {} fish, {side_streets} off the main street, {dry:.2} m lowest yard, {step:.3} m highest doorstep, {} bridge trips, {length:.1} m freight walk, {grade:.3} peak grade, {gap:.2} m clearance, {earth:.1} m³ moved",
            end.population,
            end.vacant,
            lots.len(),
            trades[Trade::Fish as usize],
            plan.crossings
        );
    }

    pub fn finish(self) {
        let mut counts = self
            .previous
            .iter()
            .map(|(_, lots, _)| lots.len())
            .collect::<Vec<_>>();
        assert_eq!(counts.len(), wire::worlds::installed().len());
        counts.sort_unstable();
        let (min, median, max) = (
            counts[0],
            counts[counts.len() / 2],
            counts[counts.len() - 1],
        );
        // A single voyage or a pair of exact requested IDs does not
        // sample the spread of town sizes in a release survey.
        if counts.len() > 2 {
            assert!(max - min >= 3);
        }
        let (gap, narrow) = self.narrowest.unwrap();
        let (grade, steep) = self.worst_grade;
        let (length, far) = self.longest;
        println!(
            "{} towns, {min}–{max} buildings, median {median}. Steepest road {grade:.3} on {steep}, narrowest clearance {gap:.2} m on {narrow}, longest walk {length:.1} m on {far}.",
            counts.len()
        );
        let (deficit, hungry, season) = self.shortage;
        let (departed, exodus, census) = self.departures;
        let (work, haul) = self.walk;
        let (vacant, empty) = self.vacancies;
        println!(
            "{} founding trade mixes, {} at directory limit, {} with reused houses. Worst shortfall {deficit} sacks on {hungry} in cohort {season}, most departures {departed} on {exodus} in cohort {census}. Most vacant {vacant} on {empty}, longest current walk to work {work} m on {haul}.",
            self.trade_mixes.len(),
            self.full_pages,
            self.reused
        );
    }
}
