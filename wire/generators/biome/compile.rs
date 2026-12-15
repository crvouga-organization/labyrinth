//! Treat every dry vertex in the pre-human inlet at its true sampling
//! pitch. Salt, rock and aspect already affect the plant cover there.
use wire::biome::format::{self, AREA, ONE};
use wire::{harbor::SEA, inlet, p, worlds};

#[path = "almanac.rs"]
mod almanac;

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
struct Census {
    n: u64,
    area: [u64; 3],
    soil: [u64; 4],
}

impl Census {
    fn add(&mut self, soil: inlet::Soil) {
        // Restore the exact six-bit field values. Wet soil has to keep
        // water across two drying intervals, or flood from the catchment.
        // The remaining surface supports trees in proportion to cover.
        let raw = [soil.moisture, soil.fertility, soil.flood, soil.cover]
            .map(|s| (s * ONE as f32).round() as u64);
        let [water, _, flood, cover] = raw;
        let drained = (ONE * ONE - water * water) * (ONE - flood);
        let wood = drained * cover;
        let wet = AREA - drained * ONE;
        self.n += 1;
        for (total, k) in self.area.iter_mut().zip([wood, wet, AREA - wet - wood]) {
            *total += k;
        }
        for (total, k) in self.soil.iter_mut().zip(raw) {
            *total += k;
        }
    }

    fn encode(self, seed: u64) -> Vec<u8> {
        [seed, self.n]
            .into_iter()
            .chain(self.area)
            .chain(self.soil)
            .flat_map(u64::to_le_bytes)
            .collect()
    }
}

fn survey(seed: u64, moisture: impl Fn(f32) -> f32) -> (Census, almanac::Terrain) {
    let mut census = Census::default();
    let mut land = almanac::Land::new();
    use inlet::{EAST, NORTH, SOUTH, STEP, WEST};
    for z in 0..=((NORTH - SOUTH) / STEP) as usize {
        for x in 0..=((EAST - WEST) / STEP) as usize {
            let at = p(WEST + x as f32 * STEP, SOUTH + z as f32 * STEP);
            let height = inlet::height(seed, at).unwrap() - SEA;
            if height > 0. {
                land.add(x, z, height, inlet::water(seed, at).is_some());
                let mut ground = inlet::soil(seed, at);
                ground.moisture = moisture(ground.moisture);
                census.add(ground);
            }
        }
    }
    (census, land.measure(inlet::frame(seed).north))
}

pub fn bake() -> Vec<u8> {
    let mut out = format::MAGIC.to_vec();
    let mut extra = format::CLIMATE.to_vec();
    for &seed in worlds::installed() {
        let (census, land) = survey(seed, |v| v);
        let record = census.encode(seed);
        let survey = format::read(&record, &[seed]).unwrap()[0];
        let climate = almanac::simulate(&survey, land, almanac::latitude(seed));
        format::append(&mut extra, seed, climate, land.setting);
        out.extend(record);
    }
    out.extend(extra);
    let pages = format::read(&out[8..], worlds::installed()).expect("invalid biome survey");
    for (&seed, survey) in worlds::installed().iter().zip(pages) {
        let c = survey.climate;
        let s = survey.setting;
        let coldest = c
            .months
            .iter()
            .map(|m| m.celsius)
            .fold(f32::INFINITY, f32::min);
        println!(
            "{seed} {:?} {:?} {:.4} {:.4} {:.4} lat={:.2} mean_c={:.2} cold_c={coldest:.2} \
             rain_mm={:.1} dry_mm={:.1} humidity={:.4} light_h={:.2} cloud={:.4} \
             potential={:.4} jungle={} group={} islets={} satellite={:.4} cliffs={:.4} \
             plains={:.4} relief_m={:.2} river={:.4}",
            survey.biome,
            survey.people(),
            survey.shares[0],
            survey.shares[1],
            survey.shares[2],
            c.latitude_deg,
            c.mean_c,
            c.rain_mm,
            c.dry_month_mm,
            c.humidity,
            c.daylight_h,
            c.cloud,
            c.jungle,
            survey.jungle(),
            survey.island_group(),
            s.islets,
            s.satellite,
            s.cliffs,
            s.plains,
            s.relief_m,
            s.river
        );
    }
    out.extend(blake3::hash(&out).as_bytes());
    assert!(out.len() <= format::LIMIT);
    out
}

#[cfg(test)]
mod tests {
    use super::*;
    use wire::biome::Biome;

    #[test]
    fn the_same_island_retains_its_rock_while_the_root_zone_dries() {
        let mut changed = 0;
        let mut present = [false; 3];
        for &seed in worlds::installed() {
            let (current, land) = survey(seed, |v| v);
            let (dry, unchanged) = survey(seed, |m| m * 0.4);
            assert_eq!(land, unchanged);
            assert_eq!(current.n, dry.n);
            assert_eq!(current.soil[1..], dry.soil[1..]);
            assert!(dry.area[1] < current.area[1]);
            let resolve = |c: Census| format::read(&c.encode(seed), &[seed]).unwrap()[0];
            let a = resolve(current);
            let b = resolve(dry);
            let lat = almanac::latitude(seed);
            let weather = almanac::simulate(&a, land, lat);
            let drier = almanac::simulate(&b, unchanged, lat);
            assert!(drier.humidity < weather.humidity && drier.rain_mm < weather.rain_mm);
            assert_eq!(drier.daylight_h, weather.daylight_h);
            assert_eq!(
                (a.fertility, a.flood, a.cover),
                (b.fertility, b.flood, b.cover)
            );
            present[a.biome as usize] = true;
            if a.biome != b.biome {
                changed += 1;
                assert_ne!(a.people(), b.people());
                assert_ne!(a.palette(), b.palette());
            }
        }
        assert!(changed > 0 && present.iter().all(|v| *v));
    }

    #[test]
    fn exact_tie_has_no_seed_roll_and_cannot_relabel_a_page() {
        let c = Census {
            n: 3,
            area: [AREA; 3],
            ..Default::default()
        };
        let record = c.encode(u64::MAX);
        assert_eq!(
            format::read(&record, &[u64::MAX]).unwrap()[0].biome,
            Biome::Grove
        );
        assert!(format::read(&record, &[0]).is_err());
        let mut bad = record;
        bad[16] ^= 1;
        assert!(format::read(&bad, &[u64::MAX]).is_err());
    }
}
