//! Choose the inland datum after the ship's bearing and the town are
//! known. Only a whole-cell translation remains, so there is no second
//! interpolation, earthmoving or change to crossing and wheel clearances.
use super::*;
use access::Walk;

#[derive(Default, Clone, Copy, Debug)]
pub(super) struct Reach {
    pub low: P,
    pub high: P,
    pub area: usize,
    pub closest: f32,
    pub choices: usize,
}

fn bounds(lo: &mut P, hi: &mut P, q: P) {
    lo.x = lo.x.min(q.x);
    lo.z = lo.z.min(q.z);
    hi.x = hi.x.max(q.x);
    hi.z = hi.z.max(q.z);
}

pub(super) fn choose(land: &Land, walk: &Walk, s: Site) -> Option<(P, Reach)> {
    let connected = walk.reach(s.exit, None);
    let mut reach = Reach {
        low: s.exit,
        high: s.exit,
        ..Default::default()
    };
    let mut lo = s.origin - HALF;
    let mut hi = s.origin + HALF;
    bounds(
        &mut lo,
        &mut hi,
        navigation::berth(s.landing) - harbor::HALF - p(0., navigation::RUN),
    );
    // Prefix counts certify every vertex of the entire 56 x 94 m core,
    // including its edge. Keep its floor clear of inundation.
    let mut wet = vec![0u32; CELLS];
    let mut nearest = vec![f32::INFINITY; CELLS];
    for (i, c) in land.cells.iter().enumerate() {
        if c.h > country::SEABED || c.stage != NO_RIVER {
            bounds(&mut lo, &mut hi, point(i));
        }
        let flooded = c.h < SEA + 1. || (c.stage != NO_RIVER && elevation(c.stage) > c.h);
        wet[i] = u32::from(flooded);
        if i % WIDTH > 0 {
            wet[i] += wet[i - 1];
        }
        if connected[i] {
            bounds(&mut reach.low, &mut reach.high, point(i));
            nearest[i] = 0.;
            reach.area += (STEP * STEP) as usize;
        }
    }
    for i in WIDTH..CELLS {
        wet[i] += wet[i - WIDTH];
    }
    // Octile distance to an actual connected loaded route. This is a
    // conservative upper bound on straight-line distance to the route.
    for back in [false, true] {
        for k in 0..CELLS {
            let i = if back { CELLS - 1 - k } else { k };
            if connected[i] {
                continue;
            }
            for j in neighbors(i) {
                if (j < i) == back {
                    continue;
                }
                let step = if i / WIDTH == j / WIDTH || i % WIDTH == j % WIDTH {
                    STEP
                } else {
                    STEP * std::f32::consts::SQRT_2
                };
                nearest[i] = nearest[i].min(nearest[j] + step);
            }
        }
    }
    let mut best = f32::NEG_INFINITY;
    let mut found = None;
    for i in 0..CELLS {
        let q = point(i);
        let c = land.cells[i];
        if c.h < SEA + 4.
            || nearest[i] > 148.
            || q.x - lo.x > EAST - STEP
            || hi.x - q.x > EAST - STEP
            || q.z - lo.z > NORTH - STEP
            || hi.z - q.z > NORTH - STEP
            || land.grade(i) > 0.48
        {
            continue;
        }
        let d = q - s.origin;
        if d.x.abs() < HALF.x + 36. && d.z > -HALF.z - 64. && d.z < HALF.z + 46. {
            continue;
        }
        let a = node(q - p(30., 40.));
        let b = node(q + p(28., 56.));
        if wet[a] + wet[b]
            != wet[a / WIDTH * WIDTH + b % WIDTH] + wet[b / WIDTH * WIDTH + a % WIDTH]
        {
            continue;
        }
        reach.choices += 1;
        let mut height = 0.;
        let mut grade = 0.;
        let mut margin = 0.;
        for z in [-38., -16., 8., 32., 56.] {
            for x in [-28., 0., 28.] {
                let j = node(q + p(x, z));
                height += land.cells[j].h - SEA;
                grade += land.grade(j);
            }
        }
        for z in [-80., 0., 80.] {
            for x in [-64., 0., 64.] {
                let r = q + p(x, z);
                if inside(r) && access::dry(land, r, 1.5) {
                    margin += 1.;
                }
            }
        }
        let distance = q.dist(s.landing);
        let room = ease((distance - 142.) / 76.);
        let score = height / 15. + 0.24 * (c.h - SEA) - 1.7 * grade + 1.25 * margin + 34. * room
            - 0.055 * nearest[i]
            - 0.8 * land.grade(i);
        if score > best {
            best = score;
            found = Some(q);
        }
    }
    let q = found?;
    reach.low = reach.low - q;
    reach.high = reach.high - q;
    reach.closest = connected
        .iter()
        .enumerate()
        .filter_map(|(i, &ok)| ok.then(|| point(i).dist(q)))
        .fold(f32::INFINITY, f32::min);
    Some((q, reach))
}

pub(super) fn translate(land: &mut Land, plan: &mut choices::Plan, offset: P) {
    land.frame.origin = land.frame.geographic(offset);
    let mut cells = vec![Cell::ground(country::SEABED); CELLS];
    for (i, c) in land.cells.iter().enumerate() {
        let q = point(i) - offset;
        if inside(q) {
            cells[node(q)] = *c;
        } else {
            assert_eq!(c.h, country::SEABED);
            assert_eq!(c.stage, NO_RIVER);
        }
    }
    land.cells = cells;
    for section in land.rivers.iter_mut().flatten() {
        section.at = section.at - offset;
    }
    let s = &mut plan.site;
    for q in [
        &mut s.origin,
        &mut s.landing,
        &mut s.beacon,
        &mut s.wheel,
        &mut s.bridge,
        &mut s.well,
        &mut s.market,
        &mut s.exit,
    ] {
        *q = *q - offset;
    }
    plan.mill.at = s.wheel;
    plan.port.at = s.landing;
    plan.port.frame = land.frame;
}
