//! The same two-metre samples drive soil colour and plant competition.
//! Shade integrates nearby crowns across tile borders, independent of the
//! runtime camera. The live sun and the wind still move over that surface.
use super::stamps::Habitat;
use crate::atlas::{EASTING, NORTHING, ROWS, WIDTH};
use wire::{
    P, p,
    region::{self, CELLS, STEP},
    terrain,
};

const W: usize = WIDTH * CELLS + 1;
const H: usize = ROWS * CELLS + 1;

pub struct Canopy {
    cells: Vec<f32>,
    pub(super) yards: super::yards::Yards,
}

impl Canopy {
    fn empty(seed: u64) -> Self {
        Self {
            cells: vec![0.; W * H],
            yards: super::yards::Yards::new(seed),
        }
    }

    pub fn page(seed: u64) -> Self {
        let mut shade = Self::empty(seed);
        for x in EASTING {
            for z in NORTHING {
                for tree in region::trees(seed, (x, z)) {
                    shade.add(tree.pos, tree.height);
                    shade.yards.shelter(tree);
                }
            }
        }
        // A crown still shelters damp ground when the distant renderer
        // has replaced its branches with a cheaper mesh.
        static BOUNDS: std::sync::OnceLock<[(f32, f32); 3]> = std::sync::OnceLock::new();
        let bounds = BOUNDS.get_or_init(|| {
            let plants = super::bower::load(include_bytes!("../../../content/current/bower.pack"));
            std::array::from_fn(|i| {
                assert_eq!(plants[i].kind, super::bower::Kind::ALL[i]);
                (plants[i].height, plants[i].radius)
            })
        });
        for plant in wire::regrowth::all(seed) {
            if let Some(&(height, radius)) = bounds.get(plant.model as usize) {
                if plant.model <= wire::regrowth::SHRUB {
                    shade.add(plant.pos, height * plant.scale);
                }
                shade
                    .yards
                    .reserve(plant.pos, radius * plant.scale + wire::grove::SWAY);
            }
        }
        for wall in wire::valley::walls(seed) {
            shade.wall(seed, wall);
        }
        shade
    }

    fn wall(&mut self, seed: u64, wall: &wire::Block) {
        let base = region::height(seed, wall.center.x, wall.center.z);
        let width = ((wall.top - base) * 0.3).clamp(STEP, 10.);
        let origin = Self::origin();
        let min = wall.center - wall.half - p(width, width) - origin;
        let max = wall.center + wall.half + p(width, width) - origin;
        for z in (min.z / STEP).ceil() as usize..=((max.z / STEP) as usize).min(H - 1) {
            for x in (min.x / STEP).ceil() as usize..=((max.x / STEP) as usize).min(W - 1) {
                let q = origin + p(x as f32, z as f32) * STEP - wall.center;
                let dx = (q.x.abs() - wall.half.x).max(0.);
                let dz = (q.z.abs() - wall.half.z).max(0.);
                let contact = (1. - (dx * dx + dz * dz).sqrt() / width).max(0.);
                let cell = &mut self.cells[z * W + x];
                *cell = cell.max(contact * contact * 0.94);
            }
        }
    }

    fn origin() -> P {
        region::corner((EASTING.start, NORTHING.start))
    }

    fn add(&mut self, at: P, height: f32) {
        let spread = (height * 0.39).max(STEP);
        let center = (at - Self::origin()) * (1. / STEP);
        let reach = (spread / STEP).ceil() as usize;
        for j in (center.z as usize).saturating_sub(reach)..=(center.z as usize + reach).min(H - 1)
        {
            for i in
                (center.x as usize).saturating_sub(reach)..=(center.x as usize + reach).min(W - 1)
            {
                let d = (p(i as f32, j as f32) - center) * (STEP / spread);
                let opacity = (1. - d.dot(d)).max(0.) * 0.88;
                // Fraction of the sky blocked by independent crowns.
                self.cells[j * W + i] += (1. - self.cells[j * W + i]) * opacity;
            }
        }
    }

    fn shade(&self, at: P) -> f32 {
        let q = (at - Self::origin()) * (1. / STEP);
        self.cells[q.z as usize * W + q.x as usize]
    }
}

pub fn verge(seed: u64, q: P) -> f32 {
    let road = wire::tracks::distance(seed, q);
    let wear = terrain::wear(seed, q).max(wire::tracks::wear(seed, q));
    road.min(wire::valley::passage_distance(seed, q))
        .min(wire::valley::tread(seed, q))
        .min((1. - wear) * 3.)
}

fn blend(a: u32, b: u32, t: f32) -> u32 {
    let t = t.clamp(0., 1.);
    let mix = |k: u32| {
        ((((a >> k) & 255) as f32 * (1. - t) + ((b >> k) & 255) as f32 * t).round() as u32) << k
    };
    mix(16) | mix(8) | mix(0)
}

#[derive(Clone, Copy)]
pub struct Soil {
    pub shade: f32,
    pub wet: f32,
    pub scour: f32,
    pub path: f32,
}

impl Soil {
    pub fn at(seed: u64, q: P, cover: &Canopy) -> Self {
        let (wet, scour) = crate::atlas::growth(seed, q.x, q.z);
        Self {
            shade: cover.shade(q),
            wet,
            scour,
            path: verge(seed, q),
        }
    }

    pub fn vertex(self, seed: u64, q: P, y: f32) -> [u8; 4] {
        let P { x, z } = q;
        let Self {
            wet,
            scour,
            path,
            shade,
        } = self;
        let site = wire::haven::site(seed);
        let grain = (x * 0.758 + z * 0.33).sin() * (x * 0.241 - z * 0.74).cos();
        let grass = blend(0x969e45, 0x345e40, wet + grain * 0.14);
        let grass = blend(grass, 0x91914d, (y - 8.) * 0.055);
        let grass = blend(grass, 0x574c3d, scour * 0.9);
        let grass = blend(grass, 0x725541, site.wet(q) * 0.76);
        let litter = blend(0x806340, 0x405638, wet);
        let grass = blend(grass, litter, shade * 0.78);
        let clay = blend(0x9b673f, 0xd7ad70, 0.49 + 0.34 * grain);
        let dirt = blend(clay, 0x674939, wet * 0.31 + scour * 0.66);
        let pigment = if (-0.8..=2.1).contains(&(y - wire::harbor::SEA)) {
            super::littoral::tone(seed, x, z)
        } else if wire::valley::works(seed, q) {
            // Underfoot the soft stone has weathered to iron-rich silt.
            // Grass and moss take hold where the walls shade the joints.
            let stone = blend(0x65594a, 0x998050, 0.43 + grain * 0.38);
            let moss = blend(0x505533, 0x253c36, wet);
            let silt = blend(stone, moss, shade * 0.9 + wet * 0.32 + scour * 0.49);
            let loam = blend(litter, grass, 0.57 + 0.32 * grain);
            let cover = (path - 0.95) * 0.47 + 0.36 * shade + wet * 0.19;
            blend(silt, loam, cover + grain * 0.10)
        } else if site.field(q) {
            blend(0x88643b, 0xa16e40, grain * 0.42 + 0.46)
        } else {
            blend(
                dirt,
                grass,
                (path - 0.8 + grain * 0.24 - scour * 0.4) * 0.84,
            )
        };
        // The traversable joints around a moving leaf or rolling load
        // are kept bare even where regular foot traffic divides.
        let use_level = if wire::valley::works(seed, q) && super::swept(seed, q) {
            1.
        } else {
            1. - 0.43 * path
        };
        let nibble = |x: f32| (x.clamp(0., 1.) * 15.).round() as u8;
        [
            (pigment >> 16) as u8,
            (pigment >> 8) as u8,
            pigment as u8,
            nibble(shade) << 4 | nibble(use_level),
        ]
    }

    pub fn center(corners: [Self; 4]) -> Self {
        let avg = |f: fn(Self) -> f32| corners.map(f).iter().sum::<f32>() * 0.25;
        Self {
            shade: avg(|s| s.shade),
            wet: avg(|s| s.wet),
            scour: avg(|s| s.scour),
            path: avg(|s| s.path),
        }
    }

    pub fn habitat(self, q: P) -> Habitat {
        let P { x, z } = q;
        // Prevailing gusts press dry patches into long, torn bands.
        let ripple =
            (0.61 * x + 0.94 * z + (x * 0.51).sin() * 2.4).sin() * (z * 0.33 - x * 0.17).cos();
        let pressed = (0.09 - ripple * 0.66 + self.shade * 0.33).clamp(0., 1.);
        if self.path < 0.78 {
            Habitat::Shingle
        } else if self.path < 1.65 {
            Habitat::Verge
        } else if self.shade > 0.32 {
            Habitat::Shade
        } else if self.scour > 0.22 {
            Habitat::Stream
        } else if pressed > 0.48 && self.wet < 0.66 {
            Habitat::Straw
        } else if self.wet + 0.21 * ripple > 0.73 {
            Habitat::Reed
        } else if self.wet + 0.25 * ripple > 0.43 {
            Habitat::Hay
        } else {
            Habitat::Heath
        }
    }
}

#[test]
fn neighbouring_trees_change_the_same_soil_across_a_seam() {
    let seed = *wire::worlds::installed().last().unwrap();
    let mut cover = Canopy::empty(seed);
    let at = region::corner((0, 0));
    let before = Soil {
        shade: cover.shade(at),
        wet: 0.61,
        path: 3.,
        scour: 0.,
    };
    cover.add(at + p(1., 0.), 11.);
    let after = Soil {
        shade: cover.shade(at),
        ..before
    };
    assert!(after.shade > 0.7 && cover.shade(at + p(2., 0.)) > 0.7);
    assert!(before.shade < after.shade);
    assert!(matches!(after.habitat(at), Habitat::Shade));
    assert_eq!(before.path, after.path);
}
