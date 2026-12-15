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

pub struct Canopy(Vec<f32>);

impl Canopy {
    pub fn page(seed: u64) -> Self {
        let mut shade = Self(vec![0.; W * H]);
        for x in EASTING {
            for z in NORTHING {
                for tree in region::trees(seed, (x, z)) {
                    shade.add(tree.pos, tree.height);
                }
            }
        }
        // A crown still shelters damp ground when the distant renderer
        // has replaced its branches with a cheaper mesh.
        static HEIGHTS: std::sync::OnceLock<[f32; 3]> = std::sync::OnceLock::new();
        let heights = HEIGHTS.get_or_init(|| {
            let plants = super::bower::load(include_bytes!("../../../content/current/bower.pack"));
            std::array::from_fn(|i| {
                assert_eq!(plants[i].kind, super::bower::Kind::ALL[i]);
                plants[i].height
            })
        });
        for plant in wire::regrowth::all(seed) {
            if plant.model <= wire::regrowth::SHRUB {
                shade.add(plant.pos, heights[plant.model as usize] * plant.scale);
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
                let cell = &mut self.0[z * W + x];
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
                self.0[j * W + i] += (1. - self.0[j * W + i]) * opacity;
            }
        }
    }

    fn shade(&self, at: P) -> f32 {
        let q = (at - Self::origin()) * (1. / STEP);
        self.0[q.z as usize * W + q.x as usize]
    }
}

pub fn verge(seed: u64, q: P) -> f32 {
    let P { x, z } = q;
    let road = if (region::MILL_END..=wire::valley::gates(seed)[0].center.z).contains(&z) {
        (x - wire::country::path(seed, z)).abs()
    } else {
        100.
    };
    let wear = terrain::wear(seed, q);
    road.min(wire::valley::passage_distance(seed, q))
        .min(tread(seed, q))
        .min((1. - wear) * 3.)
}

// Reconstruct the foot-worn centres of the works from every opening.
// More joints meet under a crossing than at the end of a blind drain.
// Closed walls never pull wear through the soil into an adjacent bay.
fn tread(seed: u64, q: P) -> f32 {
    use wire::valley::{bays, grid::*};
    let Some(i) = index(q) else { return 100. };
    let cell = bays(seed)[i];
    if cell & ACTIVE == 0 {
        return 100.;
    }
    let r = q - centre(i);
    let mut nearest = r.len();
    for (dir, (x, z)) in EDGES.iter().copied().enumerate() {
        if cell & (1 << dir) != 0 {
            let axis = p(x as f32, z as f32);
            nearest = nearest.min((r - axis * r.dot(axis).max(0.)).len());
        }
    }
    let junctions = (cell & 15).count_ones() as f32;
    nearest * (1.4 - 0.14 * junctions)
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
        let pigment = if wire::valley::works(seed, q) {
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
        let nibble = |x: f32| (x.clamp(0., 1.) * 15.).round() as u8;
        [
            (pigment >> 16) as u8,
            (pigment >> 8) as u8,
            pigment as u8,
            nibble(shade) << 4 | nibble(1. - 0.43 * path),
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
    let seed = 0x493cf1;
    let mut cover = Canopy(vec![0.; W * H]);
    let at = p(-32., -224.);
    let before = Soil::at(seed, at, &cover);
    cover.add(at + p(1., 0.), 11.);
    let after = Soil::at(seed, at, &cover);
    assert!(after.shade > 0.7 && cover.shade(at + p(2., 0.)) > 0.7);
    assert_ne!(before.vertex(seed, at, 1.), after.vertex(seed, at, 1.));
    assert!(matches!(after.habitat(at), Habitat::Shade));
    assert_eq!(before.path, after.path);
}
