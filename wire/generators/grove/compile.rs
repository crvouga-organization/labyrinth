//! Stand history is compiled on the same pages the walker sees. Older
//! colonists shed seed into nearby openings. Resolve competition in age
//! order across the whole page, including each tile's eight neighbours.
use std::collections::BTreeMap;
use wire::{
    P,
    grove::{self, Crown, DIRECTIONS, Form, Species},
    p,
    region::{self, Tile},
    stream, valley,
};

mod passage;
mod survey;
use survey::{SiteLight, Survey, WIND, daylight, reserved};
#[cfg(test)]
mod tests;

const SPACING: f32 = 4.3;
const MICROSITES: u8 = 64;
const LAST_TAG: u8 = 2 * MICROSITES;
const TILE_LIMIT: usize = 42;
type Stands = BTreeMap<Tile, Vec<Plant>>;

#[derive(Clone, Copy)]
struct Plant {
    q: P,
    id: u64,
    tag: u8,
    years: u8,
    species: Species,
    site: SiteLight,
    height: f32,
}

impl Plant {
    fn disk(&self) -> (P, f32) {
        let trunk = region::Tree {
            pos: self.q,
            height: self.height,
            seed: self.id,
        };
        (trunk.pos, trunk.radius())
    }
}

fn cells() -> impl Iterator<Item = Tile> {
    grove::Z.flat_map(|z| grove::X.map(move |x| (x, z)))
}

fn near(stands: &Stands, q: P) -> impl Iterator<Item = &Plant> {
    let (x, z) = region::key(q);
    (z - 1..=z + 1)
        .flat_map(move |j| (x - 1..=x + 1).filter_map(move |i| stands.get(&(i, j))))
        .flatten()
}

fn unit(id: u64, purpose: u64) -> f32 {
    (stream(id, purpose) >> 40) as f32 / 16_777_216.
}

fn millimetres(v: f32) -> u16 {
    assert!((0. ..region::SIZE).contains(&v));
    (v * 1000.).round() as u16
}

// Wet feet favour willow. The exposed, drier shoulders favour pine.
// Dispersal from a local parent biases the mix, but the site can veto it.
fn species(id: u64, site: SiteLight, parent: Option<Species>) -> Species {
    let wet = site.water;
    let lee = 1. - site.exposure;
    let mut weights = [
        (1. - (wet - 0.55).abs() * 1.8).max(0.04) * (0.18 + 1.5 * lee),
        6. * (wet - 0.46).max(0.).powi(2) * (0.5 + lee),
        (0.21 + 0.6 * site.light) * (1. - (wet - 0.39).abs()),
        (0.12 + 2.7 * site.exposure) * (1. - wet).powi(2),
    ];
    if let Some(family) = parent {
        weights[family as usize] *= 5.;
    }
    let kinds = [Species::Oak, Species::Willow, Species::Birch, Species::Pine];
    let mut draw = unit(id, 73) * weights.iter().sum::<f32>();
    for (kind, weight) in kinds.into_iter().zip(weights) {
        draw -= weight;
        if draw <= 0. {
            return kind;
        }
    }
    Species::Pine
}

fn stature(kind: Species, years: u8, site: SiteLight, light: f32) -> f32 {
    let potential = [13.9, 10.7, 12.4, 12.8][kind as usize];
    let age = years as f32 / (years as f32 + 24.);
    let growth = (0.29 + 0.71 * site.fitness) * (0.64 + 0.36 * light) * (1. - 0.3 * site.exposure);
    // On a sheltered, well lit site the oldest generation grows past
    // the ordinary canopy. There is no nominated tree or fixed clearing.
    let veteran = ((years as f32 - 84.) / 32.).clamp(0., 1.);
    4.7 + (potential + 3.14 * veteran * light) * age * growth
}

fn microsites(survey: &Survey, tags: std::ops::RangeInclusive<u8>) -> Vec<Plant> {
    let mut sites = Vec::new();
    for cell in cells() {
        let origin = region::corner(cell);
        let tile = stream(stream(survey.seed, cell.0 as u64), cell.1 as u64);
        for tag in tags.clone() {
            let id = stream(tile, tag as u64);
            // Draw on the final integer lattice, including the very edge.
            // A guard band around each tile would leave a visible grid.
            let local = |purpose| (((stream(id, purpose) >> 32) * 32_000) >> 32) as f32 / 1000.;
            let q = origin + p(local(11), local(12));
            let seedling = tag > MICROSITES;
            if (seedling && survey.land.forest(q) <= 0.8) || reserved(survey.seed, survey.land, q) {
                continue;
            }
            let Some(site) = survey.sample(q) else {
                continue;
            };
            let woods = survey.land.forest(q);
            let colonise =
                (0.004 + 0.028 * site.water.powi(2) + 0.82 * woods.powi(2)) * site.fitness;
            let years = if seedling {
                // Younger than every established stem. A seedling still
                // needs a parent, enough light and its own open ground.
                4 + (unit(id, 16) * 2.) as u8
            } else if unit(id, 14) < colonise {
                44 + (unit(id, 15) * 72.) as u8
            } else {
                6 + (unit(id, 16) * 36.) as u8
            };
            sites.push(Plant {
                q,
                id,
                tag,
                years,
                site,
                species: Species::Oak,
                height: 0.,
            });
        }
    }
    sites.sort_unstable_by_key(|s| (std::cmp::Reverse(s.years), s.id));
    sites
}

// The age gap limits propagation to a few generations. Within one generation
// a newer seedling cannot itself become a seed source.
fn recruit(candidate: Plant, stands: &Stands) -> Option<Plant> {
    let Plant {
        q, id, years, site, ..
    } = candidate;
    let mut parent = None;
    let mut seed_rain = 0.;
    let mut shade = 0.;
    for tree in near(stands, q) {
        let delta = q - tree.q;
        let distance = delta.len();
        if distance < SPACING {
            return None;
        }
        if distance > 24. {
            continue;
        }
        let downwind = WIND.dot(delta.unit());
        if tree.years >= years + 18 {
            let reach = (8. + 0.85 * tree.height) * (1. + 0.18 * downwind);
            let supply = (1. - distance / reach).max(0.) * (0.53 + 0.47 * tree.site.fitness);
            if supply > seed_rain {
                parent = Some(tree.species);
                seed_rain = supply;
            }
        }
        let above = tree.site.ground + tree.height - site.ground;
        shade += ((above * 0.66 + 2. - distance) / 6.).clamp(0., 1.) * 0.53;
    }
    let light = site.light / (1. + shade);
    if years < 44 && unit(id, 23) >= seed_rain * 0.44 * site.fitness * (0.4 + 0.6 * light) {
        return None;
    }
    let kind = species(id, site, parent);
    if light < [0.16, 0.23, 0.29, 0.31][kind as usize] {
        return None;
    }
    let h = stature(kind, years, site, light);
    let height = millimetres(h) as f32 / 1000.;
    Some(Plant {
        species: kind,
        height,
        ..candidate
    })
}

fn establish(
    survey: &Survey,
    stands: &mut Stands,
    sites: &[Plant],
    trail: Option<&passage::Trail>,
) {
    for &site in sites {
        let Some(tree) = recruit(site, stands) else {
            continue;
        };
        if trail.is_some_and(|path| path.conflicts(tree.disk())) {
            continue;
        }
        // Keep the crown, roots and trunk outside the stone, including walls
        // in a neighbouring cell. The wet, spreading forms need the most room.
        let pad = tree.species.clearance(tree.height);
        if valley::walls(survey.seed)
            .iter()
            .any(|b| b.contains(tree.q, pad))
        {
            continue;
        }
        // The cargo lane needs sky above its verges. Wind and thin soil
        // widen breaks along exposed shoulders, away from sheltered woods.
        let q = tree.q;
        let opening = (1. - survey.land.forest(q)) * (tree.site.exposure + tree.site.grade);
        if survey::road_distance(survey.seed, q) < 1.9 + pad + opening * 2.4 {
            continue;
        }
        let tile = stands.entry(region::key(tree.q)).or_default();
        if tree.tag <= MICROSITES || tile.len() < TILE_LIMIT {
            tile.push(tree);
        }
    }
}

fn grow(survey: &Survey) -> Stands {
    let mut stands = Stands::new();
    let sites = microsites(survey, 1..=MICROSITES);
    establish(survey, &mut stands, &sites, None);
    let trail = passage::plan(
        survey.seed,
        std::iter::empty(),
        stands.values().flatten().map(Plant::disk),
    );
    let conflicts = stands
        .values()
        .flatten()
        .filter(|t| trail.conflicts(t.disk()))
        .count();
    if conflicts != 0 {
        // Re-run age competition so every recruit still has a real
        // seed source. Removing only the trunk could orphan its offspring.
        stands.clear();
        establish(survey, &mut stands, &sites, Some(&trail));
        eprintln!(
            "page {}: {conflicts} stem claims on habitat passages",
            survey.seed
        );
    }
    let interior = stands
        .values()
        .flatten()
        .filter(|t| survey.land.forest(t.q) > 0.8)
        .count();
    if interior < survey.minimum() {
        let seedlings = microsites(survey, MICROSITES + 1..=LAST_TAG);
        establish(survey, &mut stands, &seedlings, Some(&trail));
        eprintln!(
            "page {}: additional seed rain after {interior} inner stems",
            survey.seed
        );
    }
    stands
}

// Choose the nearest rotated, normalized form once, during compilation.
// Retain the actual sector strengths so the close model can open smaller forks.
fn fit(tree: &Plant, buds: [u8; 8], growth: P, light: f32) -> Crown {
    let mature = tree.years >= [44, 26, 30, 38][tree.species as usize];
    let base = tree.species as u16 * 16 + u16::from(mature) * 8;
    let mut best = f32::INFINITY;
    let mut result = Crown {
        model: base,
        turn: 0,
        years: tree.years,
        light,
        water: tree.site.water,
        sweep: growth.len().min(1.),
        buds,
    };
    for key in base..base + 8 {
        let form = Form::new(key);
        for (turn, axis) in DIRECTIONS.iter().enumerate() {
            let offset = growth - *axis * form.sweep;
            let mut error = 9. * offset.dot(offset);
            for (i, &branch) in form.branches.iter().enumerate() {
                let delta = branch as f32 - buds[(i + turn) % 8] as f32;
                error += delta * delta;
            }
            if error < best {
                best = error;
                result.model = key;
                result.turn = turn as u8;
            }
        }
    }
    result
}

fn crown(tree: &Plant, stands: &Stands) -> Crown {
    let mut sky = tree.site.sky;
    for other in near(stands, tree.q) {
        let delta = other.q - tree.q;
        let d = delta.len();
        if d < SPACING || d > 18. {
            continue;
        }
        let overlap = ((0.51 * (tree.height + other.height) - d) / 6.).clamp(0., 1.);
        let rise = other.site.ground + other.height - (tree.site.ground + 0.52 * tree.height);
        let shade = overlap * (rise / 4.).clamp(0., 1.);
        for (open, axis) in sky.iter_mut().zip(DIRECTIONS) {
            let facing = (delta.dot(axis) / d).max(0.);
            *open *= 1. - shade * facing.powi(4);
        }
    }
    let light = daylight(sky);
    let mut growth = WIND * (0.74 * tree.site.exposure);
    let mut buds = [0; 8];
    for (i, axis) in DIRECTIONS.iter().enumerate() {
        growth = growth + *axis * (0.38 * sky[i]);
        let pressure = (-axis.dot(WIND)).max(0.) * tree.site.exposure;
        let value = sky[i] - 0.65 * pressure + 0.61 * unit(tree.id, 90 + i as u64)
            - if tree.years < 24 { 0.22 } else { 0. };
        buds[i] = match value {
            v if v > 1.36 => 3,
            v if v > 1.07 => 2,
            v if v > 0.75 => 1,
            _ => 0,
        };
    }
    fit(tree, buds, growth, light)
}

pub fn bake() -> Vec<u8> {
    let mut directory = b"MILLg002".to_vec();
    let mut stems = Vec::new();
    let mut count = 0u32;
    directory.extend(count.to_le_bytes());
    for &seed in wire::worlds::installed() {
        let survey = Survey::new(seed);
        let stands = grow(&survey);
        let mut interior = 0;
        let first = count;
        let mut busiest = 0;
        for cell in cells() {
            let trees = stands.get(&cell).map_or(&[][..], Vec::as_slice);
            busiest = busiest.max(trees.len());
            assert!(
                trees.len() <= TILE_LIMIT,
                "page {seed} overloaded cell {cell:?}"
            );
            let mut tags = [false; LAST_TAG as usize + 1];
            for tree in trees {
                assert!(!std::mem::replace(&mut tags[tree.tag as usize], true));
                assert_eq!(region::key(tree.q), cell);
                assert!(tree.site.ground > wire::harbor::SEA);
                assert!(
                    near(&stands, tree.q).all(|t| t.id == tree.id || t.q.dist(tree.q) >= SPACING)
                );
                interior += usize::from(survey.land.forest(tree.q) > 0.8);
                let d = tree.q - region::corner(cell);
                for value in [d.x, d.z, tree.height] {
                    stems.extend(millimetres(value).to_le_bytes());
                }
                stems.push(tree.tag);
                stems.extend(crown(tree, &stands).encode());
                count += 1;
            }
            directory.extend(count.to_le_bytes());
        }
        eprintln!(
            "page {seed}: {} stems, {interior} inner forest, {busiest} busiest tile",
            count - first
        );
        survey.check_density(interior);
    }
    assert_eq!(stems.len(), count as usize * 12);
    directory.extend(stems);
    directory.extend(blake3::hash(&directory).as_bytes());
    assert!(directory.len() <= 2_000_000);
    directory
}

pub fn build() {
    std::fs::write(std::env::args().nth(1).unwrap(), bake()).unwrap();
}
