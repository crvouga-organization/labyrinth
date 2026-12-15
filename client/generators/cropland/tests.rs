use super::*;

#[test]
fn damp_ground_sustains_growth_and_traffic_takes_it_out() {
    let dry = growth(0.1, 0.6, 0., 0.);
    let wet = growth(0.8, 0.6, 0., 0.);
    let turned = growth(0.8, 0.6, 0., 1.);
    let crossed = growth(0.8, 0.6, 0.7, 0.);
    assert!(dry.0 < wet.0 && dry.1 < wet.1);
    assert!(turned.0 < wet.0 && turned.1 < wet.1);
    assert!(crossed.0 < wet.0 && crossed.1 == 0.);
}

#[test]
fn every_root_uses_the_survey_and_the_cut_matches_the_sheaf() {
    let mut bytes = Vec::new();
    let kit = plants::kit();
    append(&mut bytes, &kit);
    let first_id = bytes.len();
    for &seed in worlds::installed() {
        let site = haven::site(seed);
        let groups = page(seed);
        let harvest = &groups[3];
        for (side, bed) in groups[..2].iter().enumerate() {
            assert!(
                bed.iter()
                    .all(|fit| usize::from(fit.at[0] > site.farm.x) == side)
            );
        }
        assert!(
            groups[2]
                .iter()
                .all(|fit| fit.model >= REED && fit.model != STUBBLE)
        );
        let (mut ears, mut greens, mut reeds) = (0, 0, 0);
        let mut stubble = Vec::new();
        for fit in groups[..3].iter().flatten() {
            let [x, y, z] = fit.at;
            let q = p(x, -z);
            if fit.model >= GLINT {
                assert!((y - site.water_y).abs() < 0.013);
                continue;
            }
            assert_eq!(root(seed, q), fit.at);
            if fit.model == STUBBLE {
                stubble.push((fit.at, fit.right));
            } else if fit.model >= REED {
                let depth = site.water_y - region::height(seed, x, -z);
                assert!((-0.281..0.151).contains(&depth));
                assert!(traffic(seed, q) <= 0.34);
                reeds += 1;
            } else {
                let across = (x - site.farm.x) * husbandry::site(seed).crop_side;
                assert!(
                    site.field(q) && (across > 0.68 || across < -husbandry::PASSING_WIDTH - 0.68)
                );
                assert!(traffic(seed, q) < 0.55);
                if fit.model < CABBAGE {
                    ears += 2;
                } else {
                    greens += 1;
                }
            }
        }
        assert!(
            ears > 0 && greens > 0 && reeds > 0,
            "missing plants on {seed}"
        );
        assert_eq!(harvest.len(), 18);
        assert!(
            stubble
                .into_iter()
                .eq(harvest.iter().map(|f| (f.at, f.right)))
        );
        println!("{seed} {ears} permanent ears, {greens} rosettes, {reeds} cattails");
        bytes.extend(seed.to_le_bytes());
        append(&mut bytes, groups.map(|plots| fit(&kit, plots)));
    }
    assert!(bytes.len() + 40 <= format::LIMIT);
    for &seed in worlds::installed() {
        let (fixed, sheaf) = format::read(&bytes, seed).unwrap();
        assert!(fixed.iter().map(|p| p.mesh.points.len()).sum::<usize>() <= format::STATIC);
        assert_eq!(sheaf.mesh.points.len(), 450);
        for patch in fixed.iter().chain([&sheaf]) {
            let width = patch.high[0] - patch.low[0];
            let depth = patch.high[2] - patch.low[2];
            assert!(width < 72. && depth < 72., "unbounded stand on {seed}");
            for (point, color) in patch.mesh.points.iter().zip(&patch.mesh.colors) {
                let f = 1. - color[3];
                let d = 0.268 * f;
                for (i, extent) in [d, 1.48 * d * d, 0.037 * f].into_iter().enumerate() {
                    assert!(point[i] - extent >= patch.low[i]);
                    let upper = if i == 1 { point[i] } else { point[i] + extent };
                    assert!(upper <= patch.high[i]);
                }
            }
        }
        // The working side must still be reachable after the exact upload transform.
        let farm = haven::site(seed).farm;
        assert!(
            sheaf.mesh.points.iter().any(|&[x, y, z]| {
                let dx = (x - farm.x) * husbandry::site(seed).crop_side;
                (0.24..0.48).contains(&dx)
                    && (-z - farm.z).abs() < 0.25
                    && y - region::height(seed, x, -z) > 1.12
            }),
            "unreachable stand on {seed}"
        );
    }
    let seed = worlds::installed()[0];
    assert!(format::read(&bytes[..bytes.len() - 1], seed).is_none());
    bytes[first_id] ^= 1;
    assert!(format::read(&bytes, seed).is_none());
}

#[test]
fn weather_weights_keep_rooted_plants_together_and_replay_is_exact() {
    for model in &plants::kit()[..STUBBLE as usize] {
        assert!(model.vertices.iter().any(|v| v.color[3] < 0.9));
        for v in &model.vertices {
            if v.point[1] == 0. {
                assert_eq!(v.color[3], 1.);
            }
        }
        let mut attached: Vec<_> = model.vertices.iter().map(|v| v.point[1] == 0.).collect();
        for tri in model.indices.chunks_exact(3) {
            if tri.iter().any(|&i| attached[i as usize]) {
                for &i in tri {
                    attached[i as usize] = true;
                }
            }
        }
        assert!(attached.into_iter().all(|x| x));
    }
    let seed = worlds::installed()[0];
    assert_eq!(
        bincode::serialize(&page(seed)).unwrap(),
        bincode::serialize(&page(seed)).unwrap()
    );
}
