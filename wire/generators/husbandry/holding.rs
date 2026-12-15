//! Choose a dry lean-to and a connected grazing patch together. Compare
//! water journeys over land. The nearest blue pixel can be across a gorge.
use super::survey::{Land, N, NO_PATH, Paths, W, wet};
use wire::{P, basin, grove, harbor, haven, inlet, p, port, stock, terrain::town, tracks};

#[derive(Clone, Copy)]
pub struct Bank {
    pub drink: usize,
    pub water: P,
    pub level: f32,
}

pub struct Holding {
    pub pasture: P,
    pub graze: [P; 6],
    pub shelter: P,
    pub outward: P,
    pub bank: Bank,
}

fn bank(land: &Land, i: usize) -> Option<Bank> {
    let seed = land.seed;
    let at = land.at(i);
    let site = haven::site(seed);
    let y = land.y[i];
    // Reject salt water, piers and abutments before checking the reach of
    // a grazing animal. The hoof cell must also pass the usual dry tests.
    let stage = site.pond_stage(at).or_else(|| inlet::stage(seed, at))?;
    if (y - stage).abs() > 0.45 || stage < harbor::SEA + 0.4 || town::bridge(seed).contains(at, 1.5)
    {
        return None;
    }
    for d in grove::DIRECTIONS {
        let water = at + d * 0.68;
        let bed = port::floor(seed, water);
        let Some(level) = wet(seed, water, bed) else {
            continue;
        };
        if level - bed >= 0.005 && (0.0..=0.14).contains(&(y - level)) && level > harbor::SEA + 0.4
        {
            return Some(Bank {
                drink: i,
                water,
                level,
            });
        }
    }
    None
}

fn forage(land: &Land, i: usize) -> f32 {
    let q = land.at(i);
    let soil = inlet::soil(land.seed, q);
    let damp = basin::island_soil(land.seed, q.x, q.z).unwrap().damp;
    let site = haven::site(land.seed);
    let sun = (1. - 0.75 * site.forest(q)) * (1. - land.shade[i] as f32 / 255.);
    let water = (1. - 1.5 * (damp - 0.55).abs()) * (1. - soil.flood);
    (0.35 + 0.65 * soil.fertility) * sun * water * (1. + 0.5 * site.plain(q))
}

// Soil, light and inclination across the entire footprint. A cut through
// an existing through-road or an active crop would break another journey.
fn patch(land: &Land, centre: P, half: f32, max_change: f32) -> Option<f32> {
    let site = haven::site(land.seed);
    let edge = centre - land.farm;
    if edge.x.abs() <= half + haven::FIELD_HALF.x && edge.z.abs() <= half + haven::FIELD_HALF.z {
        return None;
    }
    let mut low = f32::INFINITY;
    let mut high = f32::NEG_INFINITY;
    for i in land.rect(centre, p(half, half)) {
        if land.exits[i] == 0 || land.wear[i] > 80 {
            return None;
        }
        low = low.min(land.y[i]);
        high = high.max(land.y[i]);
        if high - low > max_change {
            return None;
        }
    }
    if low < harbor::SEA + 0.65 || site.wet(centre) > 0.35 {
        return None;
    }
    Some(high - low)
}

pub fn choose(land: &Land, from_gate: &Paths, from_town: Option<&Paths>) -> Option<Holding> {
    let seed = land.seed;
    let banks: Vec<_> = (0..N)
        .filter(|&i| from_gate.effort[i] != NO_PATH)
        .filter_map(|i| bank(land, i))
        .collect();
    if banks.is_empty() {
        return None;
    }
    let to_water = land.paths(banks.iter().map(|b| b.drink));
    let mut best = None;
    // Start on the basin vertices. A narrow valley or a long workday
    // warrants testing every half-metre footing against the same limits.
    let step = if from_town.is_some() { 1 } else { 4 };
    for z in (28..W - 28).step_by(step) {
        for x in (28..W - 28).step_by(step) {
            let i = z * W + x;
            if from_gate.effort[i] == NO_PATH || to_water.effort[i] == NO_PATH {
                continue;
            }
            let centre = land.at(i);
            let Some(relief) = patch(land, centre, 5.5, 2.4) else {
                continue;
            };
            let grass = grove::DIRECTIONS
                .iter()
                .map(|&d| forage(land, land.index(centre + d * 3.5)))
                .sum::<f32>()
                / 8.;
            if grass < 0.08 {
                continue;
            }
            let drink = from_town.map(|_| to_water.walk(i).last().unwrap());
            for outward in grove::DIRECTIONS.into_iter().step_by(2) {
                let shelter = centre - outward * 9.;
                let Some(rise) = patch(land, shelter, 3.5, 0.8) else {
                    continue;
                };
                if tracks::distance(seed, shelter) < 4.5 || town::inside(seed, shelter) {
                    continue;
                }
                // Keep the centre aisle unobstructed between both parcels.
                let mid = centre - outward * 5.5;
                if land.rect(mid, p(1., 1.)).any(|j| land.exits[j] == 0) {
                    continue;
                }
                // Compare the full daily approach via the shelter and bank
                // when using the direct circuit. The rows and return leg
                // are common to these candidates. Measure again after the
                // posts, manger and walking shoulders are in place.
                let travel = if let (Some(town), Some(bank)) = (from_town, drink) {
                    let reach = town.effort[land.index(shelter)];
                    if reach == NO_PATH {
                        continue;
                    }
                    (reach as f32 + to_water.effort[i] as f32 + from_gate.effort[bank] as f32)
                        * 0.001
                } else {
                    from_gate.effort[i] as f32 * 0.001 + to_water.effort[i] as f32 * 0.0015
                };
                let cost = travel + 5. * relief - grass * 42.;
                let dry = land.y[land.index(shelter)] - land.y[i];
                let score =
                    ((cost + 10. * rise - 3. * dry.clamp(-0.8, 0.8)) * 1000.).round() as i32;
                if best.is_none_or(|(s, _, _, _)| score < s) {
                    best = Some((score, i, shelter, outward));
                }
            }
        }
    }
    let (_, i, shelter, outward) = best?;
    let pasture = land.at(i);
    let drink = to_water.walk(i).last().unwrap();
    let bank = banks.into_iter().find(|b| b.drink == drink).unwrap();
    // Select productive, separated bites. Keep a straight line to the
    // centre of the grazing patch so a flock can disperse and regroup.
    let mut spots = Vec::new();
    for j in land.rect(pasture, p(4., 4.)) {
        let r = pasture.dist(land.at(j));
        if (1.5..=4.).contains(&r) {
            spots.push((-(forage(land, j) * 10000.).round() as i32, j));
        }
    }
    spots.sort_unstable();
    let mut graze = [pasture; 6];
    for n in 0..graze.len() {
        let &(_, j) = spots
            .iter()
            .find(|&&(_, j)| graze[..n].iter().all(|&q| q.dist(land.at(j)) >= 1.6))
            .expect("insufficient graze spacing");
        graze[n] = land.at(j);
    }
    Some(Holding {
        pasture,
        shelter,
        outward,
        bank,
        graze,
    })
}

pub fn occupy(land: &mut Land, farm: &Holding) {
    for q in stock::posts(farm.shelter, farm.outward) {
        land.circle(q, stock::POST_RADIUS);
    }
    land.circle(
        stock::manger(farm.shelter, farm.outward),
        stock::MANGER_RADIUS,
    );
    land.link();
}
