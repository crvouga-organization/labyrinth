use super::*;
use wire::{
    basin, harbor,
    haven::{self, FIELD_HALF},
    inlet, p,
    region::STEP,
};

#[test]
fn every_installed_site_has_dry_stands_a_whole_field_and_an_unbroken_bank() {
    let mut signatures = std::collections::BTreeSet::new();
    for &seed in worlds::installed() {
        let site = haven::site(seed);
        let village = inlet::site(seed);
        let zones = wire::region::strata::Formation::for_page(seed).zones;
        let signature =
            [site.pond, site.forest, site.plain, site.farm].map(|q| [q.x.to_bits(), q.z.to_bits()]);
        assert!(
            signatures.insert(signature),
            "repeated site plan at world {seed}"
        );
        assert_eq!(site.forest(site.forest), 1.);
        assert_eq!(site.plain(site.plain), 1.);
        assert_eq!(site.plain(site.forest) + site.forest(site.plain), 0.);
        for q in [site.forest, site.plain] {
            assert!(
                !survey::protected(zones, q),
                "habitat inside the works on {seed}"
            );
            let y = basin::height(seed, q.x, q.z).unwrap();
            assert!(site.ground(q, y) > harbor::SEA + 0.35);
            assert!(q.dist(site.pond) > site.radius + 4.);
            assert!(inlet::water(seed, q).is_none());
        }
        for q in [site.farm, site.pond, village.landing, village.exit] {
            assert_eq!(
                site.forest(q) + site.plain(q),
                0.,
                "overlap on {seed} at {q:?}"
            );
        }
        assert!(site.field(site.farm));
        assert!(!site.field(site.farm + p(0., FIELD_HALF.z + 0.5)));
        let x = (FIELD_HALF.x / STEP) as i32;
        let z = (FIELD_HALF.z / STEP) as i32;
        for i in -x..=x {
            for j in -z..=z {
                let q = site.farm + p(i as f32, j as f32) * STEP;
                assert!(
                    !survey::protected(zones, q),
                    "cropland inside the works on {seed}"
                );
                assert!(basin::height(seed, q.x, q.z).unwrap() > harbor::SEA + 0.5);
                assert!(inlet::water(seed, q).is_none() && site.wet(q) == 0.);
                let r = q - village.origin;
                assert!(r.x.abs() > inlet::HALF.x || r.z.abs() > inlet::HALF.z);
            }
        }
        let n = (format::BANK_SIDE / 2) as i32;
        for i in -n..=n {
            for j in -n..=n {
                let d = p(i as f32, j as f32) * STEP;
                let q = site.pond + d;
                let h = basin::height(seed, q.x, q.z).unwrap();
                let bed = site.ground(q, h);
                if survey::protected(zones, q) {
                    assert_eq!(bed, h, "pond altered masonry ground on {seed}");
                    assert_eq!(site.wet(q), 0.);
                }
                let depth = site.water_y - bed;
                if d.len() < site.radius - 4. {
                    assert!(depth > 0. && depth < 0.8);
                    assert_eq!(site.wet(q), 1.);
                } else if (site.radius + 4. ..=site.radius * 1.3).contains(&d.len()) {
                    assert!(depth < 0.);
                } else if d.len() >= pond::APRON {
                    assert_eq!(bed, h);
                    assert_eq!(site.wet(q), 0.);
                }
                for delta in [p(STEP, 0.), p(0., STEP)] {
                    let r = q + delta;
                    if let Some(v) = basin::height(seed, r.x, r.z) {
                        let rise = (bed - site.ground(r, v)).abs();
                        assert!(
                            rise <= (0.48 * STEP).max((h - v).abs() + 0.0011),
                            "steepened bank on {seed} at {q:?}"
                        );
                    }
                }
            }
        }
    }
}

#[test]
#[ignore = "regenerate all watershed pages and compare the installed release body"]
fn every_byte_of_the_installed_habitat_is_reproducible() {
    let expected = wire::content::read(
        "haven",
        include_bytes!("../../../content/current/haven.pack"),
        format::MAGIC,
        format::LIMIT,
    )
    .unwrap();
    let bytes = bake();
    let end = bytes.len() - 32;
    assert_eq!(&bytes[..8], format::MAGIC);
    assert_eq!(blake3::hash(&bytes[8..end]), blake3::hash(&expected));
    assert_eq!(&bytes[end..], blake3::hash(&bytes[..end]).as_bytes());
}
