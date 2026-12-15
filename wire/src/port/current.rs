//! Shared kinematics at the working reach. Coordinates below use survey +Z.
//! A float's phase is zero as its lip enters the stream on the upstream
//! side. The mixer and native view sample that same crossing independently.
use crate::{P, p, valley::PAGES};
use std::{f32::consts::TAU, sync::OnceLock};

pub const MAGIC: &[u8; 8] = b"MILLR001";
pub const RECORD: usize = 56;
const BUNDLED: &[u8] = include_bytes!("../../../content/current/millrace.pack");

pub fn installed() -> &'static [u64] {
    static IDS: OnceLock<[u64; PAGES]> = OnceLock::new();
    IDS.get_or_init(|| std::array::from_fn(|slot| slot as u64))
}

pub fn slot(seed: u64) -> usize {
    installed()
        .binary_search(&seed)
        .expect("unsupported expedition world")
}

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
    pub start: f32,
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

    fn read(bytes: &[u8], seed: u64) -> Self {
        let id = u64::from_le_bytes(bytes[..8].try_into().unwrap());
        assert_eq!(id, seed, "incompatible millrace survey");
        let at = |i: usize| {
            let value = f32::from_le_bytes(bytes[i..i + 4].try_into().unwrap());
            assert!(value.is_finite());
            value
        };
        let d = Self {
            center: p(at(8), at(12)),
            axle: at(16),
            radius: at(20),
            half_span: at(24),
            flow: p(at(28), at(32)),
            radians_per_second: at(36),
            entry: at(40),
            exit: at(44),
            start: at(48),
            paddles: u32::from_le_bytes(bytes[52..56].try_into().unwrap()) as usize,
        };
        assert!(
            d.paddles > 0
                && d.radius > 0.
                && d.half_span > 0.
                && d.radians_per_second * d.flow.z > 0.
        );
        d
    }
}

pub fn drive(seed: u64) -> Drive {
    static BANK: OnceLock<Box<[Drive]>> = OnceLock::new();
    let bank = BANK.get_or_init(|| {
        let ids = installed();
        let bytes = crate::content::read("millrace", BUNDLED, MAGIC, 65_536)
            .expect("invalid millrace inventory");
        assert_eq!(bytes.len(), ids.len() * RECORD);
        bytes
            .chunks_exact(RECORD)
            .zip(ids)
            .map(|(record, &id)| Drive::read(record, id))
            .collect()
    });
    bank[slot(seed)]
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::{inlet, port};

    #[test]
    fn both_audible_contacts_are_at_the_river_on_every_page() {
        for &i in installed() {
            let d = drive(i);
            assert_eq!(d.center, inlet::site(i).wheel);
            assert_eq!(Some(d.flow), inlet::flow(i, d.center));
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
