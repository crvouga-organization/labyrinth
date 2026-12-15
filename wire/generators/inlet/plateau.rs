//! The permanent ground reservation is measured separately from the late
//! port. Choose among intact uplands using only an integer grid translation.
//! A successful entrance, wheel and crossing keep every original clearance.
use super::*;
use choices::Rejection;
use exterior::Country;
use reserve::{GAP, Reserve};
use wire::valley::grid;

#[derive(Default, Clone, Copy, Debug)]
pub(super) struct Reach {
    pub low: P,
    pub high: P,
    pub area: usize,
    pub closest: f32,
    pub choices: usize,
    pub bays: usize,
    pub valleys: usize,
    pub exterior: usize,
    pub gap: f32,
    pub gate: P,
    pub plots: usize,
    pub pond: bool,
    pub haul: f32,
}

pub(super) fn choose(land: &Land, s: Site, uplands: &Reserve) -> Result<(P, Reach), Rejection> {
    let mut candidates = vec![];
    let mut best = f32::NEG_INFINITY;
    let mut result = None;
    let mut reason = Rejection::GateAccess;
    for site in &uplands.choices {
        let local_town = s.origin - site.at;
        let port = navigation::berth(s.landing - site.at);
        if !inside(local_town - HALF)
            || !inside(local_town + HALF)
            || !inside(port - harbor::HALF - p(0., navigation::RUN))
            || !inside(port + harbor::HALF)
        {
            continue;
        }
        let exit = s.exit - site.at;
        if ((grid::WEST..=grid::EAST).contains(&exit.x)
            && exit.z <= grid::NORTH
            && exit.z + 4. >= grid::SOUTH)
            || p(exit.x, exit.z + (-exit.z).clamp(0., 4.)).len() <= 200.
        {
            continue;
        }
        let gap = site.gap(s.origin);
        if gap < GAP {
            continue;
        }
        // Keep the bow on +z. The older entrance benefits from a broad
        // southern approach in this *local* frame, wherever it faces on
        // the natural coast.
        let d = site.at - s.exit;
        let approach = d.z / d.len().max(1.);
        let score = site.quality + 15. * approach + 0.04 * gap.min(150.) - 0.012 * d.len();
        candidates.push((score, site, gap));
    }
    if candidates.is_empty() {
        return Err(Rejection::Gap);
    }
    candidates.sort_by(|a, b| b.0.total_cmp(&a.0));
    let country = Country::measure(land, s);
    for (score, site, gap) in candidates {
        if score + 6. <= best {
            break;
        }
        let steps = country.cargo[node(site.gate)];
        if steps == u32::MAX {
            continue;
        }
        let area = country.outside(site.at);
        if area < 55000 {
            if matches!(reason, Rejection::GateAccess) {
                reason = Rejection::Exterior;
            }
            continue;
        }
        let (plots, pond) = country.capacity(site.at);
        if plots == 0 {
            reason = Rejection::Field;
            continue;
        }
        let score = score + if pond { 3. } else { 0. } + 3. * ease((area as f32 - 55000.) / 50000.);
        if score <= best {
            continue;
        }
        best = score;
        result = Some((
            site.at,
            Reach {
                low: country.low - site.at,
                high: country.high - site.at,
                area: country.area,
                closest: 0.,
                choices: uplands.choices.len(),
                bays: site.bays,
                valleys: site.valleys,
                gate: site.gate - site.at,
                exterior: area,
                gap,
                plots,
                pond,
                haul: steps as f32 * STEP,
            },
        ));
    }
    let (q, mut reach) = result.ok_or(reason)?;
    reach.closest = country
        .cargo
        .iter()
        .enumerate()
        .filter_map(|(i, &steps)| (steps != u32::MAX).then(|| point(i).dist(q)))
        .fold(f32::INFINITY, f32::min);
    (reach.closest <= 148.)
        .then_some((q, reach))
        .ok_or(Rejection::GateAccess)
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
