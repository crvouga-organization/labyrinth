//! Temporary adapter for the ten unpaged Blocks. Replace this module with
//! `use wire::terrain;` as soon as the town bank is available.
use std::sync::OnceLock;
use wire::{Block, COUNTRY, P, lane, p};

pub const MILL: usize = 0;
pub const INN: usize = 1;

pub fn plots(_: u64) -> &'static [Block] {
    static SITES: OnceLock<[Block; 10]> = OnceLock::new();
    SITES.get_or_init(wire::terrain::homes)
}

pub fn door(seed: u64, index: usize) -> P {
    let site = &plots(seed)[index];
    site.center - p(site.center.x.signum() * (site.half.x + 1.), 0.)
}

pub fn wear(seed: u64, a: P) -> f32 {
    let z = a.z + COUNTRY;
    let mut distance = ((a.x - lane(z)).abs() - 1.55).max(-73. - z);
    for (i, site) in plots(seed).iter().enumerate() {
        let start = site.center - p(site.center.x.signum() * site.half.x, 0.);
        let end = (door(seed, i).z + COUNTRY + 2.25).min(-41.);
        let axis = p(lane(end), end - COUNTRY) - start;
        let t = ((a - start).dot(axis) / axis.dot(axis).max(0.01)).clamp(0., 1.);
        distance = distance.min(a.dist(start + axis * t) - 0.84);
    }
    let court = p((a.x + 0.5) * 0.79, z + 54.).len() - 3.9;
    (0.5 - distance.min(court) * 1.36).clamp(0., 1.)
}
