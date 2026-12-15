//! Material response to the compiled survey at a position in game metres.
//! The inlet has already integrated slope, catchment, salt and deposition.
//! Meadow supplies the fraction of sky lost to other growth and stone, and
//! the old tread. Neither the pigment nor the roots depend on LOD.
use wire::{Block, P, inlet};

#[derive(Clone, Copy)]
pub(crate) struct Ground {
    pub soil: inlet::Soil,
    pub shade: f32,
    pub wear: f32,
}

impl Ground {
    pub fn at(seed: u64, q: P, shade: f32, wear: f32) -> Self {
        // The tread survey counts repeated livestock and field journeys.
        // Shared paths already include their heaviest traffic.
        let wear = wear.max(wire::husbandry::site(seed).wear(q));
        Self {
            soil: inlet::soil(seed, q),
            shade: shade.clamp(0., 1.),
            wear: wear.clamp(0., 1.),
        }
    }

    // A coarse turf can be green but regularly cut. Keep its leaf pigment
    // separate from the amount of upright growth the site can support.
    pub fn growth(self) -> f32 {
        let soil = self.soil;
        (0.63 * soil.cover + 0.37 * soil.fertility)
            * (0.72 + 0.28 * soil.moisture)
            * (1. - soil.flood)
            * (1. - 0.46 * self.shade)
            * (1. - self.wear)
    }

    pub fn foliage(self) -> u32 {
        let fresh = 0.55 * self.soil.moisture + 0.45 * self.soil.fertility;
        let open = mix(0xc6a151, 0x467d40, smooth((fresh - 0.16) * 1.64));
        mix(open, 0x306252, self.shade)
    }

    // The survey pigment retains local stone, grain and litter. Give thin
    // ground a russet undertone, then let grass cool the deeper pockets.
    // A damp, churned shoulder separates sod from the compacted centre.
    pub fn pigment(self, base: u32) -> u32 {
        let growth = self.growth();
        let shoulder = 4. * self.wear * (1. - self.wear);
        let dirt = mix(0xc29660, 0x70503d, self.soil.moisture);
        let litter = mix(0x997a46, 0x667044, self.shade);
        let sod = mix(litter, self.foliage(), 0.24 + 0.76 * smooth(growth));
        let verge = mix(sod, dirt, smooth(self.wear + 0.25 * shoulder));
        let strength = (0.42 - 0.28 * self.wear) * (1. - self.soil.flood);
        let c = mix(base, verge, strength);
        lab_paint::tint(c, 1. - shoulder * (0.045 + 0.085 * self.soil.moisture))
    }
}

/// Match the falloff from a foundation in the estuary earth bake. Evaluate
/// the square root once, after finding the nearest edge or corner.
pub(crate) fn shelter(q: P, walls: &[Block]) -> f32 {
    let mut gap = f32::INFINITY;
    for wall in walls {
        let d = q - wall.center;
        let x = (d.x.abs() - wall.half.x).max(0.);
        let z = (d.z.abs() - wall.half.z).max(0.);
        gap = gap.min(x * x + z * z);
    }
    (1. - gap.sqrt() / 1.21).max(0.).powi(2)
}

pub(super) fn smooth(x: f32) -> f32 {
    let t = x.clamp(0., 1.);
    t * t * (3. - 2. * t)
}

pub(crate) fn mix(a: u32, b: u32, t: f32) -> u32 {
    let w = (t.clamp(0., 1.) * 256.) as u32;
    let rb = 0xff00ff;
    let g = 0x00ff00;
    // Eight bits of fractional weight leave the red and blue products
    // side by side in a u32, including at either endpoint.
    let channels = |mask: u32| (((a & mask) * (256 - w) + (b & mask) * w) >> 8) & mask;
    channels(rb) | channels(g)
}
