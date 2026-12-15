//! Heights at the roots come from the actual ground triangles. For distant
//! shelter use a 4 m horizon, including the tops of the perimeter stone.
use wire::{
    P, basin, country,
    grove::{self, DIRECTIONS},
    harbor,
    haven::Site,
    p, region, valley,
};

pub(super) const WIND: P = p(0.90, -0.44); // propagation of wire::gust in survey axes

// Integration adapters for the island-wide survey. The smaller basin in the
// original checkout uses the same unsurveyed-ground fallback as the meadow.
fn island_soil(seed: u64, x: f32, z: f32) -> Option<basin::Soil> {
    basin::sample(seed, x, z).or_else(|| {
        Some(basin::Soil {
            damp: country::moisture(seed, x, z),
            runoff: 0.,
        })
    })
}

fn sea_depth(seed: u64, q: P) -> f32 {
    (harbor::SEA - region::height(seed, q.x, q.z)).max(0.)
}

pub(super) fn road_distance(_seed: u64, q: P) -> f32 {
    if (region::MILL_END..=region::WALL_START).contains(&q.z) {
        (q.x - country::trail(q.z)).abs()
    } else {
        f32::INFINITY
    }
}

pub(super) fn reserved(seed: u64, land: &Site, q: P) -> bool {
    let P { x, z } = q;
    region::site(x, z)
        || region::detailed(x, z)
        || valley::gates(seed).iter().any(|portal| {
            let (along, side) = portal.offset(q);
            along.abs() < 16. && side < portal.half_width + 3.
        })
        // Working lanes, headlands and the waterworks apron.
        || ((z + 300.).abs() < 3. && x.abs() < 365.)
        || ((x.abs() - 360.).abs() < 3. && (-348. ..-296.).contains(&z))
        || ((z + 344.).abs() < 3. && x.abs() > 354.)
        || (x.abs() < 3. && (-336. ..-296.).contains(&z))
        || (x.abs() < 155. && (-1. ..=68.).contains(&z))
        || road_distance(seed, q) < 4.3
        || q.dist(country::OAK) < 13.
        || ((z + 218.).abs() < 3.8 && x > -20. && x < 50.)
        || land.field(q)
        || land.wet(q) > 0.45
        || land.plain(q) > 0.45
}

const STEP: f32 = 4.;
const HALO: f32 = 32.;
const WEST: f32 = grove::X.start as f32 * region::SIZE - HALO;
const SOUTH: f32 = grove::Z.start as f32 * region::SIZE - HALO;
const W: usize = ((grove::X.end as f32 * region::SIZE + HALO - WEST) / STEP) as usize + 1;
const H: usize = ((grove::Z.end as f32 * region::SIZE + HALO - SOUTH) / STEP) as usize + 1;

pub(super) struct Survey {
    pub seed: u64,
    pub land: &'static Site,
    crest: Vec<f32>,
}

#[derive(Clone, Copy, Debug)]
pub(super) struct SiteLight {
    pub ground: f32,
    pub sky: [f32; 8],
    pub light: f32,
    pub water: f32,
    pub exposure: f32,
    pub grade: f32,
    pub fitness: f32,
}

fn ramp(t: f32) -> f32 {
    let t = t.clamp(0., 1.);
    t * t * (3. - 2. * t)
}

// Centre the broad daylight arc on the game's south-west key light.
// Keep diffuse sky available even on a shaded face of the cut.
pub(super) fn daylight(sky: [f32; 8]) -> f32 {
    let diffuse = sky.iter().sum::<f32>() * 0.125;
    0.40 * diffuse + 0.20 * sky[4] + 0.29 * sky[5] + 0.11 * sky[6]
}

impl SiteLight {
    pub fn new(ground: f32, grade: f32, soil: basin::Soil, sky: [f32; 8]) -> Self {
        let light = daylight(sky);
        let spray = 1. - ramp((ground - harbor::SEA - 0.3) / 5.);
        let fetch = 0.58 * sky[4] + 0.42 * sky[3];
        let exposure = (fetch * (0.29 + 0.42 * spray + 0.36 * ramp(ground / 17.))
            + 0.22 * ramp(grade / 0.55))
        .min(1.);
        // Same catchment contribution and scour threshold as the meadow.
        let water = (soil.damp + soil.runoff * 0.43).min(1.);
        let scour = ((soil.runoff - 0.43) * 2.3).clamp(0., 1.);
        let fitness = (0.29 + 0.71 * ramp(water / 0.52))
            * (1. - 0.86 * scour)
            * (1. - 0.83 * ramp((grade - 0.18) / 0.45))
            * (1. - 0.75 * spray * fetch)
            * (0.31 + 0.69 * light);
        Self {
            ground,
            sky,
            light,
            water,
            exposure,
            grade,
            fitness,
        }
    }
}

impl Survey {
    pub fn new(seed: u64) -> Self {
        let seed = seed % valley::PAGES as u64;
        let mut crest: Vec<_> = (0..W * H)
            .map(|i| {
                region::height(
                    seed,
                    WEST + (i % W) as f32 * STEP,
                    SOUTH + (i / W) as f32 * STEP,
                )
            })
            .collect();
        for stone in valley::walls(seed) {
            let col = |x: f32| (((x - WEST) / STEP) as usize).min(W - 1);
            let row = |z: f32| (((z - SOUTH) / STEP) as usize).min(H - 1);
            let lo = stone.center - stone.half;
            let hi = stone.center + stone.half;
            for j in row(lo.z)..=row(hi.z + STEP) {
                for i in col(lo.x)..=col(hi.x + STEP) {
                    let h = &mut crest[j * W + i];
                    *h = h.max(stone.top);
                }
            }
        }
        Self {
            seed,
            land: wire::haven::site(seed),
            crest,
        }
    }

    fn sky(&self, q: P, h: f32) -> [f32; 8] {
        DIRECTIONS.map(|axis| {
            let mut slope = 0f32;
            for distance in [4., 8., 16., 24., HALO] {
                let r = q + axis * distance;
                let i = ((r.x - WEST) / STEP).round() as usize;
                let j = ((r.z - SOUTH) / STEP).round() as usize;
                let rise = self.crest[j * W + i] - h - 1.6;
                slope = slope.max(rise / distance);
            }
            1. - slope / (1. + slope * slope).sqrt()
        })
    }

    pub fn sample(&self, q: P) -> Option<SiteLight> {
        let h = |a: P| region::height(self.seed, a.x, a.z);
        let ground = h(q);
        if ground < harbor::SEA + 0.48
            || sea_depth(self.seed, q) > 0.
            || (self.land.wet(q) > 0. && ground < self.land.water_y + 0.18)
        {
            return None;
        }
        let dx = p(1., 0.);
        let dz = p(0., 1.);
        let [east, west, north, south] = [q + dx, q - dx, q + dz, q - dz].map(h);
        if east.min(west).min(north).min(south) < harbor::SEA + 0.18 {
            return None;
        }
        let grade = (east - west).hypot(north - south) * 0.5;
        if grade > 0.63 {
            return None;
        }
        let soil = island_soil(self.seed, q.x, q.z)?;
        Some(SiteLight::new(ground, grade, soil, self.sky(q, ground)))
    }

    // Count the dry part of the inner woodland mask in two-metre squares.
    // The second measurement discounts grades, salt spray and scoured soil.
    pub fn woodland(&self) -> (usize, f32) {
        let mut dry = 0;
        let mut fertile = 0.;
        let extent = (wire::haven::MASK_SIDE / 2) as i32 * 4;
        for x in -extent..=extent {
            for z in -extent..=extent {
                let q = self.land.forest + p(x as f32, z as f32) * region::STEP;
                if self.land.forest(q) > 0.8
                    && !reserved(self.seed, self.land, q)
                    && let Some(site) = self.sample(q)
                {
                    dry += region::STEP.powi(2) as usize;
                    fertile += region::STEP.powi(2) * site.fitness;
                }
            }
        }
        (dry, fertile)
    }

    pub fn check_density(&self, interior: usize) {
        let (dry, fertile) = self.woodland();
        // A mask that reaches the water can contain very little soil. Keep
        // at least one stem per 60 productive m², up to the full 350, plus
        // a floor of 80 per hectare across the entire dry footprint.
        let minimum = ((fertile / 60.).ceil() as usize)
            .min(350)
            .max(dry.div_ceil(125));
        assert!(
            dry > 0 && interior >= minimum,
            "page {}: {interior} inner stems, require {minimum} on {dry} dry m²",
            self.seed
        );
    }
}
