//! Dress the clipped shoreline in the existing district batches. Keep the
//! water's positions, depth and downstream velocity intact. Motion stays
//! with the two drifting phases in gouache.wgsl (Vlachos, cited in
//! client/generators/estuary/README.md).
use lab_paint::{Dice, Paint, estuary};
use wire::{
    Block, P, basin, harbor, inlet, p, port, region, stream,
    terrain::{SPACING, format::WIDTH, town},
    tracks,
};

mod verge;

#[cfg(test)]
mod tests;

struct Edge {
    at: P,
    dry: P,
    length: f32,
    stage: f32,
    slope: f32,
    current: P,
}

impl Edge {
    /// The estuary clipper emits two zero-depth corners and one wet
    /// corner at each bank. In survey +Z the wet face is on the left.
    fn read(water: &Paint, ids: [usize; 3]) -> Option<(Self, [usize; 3])> {
        let mut ids = ids;
        let wet = ids.iter().position(|&i| water.colors[i][0] > 0.)?;
        ids.rotate_left((wet + 1) % 3);
        let [a, b, c] = ids;
        if water.colors[a][0] != 0. || water.colors[b][0] != 0. {
            return None;
        }
        let [[x, y, z], [u, h, w], [cx, _, cz]] = ids.map(|i| water.points[i]);
        let at = p(x + u, -z - w) * 0.5;
        let side = p(u - x, z - w);
        let length = side.len();
        let stage = (y + h) * 0.5;
        if length < 0.04 || stage <= harbor::SEA + 0.02 {
            return None;
        }
        let dry = p(side.z, -side.x) * (1. / length);
        let run = (at - p(cx, -cz)).dot(dry);
        let [dx, dz] = water.detail[c];
        Some((
            Self {
                at,
                dry,
                length,
                stage,
                slope: (water.colors[c][0] / run.max(0.04)).min(1.),
                current: p((dx - estuary::RIVER) * 8., -dz),
            },
            ids,
        ))
    }

    /// Restore the close shadow missed by the first 75 cm horizon sample.
    /// Breaking water is strongest over a shallow toe facing into the flow.
    /// Several cuts may share a corner. Keep the strongest contribution,
    /// including the workshop's bridge shelter and actual paddle wash.
    fn wash(&self, colors: &mut [[f32; 4]], [a, b, c]: [usize; 3], cobble: bool) {
        let shade = 0.15 + 0.52 * self.slope;
        for i in [a, b] {
            colors[i][1] = colors[i][1].max(shade);
        }
        let [depth, sky, foam, _] = &mut colors[c];
        let shallow = (1. - *depth / 0.38).max(0.);
        *sky = sky.max(0.56 * shade * shallow);
        let incident = (self.current.dot(self.dry) * 16.).clamp(0., 1.);
        let rough = if cobble { 0.86 } else { 0.12 };
        let speed = (self.current.len() / 0.18).min(1.);
        *foam = foam.max(shallow * speed * (0.46 * rough + 0.31 * incident));
    }

    /// A local stream per measured edge keeps changes to traffic or
    /// support on one bank from rerolling details on the opposite bank.
    fn brush(&self, seed: u64) -> Dice {
        let key = u64::from(self.at.x.to_bits()) << 32 | u64::from(self.at.z.to_bits());
        Dice(stream(seed, key))
    }
}

struct Banks {
    seed: u64,
    origin: P,
    occupied: Vec<Block>,
    bridge: Block,
    crossings: f32,
}

impl Banks {
    fn new(seed: u64) -> Self {
        let bridge = town::bridge(seed);
        let mut occupied = port::buildings(seed);
        occupied.extend([bridge, harbor::pier(seed)]);
        let history = town::history(seed);
        if let Some(h) = history {
            for field in &h.holdings {
                if field.tended(&h.households) {
                    occupied.push(Block {
                        center: field.center,
                        half: field.half,
                        top: 0.,
                    });
                }
            }
        }
        Self {
            seed,
            origin: inlet::site(seed).origin,
            occupied,
            bridge,
            crossings: history
                .and_then(|h| h.generations.last())
                .map_or(0., |g| g.crossings as f32),
        }
    }

    /// Approximate cutting back the verge at a working crossing. The number
    /// of loaded and foot trips in the last census only affects its apron.
    fn cutting(&self, q: P) -> f32 {
        let d = q - self.bridge.center;
        let gap = (d.x.abs() - self.bridge.half.x).max(d.z.abs() - self.bridge.half.z);
        let apron = (1. - gap / 3.).clamp(0., 1.);
        apron * self.crossings / (self.crossings + 110.)
    }

    /// Darken the wet foot on its actual half-metre supports. Material 6
    /// already carries the dry yard's contact occlusion and dampness.
    fn stain(&self, soil: &mut Paint, edge: &Edge) {
        let local = edge.at - self.origin + inlet::HALF;
        let i = (local.z / SPACING) as usize * WIDTH + (local.x / SPACING) as usize;
        for j in [i, i + 1, i + WIDTH, i + WIDTH + 1] {
            let rise = (soil.points[j][1] - edge.stage).max(0.);
            let wet = (1. - rise / 0.42).max(0.);
            let [contact, damp] = &mut soil.detail[j];
            *contact = contact.max(6. + wet * (0.10 + 0.17 * edge.slope));
            *damp = damp.max(wet);
        }
    }

    fn dress(&self, mesh: &mut Paint, edge: &Edge) -> bool {
        let mut dice = edge.brush(self.seed);
        // Sample in proportion to metres of shore, never vertex count.
        // The reserve includes the full wind excursion of a bent blade.
        if dice.r() > edge.length || self.occupied.iter().any(|b| b.contains(edge.at, 0.76)) {
            return false;
        }
        let lip = edge.at + edge.dry * 0.45;
        let grade = (region::height(self.seed, lip.x, lip.z) - edge.stage) / 0.45;
        let wear = |q| town::wear(self.seed, q).max(tracks::wear(self.seed, q));
        let traffic = wear(lip).max(wear(edge.at + edge.dry * 0.9));
        if !(0.06..1.15).contains(&grade) || traffic >= 0.22 {
            return false;
        }
        let earth = inlet::soil(self.seed, lip);
        let wet = basin::island_soil(self.seed, lip.x, lip.z).map_or(earth.moisture, |s| s.damp);
        let scour = (0.85 * grade + 1.2 * edge.current.unit().dot(edge.dry)).clamp(0., 1.);
        let growth = (0.56 * wet + 0.45 * earth.moisture + earth.fertility + 0.48 * earth.cover
            - 0.82 * scour)
            .clamp(0., 1.);
        if dice.r() < growth {
            let vigour = growth * (1. - self.cutting(lip)) * (1. - 4. * traffic);
            verge::sedges(mesh, self.seed, edge, &mut dice, vigour);
            false
        } else {
            verge::shingle(mesh, self.seed, edge, &mut dice, scour);
            true
        }
    }
}

pub(crate) fn riverbanks(seed: u64, district: &mut estuary::District) {
    let banks = Banks::new(seed);
    let water = &mut district.water;
    for &triangle in water.indices.as_chunks::<3>().0 {
        let Some((edge, ids)) = Edge::read(water, triangle.map(|i| i as usize)) else {
            continue;
        };
        // Water follows every reach. Restrict solid pigment and plant
        // silhouettes to the fine district so its culling bounds stay local.
        let local = edge.at - banks.origin;
        let in_town = local.x.abs() < inlet::HALF.x - 1. && local.z.abs() < inlet::HALF.z - 1.;
        if in_town {
            banks.stain(&mut district.soil, &edge);
        }
        let stone = in_town && banks.dress(&mut district.village, &edge);
        edge.wash(&mut water.colors, ids, stone);
    }
    district.village.surface(0);
}
