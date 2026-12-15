//! Survey the unoccupied inlet before transient weather, earthworks, or
//! local occupation can influence island identity.
use std::f32::consts::{PI, TAU};
use wire::{
    P,
    biome::{Climate, Island, Season, Setting},
    inlet::{self, STEP},
    p,
};

const W: usize = inlet::format::WIDTH;
const N: usize = inlet::format::CELLS;

pub(super) struct Land {
    height: Vec<f32>,
    river: usize,
}

impl Land {
    pub fn new() -> Self {
        Self {
            height: vec![0.; N],
            river: 0,
        }
    }

    pub fn add(&mut self, x: usize, z: usize, height: f32, wet: bool) {
        self.height[z * W + x] = height;
        self.river += usize::from(wet);
    }

    fn components(&self) -> Vec<usize> {
        let mut seen = vec![false; N];
        let mut sizes = Vec::new();
        let mut pending = Vec::new();
        for first in 0..N {
            if seen[first] || self.height[first] <= 0. {
                continue;
            }
            let mut size = 0;
            pending.push(first);
            seen[first] = true;
            while let Some(i) = pending.pop() {
                size += 1;
                // inlet::Triangle divides cells along the SW to NE
                // diagonal. Diagonally opposing banks on the other axis
                // cannot join across an underwater edge.
                for (dx, dz) in [(1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1)] {
                    let Some(x) = (i % W).checked_add_signed(dx) else {
                        continue;
                    };
                    let Some(z) = (i / W).checked_add_signed(dz) else {
                        continue;
                    };
                    if x >= W || z >= N / W {
                        continue;
                    }
                    let j = z * W + x;
                    if !seen[j] && self.height[j] > 0. {
                        seen[j] = true;
                        pending.push(j);
                    }
                }
            }
            sizes.push(size);
        }
        sizes.sort_unstable_by(|a, b| b.cmp(a));
        sizes
    }

    pub fn measure(&self, north: P) -> Terrain {
        let components = self.components();
        assert!(!components.is_empty(), "no emergent land to survey");
        let n = components.iter().sum::<usize>() as f32;
        let satellites = components[1..]
            .iter()
            .copied()
            .take_while(|&size| size as f32 * STEP * STEP >= 256.);
        let east = p(north.z, -north.x);
        let mut high = 0f32;
        let mut altitude = 0f64;
        let mut cliffs = 0;
        let mut plains = 0;
        let mut windward = [0f64; 2];
        for (i, &h) in self.height.iter().enumerate() {
            if h <= 0. {
                continue;
            }
            high = high.max(h);
            altitude += h as f64;
            let (x, z) = (i % W, i / W);
            let read = |dx, dz| {
                let x = x.wrapping_add_signed(dx);
                let z = z.wrapping_add_signed(dz);
                if x < W && z < N / W {
                    self.height[z * W + x]
                } else {
                    0.
                }
            };
            let [west, right, south, top] = [read(-1, 0), read(1, 0), read(0, -1), read(0, 1)];
            let gradient = p(right - west, top - south) * (0.5 / STEP);
            let rise = gradient.dot(east).clamp(-1., 1.);
            windward[0] += rise.max(0.) as f64;
            windward[1] += (-rise).max(0.) as f64;
            // Above-water drop across a two-metre edge. A high coast
            // need not contain a cliff, and an inland scarp can count.
            if h - west.min(right).min(south).min(top) >= 0.90 * STEP {
                cliffs += 1;
            }
            // Dry, broad ground, keeping shallow ledges and isolated
            // flat triangles out of the count. Probe a 24 m diameter.
            let mut low = h;
            let mut peak = h;
            for (dx, dz) in [
                (6, 0),
                (-6, 0),
                (0, 6),
                (0, -6),
                (4, 4),
                (-4, 4),
                (4, -4),
                (-4, -4),
            ] {
                let v = read(dx, dz);
                low = low.min(v);
                peak = peak.max(v);
            }
            if low > 0. && peak - low <= 2. && gradient.len() <= 0.10 {
                plains += 1;
            }
        }
        Terrain {
            setting: Setting {
                islets: satellites.clone().count().try_into().unwrap(),
                satellite: satellites.sum::<usize>() as f32 / n,
                cliffs: cliffs as f32 / n,
                plains: plains as f32 / n,
                relief_m: high,
                river: self.river as f32 / n,
            },
            mean_m: (altitude / f64::from(n)) as f32,
            windward: windward.map(|v| (v / f64::from(n)) as f32),
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq)]
pub(super) struct Terrain {
    pub setting: Setting,
    mean_m: f32,
    windward: [f32; 2],
}

/// Settlements have no planetary coordinate in the inlet map. Give the
/// island a stable location sampled uniformly by ocean area between 60°S
/// and 60°N. The island ID never directly selects an ecosystem or people.
pub(super) fn latitude(seed: u64) -> f32 {
    let bits = wire::stream(seed, u64::from_le_bytes(*b"latitude"));
    let area = (bits >> 40) as f32 / 16_777_216.;
    ((2. * area - 1.) * 60.0f32.to_radians().sin())
        .asin()
        .to_degrees()
}

pub(super) fn simulate(island: &Island, land: Terrain, latitude_deg: f32) -> Climate {
    let lat = latitude_deg.to_radians();
    // The same terrain meets easterly trade winds and temperate
    // westerlies. Blend circulation across the subtropical transition.
    let west = ((latitude_deg.abs() - 24.) / 14.).clamp(0., 1.);
    let upslope = land.windward[1] * (1. - west) + land.windward[0] * west;
    let uplift = 1. - (-10. * upslope).exp();
    let streams = 1. - (-40. * land.setting.river).exp();
    let storage = 0.55 * island.moisture + 0.25 * island.cover + 0.20 * streams;
    let mean_c = 27.5 - 31. * lat.sin().powi(2) - 0.0065 * land.mean_m;
    let months: [Season; 12] = std::array::from_fn(|i| {
        let phase = i as f32 / 12.;
        // Mid-month solar declination and sunset hour angle. Ocean heat
        // storage delays the air temperature maximum beyond the solstice.
        let declination = -23.44 * (TAU * (phase + 0.067)).cos();
        let sunset = (-lat.tan() * declination.to_radians().tan())
            .clamp(-1., 1.)
            .acos();
        let daylight_h = 24. * sunset / PI;
        let celsius = mean_c - 8. * lat.sin() * (TAU * (phase - 0.03)).cos();
        // A moving convergence belt and mid-latitude storm track lift
        // moist marine air. The coefficients are design estimates for
        // these small islands, not observed regional rainfall normals.
        let belt = |offset: f32, width: f32| (-(offset / width).powi(2)).exp();
        let tropical = belt(latitude_deg - 0.46 * declination, 14.);
        let fronts = belt((latitude_deg - 0.22 * declination).abs() - 50., 13.);
        let humidity = (0.46 + 0.50 * storage + 0.09 * tropical + 0.06 * fronts + 0.05 * uplift)
            .clamp(0., 0.98);
        let cloud =
            (0.12 + 0.40 * storage + 0.21 * uplift + 0.33 * tropical + 0.29 * fronts).clamp(0., 1.);
        let vapour = (0.035 * (celsius - 15.)).exp();
        let rain_mm = humidity * vapour * (50. + 66. * uplift + 120. * tropical + 105. * fronts);
        Season {
            celsius,
            rain_mm,
            daylight_h,
            humidity,
            cloud,
        }
    });
    let rain_mm = months.iter().map(|m| m.rain_mm).sum::<f32>();
    let dry_month_mm = months
        .iter()
        .map(|m| m.rain_mm)
        .fold(f32::INFINITY, f32::min);
    let coldest = months
        .iter()
        .map(|m| m.celsius)
        .fold(f32::INFINITY, f32::min);
    let daylight_h = months.iter().map(|m| m.daylight_h).fold(0., f32::max);
    let humidity = months.iter().map(|m| m.humidity).sum::<f32>() / 12.;
    let cloud = months.iter().map(|m| m.cloud).sum::<f32>() / 12.;
    // The weaker limit controls evergreen growth. At half strength the
    // coldest month reaches 18°C and even the driest receives 60 mm.
    let jungle = ((coldest - 12.) / 12.)
        .min(dry_month_mm / 120.)
        .min((humidity - 0.48) / 0.44)
        .clamp(0., 1.);
    Climate {
        latitude_deg,
        mean_c,
        rain_mm,
        dry_month_mm,
        humidity,
        daylight_h,
        cloud,
        jungle,
        months,
    }
}

#[cfg(test)]
mod tests {
    use super::super::Census;
    use super::*;
    use wire::{
        biome::{People, format},
        worlds,
    };

    #[test]
    fn connectivity_follows_mesh_edges_and_excludes_lone_rocks() {
        let mut land = Land::new();
        for (x, z) in [(1, 1), (2, 2), (2, 10), (1, 11)] {
            land.add(x, z, 1., false);
        }
        assert_eq!(land.components(), [2, 1, 1]);
        for x in 20..40 {
            for z in 20..40 {
                land.add(x, z, 3., x == 30);
            }
        }
        let mainland = land.measure(p(0., 1.)).setting;
        assert_eq!(mainland.islets, 0);
        assert!(mainland.cliffs > 0. && mainland.plains > 0.);
        for x in 60..68 {
            for z in 20..28 {
                land.add(x, z, 1., false);
            }
        }
        let group = land.measure(p(0., 1.)).setting;
        assert_eq!(group.islets, 1);
        assert_eq!(group.relief_m, mainland.relief_m);
        assert_eq!(group.satellite, 64. / 468.);
        assert_eq!(group.river, 20. / 468.);
    }

    #[test]
    fn move_the_same_woodland_between_latitudes() {
        let seed = u64::MAX;
        let soil = inlet::Soil {
            moisture: 0.6,
            fertility: 0.7,
            cover: 0.95,
            flood: 0.05,
        };
        let mut census = Census::default();
        census.add(soil);
        let record = census.encode(seed);
        let original = format::read(&record, &[seed]).unwrap()[0];
        let terrain = Terrain {
            mean_m: 12.,
            windward: [0.05, 0.04],
            setting: Setting {
                relief_m: 31.,
                river: 0.01,
                ..Default::default()
            },
        };
        let encode = |lat| {
            let mut bytes = record.clone();
            bytes.extend(format::CLIMATE);
            format::append(
                &mut bytes,
                seed,
                simulate(&original, terrain, lat),
                terrain.setting,
            );
            bytes
        };
        let move_to = |lat| format::read(&encode(lat), &[seed]).unwrap()[0];
        let hot = move_to(0.);
        let cold = move_to(55.);
        assert!(!original.jungle() && hot.jungle() && !cold.jungle());
        assert_eq!(hot.people(), People::Linden);
        assert_eq!(hot.people(), cold.people());
        assert_eq!(hot.shares, cold.shares);
        assert_eq!(hot.setting, cold.setting);
        assert!(hot.climate.rain_mm > cold.climate.rain_mm);
        assert_eq!(hot.climate.daylight_h, 12.);
        assert!(hot.jungle_suitability(soil) > 0.5);
        assert_eq!(
            hot.jungle_suitability(inlet::Soil { flood: 1., ..soil }),
            0.
        );
        assert_eq!(cold.jungle_suitability(soil), 0.);
        let c = cold.climate;
        assert!(c.season(0.).daylight_h < c.season(0.5).daylight_h);
        assert_eq!(c.season(1.), c.season(0.));
        assert_eq!(c.season(-0.25), c.season(0.75));
        let mut reencoded = record.clone();
        reencoded.extend(format::CLIMATE);
        format::append(&mut reencoded, seed, cold.climate, cold.setting);
        assert_eq!(reencoded, encode(55.));
        let mut bad = encode(55.);
        bad[record.len() + format::CLIMATE.len()] ^= 1;
        assert!(format::read(&bad, &[seed]).is_err());
        let mut bad = encode(55.);
        *bad.last_mut().unwrap() = 255;
        assert!(format::read(&bad, &[seed]).is_err());
        bad.pop();
        assert!(format::read(&bad, &[seed]).is_err());
    }

    #[test]
    fn planetary_coordinate_uses_the_full_id_within_the_existing_bank_budget() {
        for (a, b) in [(0, 32), (1, 33), (0, 1 << 63), (u64::MAX - 32, u64::MAX)] {
            assert_ne!(latitude(a), latitude(b));
            assert!(latitude(a).abs() <= 60.);
        }
        let mut row = Census {
            n: 1,
            area: [format::AREA, 0, 0],
            ..Default::default()
        }
        .encode(0);
        let legacy = format::read(&row, &[0]).unwrap()[0];
        format::append(&mut row, 0, legacy.climate, legacy.setting);
        assert!(40 + format::CLIMATE.len() + row.len() * worlds::format::MAX <= format::LIMIT);
    }
}
