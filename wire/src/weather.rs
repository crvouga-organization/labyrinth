//! Local weather sampled from the same calendar on the authority and
//! every client. Time is in simulated ticks, air temperature in °C and
//! seasonal rainfall in mm/month. No view or traveller position enters it.
use crate::{
    DAY, DUSK, HZ, NIGHT, View,
    biome::{self, Season},
    stream,
};

#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Conditions {
    pub season: Season,
    /// Fraction of the sky obscured by cloud.
    pub cloud: f32,
    pub humidity: f32,
    /// Relative force and precipitation in the present air mass.
    pub wind: f32,
    pub rain: f32,
}

fn smooth(x: f32) -> f32 {
    let t = x.clamp(0., 1.);
    t * t * (3. - 2. * t)
}

/// A sea passage advances the almanac one month. The expedition clock
/// advances smoothly between monthly samples, including during long stays.
fn date(view: &View) -> f32 {
    ((f64::from(view.run % 12) / 12. + view.tick as f64 / (365.2425 * f64::from(DAY))).fract())
        as f32
}

fn pressure(seed: u64, tick: u64, span: u64, namespace: u64) -> f32 {
    let sample = |i| (stream(seed, namespace ^ i) >> 40) as f32 * (2. / 16777216.) - 1.;
    let i = tick / span;
    let t = smooth((tick % span) as f32 / span as f32);
    let a = sample(i);
    a + (sample(i + 1) - a) * t
}

pub fn at(seed: u64, view: &View) -> Conditions {
    let island = biome::island(seed);
    let season = island.climate.season(date(view));
    let air = seed ^ stream(u64::from(view.run), 0x57454154);
    // Wide low pressure systems carry showers, smaller fluctuations are
    // embedded in the same moving front. A bluff increases rising air.
    let front = pressure(air, view.tick, 127 * u64::from(HZ), 0x706573);
    let gust = pressure(air, view.tick, 19 * u64::from(HZ), 0x67757374);
    let lift = (island.setting.relief_m / 80.).clamp(0., 1.);
    local(season, front, gust, lift)
}

fn local(season: Season, front: f32, gust: f32, lift: f32) -> Conditions {
    let low = front * 0.84 + gust * 0.16;
    let wind = (0.27 + 0.44 * front.abs() + 0.2 * gust + 0.1 * lift).clamp(0., 1.);
    let humidity = (season.humidity + low * 0.12 + wind * lift * 0.06).clamp(0., 1.);
    let cloud = (season.cloud + low * 0.34 + (humidity - season.humidity) * 0.52).clamp(0., 1.);
    let rain = smooth((cloud - 0.63) / 0.34)
        * smooth((humidity - 0.70) / 0.25)
        * (season.rain_mm / 145.).min(1.);
    Conditions {
        season,
        cloud,
        wind,
        humidity,
        rain,
    }
}

/// The daylight watch has a fixed game-time budget so cargo journeys and
/// inhabitants can plan in seconds. Longer winter nights and short summer
/// nights follow the ratio of dark to light. Nights are compressed 2:1.
/// The 30 s mechanical warnings at dusk and dawn always run in real ticks.
pub fn advance(seed: u64, view: &View) -> u32 {
    const WATCH: u32 = NIGHT - DUSK;
    if !(NIGHT..DAY - WATCH).contains(&view.clock) {
        return (view.clock + 1) % DAY;
    }
    let light = biome::island(seed).climate.season(date(view)).daylight_h;
    let dark = (24. - light).max(1.);
    let duration = (DUSK as f32 * 0.5 * dark / light.max(1.)).round() as u64;
    let night = u64::from(DAY - WATCH - NIGHT);
    let span = duration.saturating_sub(u64::from(2 * WATCH)).max(night / 4);
    let n = view.tick % span;
    let increment = ((n + 1) * night / span - n * night / span) as u32;
    (view.clock + increment).min(DAY - WATCH)
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn one_front_connects_wind_cloud_moisture_and_rain_on_the_same_island() {
        for &seed in crate::worlds::installed() {
            let s = biome::island(seed).climate.season(0.);
            let clear = local(s, -0.7, 0., 0.4);
            let wet = local(s, 0.96, 0., 0.4);
            assert!(clear.cloud < wet.cloud && clear.humidity < wet.humidity);
            assert!(clear.rain <= wet.rain && clear.wind < wet.wind);
            assert_eq!(clear.season.daylight_h, wet.season.daylight_h);
            assert_eq!(clear.season.celsius, wet.season.celsius);
        }
    }
    #[test]
    fn solstices_keep_the_gate_warning_and_change_the_length_of_the_night() {
        let mut longest = 0;
        for &seed in crate::worlds::installed() {
            let mut elapsed = [0i32; 2];
            for (i, t) in elapsed.iter_mut().enumerate() {
                let mut v = View {
                    clock: DUSK,
                    tick: u64::from(DUSK),
                    run: 5 + i as u32 * 6,
                    ..Default::default()
                };
                while v.clock != 0 && *t < 4 * DAY as i32 {
                    v.clock = advance(seed, &v);
                    v.tick += 1;
                    *t += 1;
                    if *t == (NIGHT - DUSK) as i32 {
                        assert_eq!(v.clock, NIGHT);
                    }
                }
                assert_eq!(v.clock, 0);
            }
            longest = longest.max((elapsed[1] - elapsed[0]).abs());
        }
        assert!(longest > 120 * HZ as i32);
    }
}
