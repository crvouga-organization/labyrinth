//! Use one atmospheric state for direct sunlight, sky fill and aerial
//! perspective, after Preetham, Shirley & Smits (SIGGRAPH 1999,
//! https://doi.org/10.1145/311535.311545). This is an original, painterly
//! approximation. The baked horizon fixes the direction of the key light.
use super::{day_phase, smooth};
use crate::sky::SkyLight;
use bevy::prelude::Vec4;
use wire::{DUSK, HZ, View, harbor, weather::Conditions};

#[derive(Clone, Copy, Debug, PartialEq)]
pub(super) struct Air {
    pub sky: SkyLight,
    pub amber: f32,
    pub dark: f32,
    pub gold: f32,
    pub direct: f32,
    pub fill: f32,
    pub haze: f32,
}

// Approximate the inverse distribution of the baked cumulus red channel.
// The recipe puts the 40% contour at 0.5. Its middle is nearly linear,
// with longer tails at either end. The same offset goes to all receivers.
fn vapour_offset(cover: f32) -> f32 {
    0.5 * (cover - 0.40) + (cover - 0.64).max(0.).powi(2) - 2. * (0.22 - cover).max(0.).powi(2)
}

impl Air {
    pub fn new(view: &View, weather: &Conditions) -> Self {
        let (amber, dark) = day_phase(view.clock);
        let low_sun = (2. * (view.clock as f32 / DUSK as f32).min(1.) - 1.).powi(2);
        let gold = amber + 0.34 * (1. - dark) * (1. - amber) * low_sun;
        let summer = smooth((weather.season.daylight_h - 7.) / 10.);
        let moist = smooth((weather.humidity - 0.52) / 0.46);
        let cloud = weather.cloud;
        let rain = weather.rain;
        // Integrated prevailing drift in texture repeats. Multiplying elapsed
        // time by a changing gust speed would jump the cloud shadows.
        let t = view.tick as f32 / HZ as f32;
        let front = Vec4::new(
            0.30 - t * 3.32 / 720.,
            0.41 - t * 1.62 / 720.,
            harbor::SEA + 141. - 37. * moist - 12. * rain,
            vapour_offset(cloud),
        );
        let sky = SkyLight {
            front,
            air: Vec4::new(gold, dark, cloud, rain),
        };
        // A broken deck scatters more daylight into the shadows. Rain
        // absorbs part of both. Keep some skylight on moonless paths.
        let daylight = 0.96 + 0.12 * summer - 0.11 * low_sun;
        let direct = (1. - 0.62 * amber - 0.934 * dark)
            * (daylight + (1. - daylight) * dark)
            * (1.10 - 0.23 * cloud - 0.28 * rain);
        let fill = (1. - 0.45 * amber - 0.78 * dark) * (1.08 + 0.28 * cloud - 0.18 * rain);
        let haze = 0.53 + 0.38 * moist + 0.43 * rain;
        Self {
            sky,
            amber,
            dark,
            gold,
            direct,
            fill,
            haze,
        }
    }

    // Inverse metres. Damp sea air thins on the ridges, including when
    // the walker is still only a head above the terrain. The short-range
    // spray belongs to the cistern and never follows a traveller uphill.
    pub fn density(self, base: f32, y: f32, clearance: f32, spray: f32) -> f32 {
        let ridge = smooth((y - harbor::SEA - 4.) / 42.);
        let high = smooth((clearance - 14.) / 160.);
        base * self.haze * (1. - 0.24 * ridge) * (1. - 0.74 * high)
            + self.dark * 0.0045
            + spray * 0.014
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn cloud_forecast_matches_area_of_the_baked_bank() {
        let pack = include_bytes!("../../../content/current/cumulus.pack");
        let pixels = &pack[8..8 + 2 * 512 * 512];
        for percent in [5, 15, 25, 40, 50, 65, 80, 90, 95] {
            let forecast = percent as f32 / 100.;
            let threshold = (0.5 - vapour_offset(forecast)) * 255.;
            let covered = pixels
                .chunks_exact(2)
                .filter(|p| p[0] as f32 >= threshold)
                .count();
            let area = covered as f32 / (512. * 512.);
            assert!((forecast - area).abs() < 0.015, "{forecast} gave {area}");
        }
    }

    #[test]
    fn same_walk_changing_only_clouds_moves_light_from_sun_to_sky() {
        let view = View {
            tick: u64::from(DUSK / 2),
            clock: DUSK / 2,
            ..Default::default()
        };
        for &seed in wire::worlds::installed() {
            let mut conditions = wire::weather::at(seed, &view);
            conditions.cloud = 0.15;
            let sun = Air::new(&view, &conditions);
            conditions.cloud = 0.85;
            let bank = Air::new(&view, &conditions);
            // Same clock, same cloud positions and height. Only their
            // occupied area changes, including in the sea's reflection.
            assert_eq!(sun.sky.front.truncate(), bank.sky.front.truncate());
            assert!(sun.sky.front.w < bank.sky.front.w);
            assert!(sun.direct > bank.direct && sun.fill < bank.fill);
            assert_eq!(sun.haze, bank.haze);
            conditions.cloud = 0.15;
            assert_eq!(Air::new(&view, &conditions), sun);
        }
    }

    #[test]
    fn mist_separates_ridges_but_leaves_the_path_clear() {
        let view = View {
            clock: DUSK / 2,
            ..Default::default()
        };
        let mut conditions = wire::weather::at(wire::worlds::installed()[0], &view);
        let base = super::super::Lighting::default().look.haze;
        for wetness in [0., 1.] {
            conditions.humidity = wetness;
            conditions.rain = wetness;
            let air = Air::new(&view, &conditions);
            let coast = air.density(base, harbor::SEA + 1.6, 1.6, 0.);
            let hill = air.density(base, harbor::SEA + 41.6, 1.6, 0.);
            let contrast = |metres: f32| (-metres * coast).exp();
            assert!(hill < coast && contrast(20.) > 0.9);
            assert!(contrast(80.) - contrast(200.) > 0.14);
            assert!(contrast(400.) > 0.18);
        }
    }
}
