//! The climate extension follows every original MILLB201 census row.
//! Only seasonal interpolation and local rooting potential run in play.
use super::{Biome, Island};
use crate::inlet::Soil;

#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Season {
    pub celsius: f32,
    /// Monthly precipitation in millimetres.
    pub rain_mm: f32,
    pub daylight_h: f32,
    pub humidity: f32,
    pub cloud: f32,
}

#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Climate {
    pub latitude_deg: f32,
    pub mean_c: f32,
    /// Annual precipitation in millimetres.
    pub rain_mm: f32,
    pub dry_month_mm: f32,
    pub humidity: f32,
    /// Longest monthly photoperiod. Use season() for the current day.
    pub daylight_h: f32,
    pub cloud: f32,
    /// Thermal and year-round water supply for humid forest, 0..1.
    pub jungle: f32,
    pub months: [Season; 12],
}

#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct Setting {
    /// Detached landforms of at least 256 square metres.
    pub islets: u16,
    /// Share of land in those detached components.
    pub satellite: f32,
    pub cliffs: f32,
    pub plains: f32,
    pub relief_m: f32,
    /// Fraction of above-sea-level samples on the wetted river bed.
    pub river: f32,
}

impl Climate {
    // Earlier packs had no calendar. Keep neutral, unvarying weather
    // and the old vegetation until an actual survey has been installed.
    pub(super) const LEGACY: Self = Self {
        latitude_deg: 0.,
        mean_c: 15.,
        rain_mm: 900.,
        dry_month_mm: 75.,
        humidity: 0.65,
        daylight_h: 12.,
        cloud: 0.5,
        jungle: 0.,
        months: [Season {
            celsius: 15.,
            rain_mm: 75.,
            daylight_h: 12.,
            humidity: 0.65,
            cloud: 0.5,
        }; 12],
    };

    /// Year fraction zero is January. The simulation owns the day length
    /// and year rate, including how daylight influences the light rig.
    pub fn season(&self, year_fraction: f32) -> Season {
        let month = year_fraction.rem_euclid(1.) * 12.;
        let i = month as usize % 12;
        let a = self.months[i];
        let b = self.months[(i + 1) % 12];
        let mix = |x: f32, y: f32| x + (y - x) * month.fract();
        Season {
            celsius: mix(a.celsius, b.celsius),
            rain_mm: mix(a.rain_mm, b.rain_mm),
            daylight_h: mix(a.daylight_h, b.daylight_h),
            humidity: mix(a.humidity, b.humidity),
            cloud: mix(a.cloud, b.cloud),
        }
    }
}

impl Island {
    /// Humid evergreen woodland shares the Grove habitat vote and people.
    pub fn jungle(&self) -> bool {
        matches!(self.biome, Biome::Grove) && self.climate.jungle >= 0.5
    }

    pub fn island_group(&self) -> bool {
        self.setting.islets > 0 && self.setting.satellite >= 0.05
    }

    /// Local stands can survive beyond a forest-dominated island. Cells
    /// vote as in the census, with moisture needed even on well-drained
    /// ground. The maximum of m(1-m²) is 2/(3√3).
    pub fn jungle_suitability(&self, soil: Soil) -> f32 {
        let m = soil.moisture;
        let roots = m * (1. - m * m) * (1. - soil.flood) * 2.598076;
        self.climate.jungle * roots * soil.cover * (0.5 + 0.5 * soil.fertility)
    }
}

pub const CLIMATE: &[u8; 8] = b"CLIMv001";
const ROW: usize = 8 + 2 * (8 + 6 + 12 * 5);

/// Quantised degrees and metres, tenths of a millimetre, minutes and
/// basis points. A full 256-world catalogue fits the original 64 KiB.
pub fn append(out: &mut Vec<u8>, seed: u64, c: Climate, s: Setting) {
    let start = out.len();
    out.extend(seed.to_le_bytes());
    let mut put = |x: f32, unit: f32| {
        let n = (x * unit).round();
        assert!((-32768. ..=65535.).contains(&n));
        out.extend((n as i32 as u16).to_le_bytes());
    };
    put(c.latitude_deg, 100.);
    put(c.mean_c, 100.);
    put(c.rain_mm, 10.);
    put(c.dry_month_mm, 10.);
    put(c.humidity, 10000.);
    put(c.daylight_h, 60.);
    put(c.cloud, 10000.);
    put(c.jungle, 10000.);
    put(s.islets as f32, 1.);
    put(s.satellite, 10000.);
    put(s.cliffs, 10000.);
    put(s.plains, 10000.);
    put(s.relief_m, 100.);
    put(s.river, 10000.);
    for m in c.months {
        put(m.celsius, 100.);
        put(m.rain_mm, 10.);
        put(m.daylight_h, 60.);
        put(m.humidity, 10000.);
        put(m.cloud, 10000.);
    }
    assert_eq!(out.len() - start, ROW);
}

pub(super) fn read(
    bytes: &[u8],
    seeds: &[u64],
    islands: &mut [Island],
) -> Result<(), &'static str> {
    let data = bytes
        .strip_prefix(CLIMATE)
        .ok_or("unknown climate extension")?;
    if data.len() != ROW * seeds.len() {
        return Err("wrong climate survey length");
    }
    let fraction = |v: f32| (0. ..=1.).contains(&v);
    for ((row, &seed), island) in data.chunks_exact(ROW).zip(seeds).zip(islands) {
        if row[..8] != seed.to_le_bytes() {
            return Err("incompatible climate identity");
        }
        let mut words = row[8..]
            .as_chunks::<2>()
            .0
            .iter()
            .copied()
            .map(u16::from_le_bytes);
        let mut word = || words.next().unwrap();
        let c = Climate {
            latitude_deg: word() as i16 as f32 / 100.,
            mean_c: word() as i16 as f32 / 100.,
            rain_mm: word() as f32 / 10.,
            dry_month_mm: word() as f32 / 10.,
            humidity: word() as f32 / 10000.,
            daylight_h: word() as f32 / 60.,
            cloud: word() as f32 / 10000.,
            jungle: word() as f32 / 10000.,
            months: [Climate::LEGACY.months[0]; 12],
        };
        let s = Setting {
            islets: word(),
            satellite: word() as f32 / 10000.,
            cliffs: word() as f32 / 10000.,
            plains: word() as f32 / 10000.,
            relief_m: word() as f32 / 100.,
            river: word() as f32 / 10000.,
        };
        let months = std::array::from_fn(|_| Season {
            celsius: word() as i16 as f32 / 100.,
            rain_mm: word() as f32 / 10.,
            daylight_h: word() as f32 / 60.,
            humidity: word() as f32 / 10000.,
            cloud: word() as f32 / 10000.,
        });
        if c.latitude_deg.abs() > 60.
            || c.daylight_h > 24.
            || !(-50. ..=60.).contains(&c.mean_c)
            || c.dry_month_mm > c.rain_mm
            || ![
                c.humidity,
                c.cloud,
                c.jungle,
                s.satellite,
                s.cliffs,
                s.plains,
                s.river,
            ]
            .into_iter()
            .all(fraction)
            || months.iter().any(|m| {
                !(-50. ..=60.).contains(&m.celsius)
                    || m.daylight_h > 24.
                    || !fraction(m.humidity)
                    || !fraction(m.cloud)
            })
        {
            return Err("invalid climate survey");
        }
        island.climate = Climate { months, ..c };
        island.setting = s;
    }
    Ok(())
}
