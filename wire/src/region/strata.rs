//! Topographic inputs to the offline catchment and masonry workshops.
//! These functions are never evaluated by the player or authority.
//! In the lee of the divide, differential erosion leaves a high rim,
//! a softer basin and two stepped, tilted beds of resistant stone.
use super::blend;
use crate::{P, p, stream, valley::Portal};

#[derive(Clone, Copy)]
pub struct Formation {
    pub gate: Portal,
    pub divide: f32,
    pub prominence: f32,
    pub width: f32,
    pub heading: f32,
    pub throw: f32,
    pub shoulder: f32,
    phase: f32,
    offset: f32,
}

fn ease(t: f32) -> f32 {
    blend(0., 1., t.clamp(0., 1.))
}
fn unit(seed: u64, tag: u64) -> f32 {
    (stream(seed, tag) >> 40) as f32 * (1. / 16_777_216.)
}

impl Formation {
    pub fn for_page(page: u64) -> Self {
        let seed = stream(page, 0x666f_6c64);
        // Snap to a bed joint. Both the sill and the gate must sit on
        // whole survey vertices so a lowered shutter cannot leave a gap.
        let x = 8. * ((stream(seed, 1) % 9) as f32 - 4.);
        let z = -38. - 8. * (10. + (stream(seed, 2) % 5) as f32);
        let sill = 3.0 + 0.5 * (stream(seed, 3) % 9) as f32;
        Self {
            gate: Portal {
                center: p(x, z),
                outward: p(0., 1.),
                half_width: 2.,
                base: sill,
            },
            divide: z - 52. - (stream(seed, 4) % 15) as f32,
            prominence: 18. + unit(seed, 5) * 6.,
            width: 112. + unit(seed, 6) * 53.,
            heading: (unit(seed, 7) - 0.5) * 0.54,
            throw: 30. + unit(seed, 8) * 15.,
            shoulder: if stream(seed, 9) & 1 == 0 { 1. } else { -1. },
            phase: unit(seed, 10) * std::f32::consts::TAU,
            offset: (unit(seed, 11) - 0.5) * 41.,
        }
    }

    /// Two variable saddles. The track approaches the sill squarely,
    /// with a shallow traverse of the shoulder to ease the grade.
    pub fn path(self, z: f32) -> f32 {
        let a = self.gate.center;
        let bends = [
            (-316., 0.),
            (-266., self.offset),
            (
                self.divide,
                self.offset * 0.62 + a.x * 0.52 - self.shoulder * 12.,
            ),
            (a.z - 7., a.x),
            (a.z + 4., a.x),
        ];
        let first = bends[0];
        if z <= first.0 {
            return first.1;
        }
        for pair in bends.windows(2) {
            let [(z0, x0), (z1, x1)] = [pair[0], pair[1]];
            if z <= z1 {
                return blend(x0, x1, (z - z0) / (z1 - z0));
            }
        }
        a.x
    }

    pub fn height(self, q: P, natural: f32) -> f32 {
        let P { x, z } = q;
        if z <= -316. || z >= 103. || x.abs() >= 202. {
            return natural;
        }
        let gate = self.gate;
        let depth = z - gate.center.z;
        let shift = self.heading * x;
        let creek = (x * 0.054 + self.phase + z * 0.022).sin();
        let apron = ease((z + 316.) / 35.) * ease((202. - x.abs()) / 47.) * ease((103. - z) / 59.);
        let road_lateral = (x - self.path(z)).abs();
        let near = 1. - ease((road_lateral - 2.) / 27.);
        let gap = (z - self.divide).abs();
        // The far face falls into the gate basin. The long ascending
        // approach has a transverse runnel and a wind-scoured high point.
        let divide = self.prominence - 3.1 * ease((self.divide - z) / 95.);
        let uphill = ease((z + 292.) / (self.divide + 292.));
        let trough = -1.5 * (1. - ease((z + 255.).abs() / 36.));
        let descent = ease((z - self.divide) / (gate.center.z - self.divide));
        let approach = blend(trough, divide, uphill) * (1. - descent) + gate.base * descent;
        let ridge_gate = 1. - ease((gap - 8.) / 69.);
        let ridge = (0.72 + 0.28 * near) * ridge_gate;
        let low = blend(
            natural,
            approach + creek * (1. - near) * 2.6,
            (near * 0.98).max(ridge) * ease((z + 316.) / 24.),
        );
        let front = depth + shift + 6. * creek;
        let lateral = (x - 0.56 * gate.center.x + self.phase.cos() * 10.).abs();
        // A strike dipping into a broad saddle, interrupted by slower
        // eroding banks. The higher bed wanders from side to side.
        let dip = ease((front + 6.) / 155.);
        let fold = (0.012 * x - 0.024 * z + self.phase).cos();
        let resistant = ease((lateral - 6.) / 88.);
        let flank = (self.shoulder * x / 141.).clamp(-1., 1.);
        let high = gate.base
            + (self.throw + 8. * fold + 7. * flank) * dip
            + 12. * resistant * ease((front + 12.) / 65.);
        // A stream grades its valley to the downstream bed, even through
        // resistant strata. Limit the height of the *whole* tributary
        // hollow, rather than squeezing the last 20 m into a cliff at the
        // waterworks seam. The curved banks meet a nearly level floodplain.
        let dx = (x.abs() - 8.).max(0.);
        let dz = (super::WALL_START - z).max(z - 56.).max(0.);
        let valley = (dx * dx + dz * dz + 144.).sqrt() - 12.;
        let ceiling = 0.355 * valley;
        let relief = high.min(ceiling);
        let bench = relief * 0.125;
        let bed = bench.fract();
        let benches = (ease((bed - 0.13) / 0.67) - bed) * 1.36;
        let ancient = relief + (benches + 1.25 * creek) * ease(valley / 42.);
        let inner = blend(low, ancient, (depth + 28.) / 50.);
        let h = blend(natural, inner, apron);
        // Make the joint flush, then feather it into the available apron.
        let (along, across) = gate.offset(q);
        let dist = along.abs().max(across - gate.half_width);
        blend(gate.base, h, (dist - 2.) / 10.)
    }
}
