//! Site the largest standard wheel that fits this bearing, then solve
//! the useful immersion and the two contacts on the sloping water plane.
use std::f32::consts::{FRAC_PI_2, TAU};
use wire::{
    inlet, p,
    port::{
        self,
        current::{self, Drive},
    },
    terrain::town,
};

fn survey(seed: u64) -> Drive {
    let block = port::wheel(seed);
    let center = block.center;
    let surface = inlet::water(seed, center).expect("mill on wetted bed");
    let flow = inlet::flow(seed, center).expect("mill requires a surveyed current");
    let radius = (block.half.z - 0.055).min((block.top - surface) * 0.5 - 0.04);
    let half_span = (block.half.x * 0.67).min(block.half.x - 0.19);
    let paddles = 16;
    // Search the entire swept width and keep a 45 mm bed clearance.
    // The contact clock follows this fitted radius even in a shallow reach.
    let mut dip = 0.18 * radius;
    for j in -96..=96 {
        let z = radius * j as f32 / 96.;
        let lift = radius - (radius * radius - z * z).max(0.).sqrt();
        for i in -24..=24 {
            let x = half_span * i as f32 / 24.;
            let bed = town::height(seed, center + p(x, z));
            dip = dip.min(surface + lift - bed - 0.045);
        }
    }
    assert!(
        dip > 0.,
        "world {seed} has no room for a submerged float at {center:?}"
    );
    let axle = surface + radius - dip;
    let crossing = |sign: f32| {
        let (mut lo, mut hi) = (0_f32, FRAC_PI_2);
        for _ in 0..18 {
            let a = (lo + hi) * 0.5;
            let at = center + p(0., sign * radius * a.sin());
            let stage = inlet::stage(seed, at).expect("wheel outside measured reach");
            if axle - radius * a.cos() < stage {
                lo = a;
            } else {
                hi = a;
            }
        }
        (lo + hi) * 0.5
    };
    // Loaded undershot approximation. The east-west shaft extracts
    // power from the downstream component. Lateral flow advects foam.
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

pub fn bake() -> Vec<u8> {
    let mut out = current::MAGIC.to_vec();
    for &seed in wire::worlds::installed() {
        let d = survey(seed);
        let fields = [
            d.center.x,
            d.center.z,
            d.axle,
            d.radius,
            d.half_span,
            d.flow.x,
            d.flow.z,
            d.radians_per_second,
            d.entry,
            d.exit,
            d.start,
        ];
        assert!(fields.iter().all(|x| x.is_finite()) && d.flow.z * d.radians_per_second > 0.);
        let start = out.len();
        out.extend(seed.to_le_bytes());
        for x in fields {
            out.extend(x.to_le_bytes());
        }
        out.extend((d.paddles as u32).to_le_bytes());
        assert_eq!(out.len() - start, current::RECORD);
    }
    out.extend(blake3::hash(&out).as_bytes());
    out
}
