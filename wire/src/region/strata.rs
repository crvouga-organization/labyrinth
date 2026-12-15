//! Topographic inputs to the offline catchment and masonry workshops.
//! These functions are never evaluated by the player or authority.
//! In the lee of the divide, differential erosion leaves a high rim,
//! an elevated catchment and a dipping sequence of resistant strata.
//! Height and grade constraints along feature curves follow Hnaidi et al.
//! https://perso.liris.cnrs.fr/egalin/Articles/2010-terrain.pdf
use super::blend;
use crate::{P, WORKS_BED, p, stream, valley::Portal};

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
    strike: f32,
    spur: f32,
    flexure: f32,
}

fn ease(t: f32) -> f32 {
    blend(0., 1., t.clamp(0., 1.))
}
/// A nearly constant grade between two tangent benches. Unconstrained
/// smoothstep gives a 50% steeper climb at the middle of the slope.
fn ramp(t: f32) -> f32 {
    let x = t.clamp(0., 1.);
    const TOE: f32 = 0.145;
    let d = x.min(1. - x);
    let h = if d < TOE {
        d * d / (2. * TOE)
    } else {
        d - 0.5 * TOE
    } / (1. - TOE);
    if x < 0.5 { h } else { 1. - h }
}
fn unit(seed: u64, tag: u64) -> f32 {
    (stream(seed, tag) >> 40) as f32 * (1. / 16_777_216.)
}

impl Formation {
    pub fn for_page(page: u64) -> Self {
        let seed = stream(page, 0x666f_6c64);
        // Snap to a bed joint. Both the sill and the gate must sit on
        // whole survey vertices so a lowered shutter cannot leave a gap.
        let dir = if stream(seed, 1) & 1 == 0 { 1. } else { -1. };
        let x = dir * 8. * (3. + (stream(seed, 1) / 2 % 7) as f32);
        let z = -38. - 8. * (10. + (stream(seed, 2) % 5) as f32);
        let sill = 3.0 + 0.5 * (stream(seed, 3) % 9) as f32;
        Self {
            gate: Portal {
                center: p(x, z),
                outward: p(0., 1.),
                half_width: 2.,
                base: sill,
            },
            divide: z - 63. - (stream(seed, 4) % 11) as f32,
            prominence: 29. + unit(seed, 5) * 5.,
            width: 158. + unit(seed, 6) * 59.,
            heading: (unit(seed, 7) - 0.5) * 0.85,
            throw: 23. + unit(seed, 8) * 29.,
            shoulder: if stream(seed, 9) & 1 == 0 { 1. } else { -1. },
            phase: unit(seed, 10) * std::f32::consts::TAU,
            offset: (unit(seed, 11) - 0.5) * 52. + 0.16 * x,
            strike: 34. + unit(seed, 12) * 69.,
            spur: 58. + unit(seed, 13) * 65.,
            flexure: (unit(seed, 14) - 0.5) * 0.7,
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
                self.offset * 0.61 + a.x * 0.50 - self.shoulder * 15.,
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

    /// The lock court sits in the leeward saddle. Its retaining course
    /// cuts the uphill flow. Keep a transverse rail on the level apron.
    pub fn lock(self) -> crate::valley::lock::Site {
        let a = self.gate.center;
        let depth = super::WALL_START - a.z;
        // Site the pan across the catchment from the low entrance. This
        // leaves the old drain between them useful once its pin releases.
        let x = -a.x.signum() * ((43. + 22. * self.heading + 7. * self.shoulder) / 8.).round() * 8.;
        let z = a.z + (depth * (0.53 + 0.14 * self.heading) / 8.).round() * 8.;
        let base = self.gate.base + (WORKS_BED - self.gate.base) * ramp((z - 5. - a.z) / depth);
        crate::valley::lock::Site::new(p(x, z), (100. * base).round() * 0.01, self.shoulder)
    }

    pub fn height(self, q: P, natural: f32) -> f32 {
        let P { x, z } = q;
        if z <= -316. || z >= 158. || x.abs() >= 254. {
            return natural;
        }
        let gate = self.gate;
        let depth = z - gate.center.z;
        let creek = (x * 0.054 + self.phase + z * 0.022).sin();
        let apron = ease((z + 316.) / 14.) * ramp((254. - x.abs()) / 88.) * ramp((158. - z) / 74.);
        let road_lateral = (x - self.path(z)).abs();
        // A broad oblique bed lies across the direction of drainage. Its
        // downward limb makes a true basin below the lip of the works.
        let bank = ramp((road_lateral - 4.) / 48.);
        let tilt = (0.31 * self.heading * x + 5. * creek) * bank;
        let divide = self.divide + tilt;
        let crown = self.prominence + 3.65 * creek * bank;
        let uphill = ramp((z + 313.) / (divide + 313.));
        let descent = ramp((z - divide) / (gate.center.z - divide));
        let approach = crown * uphill + (gate.base - crown) * descent;
        let low = blend(
            natural,
            approach,
            ramp((119. - road_lateral) / 81.) * ease((z + 316.) / 12.),
        );

        // The old waterworks lie high on an impermeable layer. Build out
        // the dip to the sill first, then add a sinuous resistant spur on
        // one side, and a gentler eroded shelf on the other. There is no
        // radial ceiling tying the whole range to the outlet elevation.
        let along = x - gate.center.x;
        let drift = self.heading * along + 7. * creek;
        let strike = self.shoulder * (self.strike + self.flexure * depth)
            + 18. * (self.phase + z * 0.029).sin();
        let spur = ease(1. - (x - strike).abs() / self.spur);
        let cut = ease((x.abs() - 24.) / 78.);
        let dip = ramp((depth + drift * cut) / (super::WALL_START - gate.center.z));
        let bench = gate.base + (WORKS_BED - gate.base) * dip;
        let rise = ramp((depth + drift * 0.35 + 11.) / 147.);
        let weather = (0.024 * x - 0.041 * z + self.phase).cos();
        let fold = (2.9 * weather + creek * 1.65) * rise;
        // Beyond the impoundment a cross-fold rises again. Its lowest
        // grade leads round one flank into the hollows behind the divide.
        let reverse = ramp((z + 8. + (x * self.heading + 5. * creek) * cut) / 111.);
        let crown = ease(1. - (x + self.shoulder * self.strike + 0.27 * z).abs() / 158.);
        // A single prominent resistant flank, cut by transverse gullies.
        // The opposing bed is deeply eroded. Avoid a matched pair of
        // peaks framing a straight route along the lowest contour.
        let head = (self.shoulder * x + self.heading * z + 21. * creek - 4.) / 78.;
        let shoulder = rise * ease(head);
        let scarp = (0.069 * z + self.phase + 0.041 * x).cos();
        let gully = ease((0.35 - scarp) * 0.83);
        let bed = bench
            + rise * (self.throw * spur - 7. * (1. - spur)) * cut
            + shoulder * (9. + 0.30 * self.throw - 10. * gully)
            + (4. + 13. * crown) * reverse * ease((x.abs() - 17.).max(z - 56.) / 55.);
        let outcrop = (bed * 0.13 + 0.17 * creek).fract();
        let lip = (ease((outcrop - 0.14) / 0.72) - outcrop) * 1.2;
        let abutment = ease(
            ((x.abs() - 29.)
                .max(0.)
                .hypot((super::WALL_START - z).max(0.)))
                / 42.,
        );
        let ancient = bed + abutment * (fold + lip);
        let inner = blend(low, ancient, (depth + 28.) / 44.);
        // Two limbs of the seaward fold descend at different angles.
        // Where one survives it forms an intermediate horizon. Outside
        // the saddle the drainage curves around it towards open country.
        let lateral = along * self.shoulder;
        let cross = depth + 0.31 * lateral - 5. * creek;
        let headland = ease(1. - (cross + 9.).abs() / 48.)
            * ease(1. - (lateral - 51. - self.offset).abs() / 89.);
        let reef = ease(1. - (depth - 0.18 * lateral + 2. * creek - 26.).abs() / 37.)
            * ease(1. - (lateral + 62.).abs() / 68.);
        let apron_cut = ramp((road_lateral - 3.) / 27.);
        let inner = inner + (16. * headland + 8.7 * reef) * apron_cut;
        let h = blend(natural, inner, apron);
        // Cut and fill as little as possible. A grade envelope allows
        // high banks to remain while the pan and rail stay exactly level.
        let lock = self.lock().gate;
        let r = q - lock.center;
        let dist = (r.x.abs() - 10.)
            .max(0.)
            .hypot((-16. - r.z).max(r.z - 2.).max(0.));
        let bank = 0.40 * dist;
        let h = blend(
            h.clamp(lock.base - bank, lock.base + bank),
            h,
            (dist - 14.) / 96.,
        );
        // Make the joint flush, then feather it into the available apron.
        let (along, across) = gate.offset(q);
        let dist = along.abs().max(across - gate.half_width);
        blend(gate.base, h, (dist - 2.) / 10.)
    }
}
