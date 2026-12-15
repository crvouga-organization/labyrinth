//! Ground available to wild plants beside the port. Both offline passes use
//! the same working space. The town's fine surface can support vegetation
//! without ever owning a second set of ground triangles.
//! Resource-limited establishment and competition for space follow
//! https://graphics.stanford.edu/papers/ecosys/ .
use wire::{Block, P, grove, harbor, inlet, p, port, region, terrain::town, tracks, valley};

pub(super) struct Yards {
    pub seed: u64,
    area: Block,
    well: P,
    occupied: Vec<Block>,
}

impl Yards {
    pub fn new(seed: u64) -> Self {
        let site = inlet::site(seed);
        let area = Block {
            center: site.origin,
            half: inlet::HALF,
            top: 0.,
        };
        let mut occupied = port::buildings(seed);
        occupied.extend([town::bridge(seed), harbor::pier(seed)]);
        // Reserve door swings and the dry step beyond the sill, even when
        // a family has only just arrived and the lane is not yet worn.
        for i in 0..town::plots(seed).len() {
            occupied.push(Block {
                center: town::door(seed, i),
                half: p(0.67, 0.67),
                top: 0.,
            });
        }
        if let Some(history) = town::history(seed) {
            for parcel in &history.holdings {
                if parcel.tended(&history.households) {
                    occupied.push(Block {
                        center: parcel.center,
                        half: parcel.half,
                        top: 0.,
                    });
                    occupied.push(Block {
                        center: parcel.gate,
                        half: p(0.58, 0.58),
                        top: 0.,
                    });
                }
            }
        }
        for &wall in valley::walls(seed) {
            let d = wall.center - site.origin;
            if d.x.abs() < area.half.x + wall.half.x + 3.
                && d.z.abs() < area.half.z + wall.half.z + 3.
            {
                occupied.push(wall);
            }
        }
        Self {
            seed,
            area,
            well: site.well,
            occupied,
        }
    }

    pub fn near(&self, q: P, margin: f32) -> bool {
        self.area.contains(q, margin)
    }

    pub fn reserve(&mut self, q: P, radius: f32) {
        if self.near(q, radius + 2.) {
            self.occupied.push(Block {
                center: q,
                half: p(radius, radius),
                top: 0.,
            });
        }
    }

    pub fn shelter(&mut self, tree: region::Tree) {
        let crown = grove::Crown::from_seed(tree.seed);
        let species = grove::Form::new(crown.model).species;
        self.reserve(tree.pos, species.clearance(tree.height));
    }

    /// The entire reach of a branch must miss people, stone and moving parts.
    pub fn room(&self, q: P, reach: f32) -> bool {
        // The outer paving ring of the well is 4.42 m out, 15 cm half-width.
        self.well.dist(q) > 4.58 + reach
            && !self.occupied.iter().any(|b| b.contains(q, reach + 0.12))
            && tracks::distance(self.seed, q) > 0.92 + reach
    }

    /// Use the centimetres above the water surface *after* local earthworks.
    /// The underlying soil still records pre-settlement salt and inundation.
    pub fn soil(&self, q: P) -> Option<inlet::Soil> {
        let seed = self.seed;
        if town::wear(seed, q).max(tracks::wear(seed, q)) >= 0.22 || inlet::water(seed, q).is_some()
        {
            return None;
        }
        let h = |a: P| region::height(seed, a.x, a.z);
        let bed = h(q);
        let water = inlet::stage(seed, q)
            .unwrap_or(harbor::SEA)
            .max(harbor::SEA);
        if bed < harbor::SEA + 0.33 || bed < water + 0.08 {
            return None;
        }
        let soil = inlet::soil(seed, q);
        if soil.flood > 0.84 || soil.cover + 0.45 * soil.fertility < 0.10 {
            return None;
        }
        let grade = |axis| h(q + axis) - h(q - axis);
        let slope = grade(p(0.5, 0.)).hypot(grade(p(0., 0.5)));
        let tide = (1. - (bed - water) * 1.55).clamp(0., 1.);
        (super::littoral::turf(slope, tide) >= 0.38).then_some(soil)
    }
}
