//! Shared kinematics at the working reach. Coordinates below use survey +Z.
//! A float's phase is zero as its lip enters the stream on the upstream
//! side. The mixer and native view sample that same crossing independently.
use crate::{P, inlet, p, port, terrain::town, valley::PAGES};
use std::{f32::consts::TAU, sync::OnceLock};

#[derive(Clone, Copy, Debug)]
pub struct Drive {
    pub center: P,
    pub axle: f32,
    pub radius: f32,
    pub half_span: f32,
    pub flow: P,
    pub paddles: usize,
    pub radians_per_second: f32,
    pub entry: f32,
    pub exit: f32,
    start: f32,
}

impl Drive {
    pub fn phase(self, seconds: f32) -> f32 {
        (self.start + seconds * self.radians_per_second.abs() / self.pitch()).rem_euclid(1.)
    }
    pub fn pitch(self) -> f32 {
        TAU / self.paddles as f32
    }
    pub fn angle(self, seconds: f32) -> f32 {
        self.radians_per_second * seconds
            + self.flow.z.signum() * (self.start * self.pitch() - self.entry)
    }
    pub fn lift_phase(self, seconds: f32) -> f32 {
        (self.phase(seconds) - (self.entry + self.exit) / self.pitch()).rem_euclid(1.)
    }
}

pub fn drive(seed: u64) -> Drive {
    static DRIVE: [OnceLock<Drive>; PAGES] = [const { OnceLock::new() }; PAGES];
    *DRIVE[(seed % PAGES as u64) as usize].get_or_init(|| survey(seed))
}

fn survey(seed: u64) -> Drive {
    let block = port::wheel(seed);
    let center = block.center;
    let surface = inlet::water(seed, center).expect("mill on wetted bed");
    let flow = inlet::flow(seed, center).expect("mill requires a surveyed current");
    let radius = (block.half.z - 0.055).min((block.top - surface) * 0.5 - 0.04);
    let half_span = (block.half.x * 0.67).min(block.half.x - 0.19);
    let paddles = 16;
    let mut dip = 0.18 * radius;
    // Even the corners of the floats must clear a rising bank. Evaluate
    // the bottom of the swept circle at the bed samples across the reach.
    for j in -6..=6 {
        let z = radius * j as f32 / 6.;
        let lift = radius - (radius * radius - z * z).max(0.).sqrt();
        for x in [-half_span, 0., half_span] {
            let bed = town::height(seed, center + p(x, z));
            dip = dip.min((surface + lift - bed - 0.045).max(0.));
        }
    }
    let axle = surface + radius - dip;
    let crossing = |sign: f32| {
        let (mut lo, mut hi) = (0_f32, std::f32::consts::FRAC_PI_2);
        for _ in 0..12 {
            let a = (lo + hi) * 0.5;
            let stage =
                inlet::stage(seed, center + p(0., sign * radius * a.sin())).unwrap_or(surface);
            if axle - radius * a.cos() < stage {
                lo = a;
            } else {
                hi = a;
            }
        }
        (lo + hi) * 0.5
    };
    // A loaded undershot wheel runs slower than the incident current.
    // The axle is east-west: sideways flow contributes only to spray.
    let slip = 0.64 * (dip / (radius * 0.18)).sqrt();
    let radians_per_second = flow.z * slip / radius;
    let distance = center.dist(inlet::site(seed).landing);
    let start = (distance * slip * paddles as f32 / (radius * TAU)).fract();
    Drive {
        center,
        axle,
        radius,
        half_span,
        flow,
        paddles,
        radians_per_second,
        entry: crossing(-flow.z.signum()),
        exit: crossing(flow.z.signum()),
        start,
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn both_audible_contacts_are_at_the_river_on_every_page() {
        for i in 0..PAGES as u64 {
            let d = drive(i);
            let speed = d.radians_per_second.abs();
            assert!(speed > 0. && speed * d.radius < d.flow.z.abs());
            let period = d.pitch() / speed;
            for lift in [false, true] {
                let t = if lift { d.lift_phase(0.) } else { d.phase(0.) };
                let hit = (1. - t) * period;
                let mut nearest = f32::INFINITY;
                for j in 0..d.paddles {
                    let a = d.angle(hit) + j as f32 * d.pitch();
                    let q = d.center + p(0., d.radius * a.sin());
                    if (a.sin() * d.radians_per_second > 0.) != lift {
                        continue;
                    }
                    if let Some(level) = inlet::water(i, q) {
                        let height = d.axle - d.radius * a.cos();
                        nearest = nearest.min((height - level).abs());
                    }
                }
                assert!(
                    nearest < 0.002,
                    "desynchronised page {i} lift {lift} gap {nearest}"
                );
            }
            let shaft = port::shaft(i);
            assert!((shaft.top - shaft.half.z - d.axle).abs() < 0.0001);
            let east_wall = d.center.x + inlet::MILL_OFFSET.x + inlet::MILL_HALF.x;
            assert!((shaft.center.x - shaft.half.x - east_wall).abs() < 0.0001);
        }
    }
}
