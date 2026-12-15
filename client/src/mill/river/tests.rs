use super::*;

#[test]
fn stopping_one_current_removes_its_riffle_and_leaves_the_other_reaches_alone() {
    let seed = wire::worlds::id(0);
    let mut moving = crate::hamlet::build(seed).unwrap();
    let mut still = crate::hamlet::build(seed).unwrap();
    let water = &mut still.water;
    let corner = water
        .indices
        .as_chunks::<3>()
        .0
        .iter()
        .filter_map(|t| Edge::read(water, t.map(|i| i as usize)))
        .find_map(|(edge, [_, _, c])| {
            let [depth, _, wake, _] = water.colors[c];
            (depth < 0.18 && wake == 0. && edge.current.len() > 0.08).then_some(c)
        })
        .unwrap();
    water.detail[corner] = [estuary::RIVER, 0.];
    riverbanks(seed, &mut moving);
    riverbanks(seed, &mut still);
    assert!(moving.soil.detail == still.soil.detail);
    assert!(moving.water.points == still.water.points);
    assert!(moving.water.indices == still.water.indices);
    assert!(moving.water.colors[corner][2] > 0.);
    assert_eq!(still.water.colors[corner][2], 0.);
    for (i, (a, b)) in moving
        .water
        .colors
        .iter()
        .zip(&still.water.colors)
        .enumerate()
    {
        if i == corner {
            assert_eq!(a[..2], b[..2]);
        } else {
            assert_eq!(a, b, "unexpected change downstream at vertex {i}");
        }
    }
}

fn check(seed: u64) {
    let mut district = crate::hamlet::build(seed).unwrap();
    let start = district.village.len();
    let old_faces = district.village.indices.len();
    let old = &district.water;
    let positions = old.points.clone();
    let velocity = old.detail.clone();
    let pigment = old.colors.clone();
    let topology = old.indices.clone();
    riverbanks(seed, &mut district);
    let water = district.water;
    assert!(water.points == positions);
    assert!(water.detail == velocity);
    assert!(water.indices == topology);
    let mut shaded = 0;
    for ([d, s, w, a], [depth, shade, wash, alpha]) in pigment.into_iter().zip(water.colors) {
        assert_eq!([d, a], [depth, alpha]);
        assert!((s..=1.).contains(&shade) && (w..=1.).contains(&wash));
        shaded += usize::from(s < shade);
    }
    assert!(shaded > 0);

    let mesh = district.village;
    let added = (mesh.indices.len() - old_faces) / 3;
    assert!(
        added <= 9_600 && mesh.indices.len() / 3 <= 24_000,
        "world {seed}, {added} extra triangles"
    );
    assert_eq!(mesh.len(), mesh.detail.len());
    assert_eq!(mesh.len(), mesh.colors.len());
    assert_eq!(mesh.len(), mesh.normals.len());
    assert!(
        mesh.indices[old_faces..]
            .iter()
            .all(|&i| (start..mesh.len()).contains(&(i as usize)))
    );
    let banks = Banks::new(seed);
    let mut rooted = [false; 2];
    for j in start..mesh.len() {
        let [x, y, z] = mesh.points[j];
        let q = p(x, -z);
        let flex = 1. - mesh.colors[j][3];
        let lift = y - region::height(seed, q.x, q.z);
        assert!(lift.is_finite() && mesh.normals[j].iter().all(|x| x.is_finite()));
        // wind.wgsl can displace a fully flexible vertex by 26.8 cm.
        assert!(
            !banks.occupied.iter().any(|b| b.contains(q, 0.27 * flex)),
            "world {seed} at {q:?}"
        );
        match mesh.detail[j][0].floor() as usize {
            0 if flex == 0. => {
                assert!(
                    (-0.05..0.).contains(&lift),
                    "world {seed} loose root at {q:?}"
                );
                rooted[0] = true;
            }
            0 => {
                assert!((0. ..=0.35).contains(&flex) && lift > 0.);
                for sway in [-0.068 * flex, 0.268 * flex] {
                    for dz in [-0.037 * flex, 0.037 * flex] {
                        let bed = region::height(seed, q.x + sway, q.z + dz);
                        assert!(
                            y - 1.48 * sway * sway > bed,
                            "world {seed} buried tip at {q:?}"
                        );
                    }
                }
            }
            1 => {
                assert!((-0.019..=0.111).contains(&lift) && flex == 0.);
                rooted[1] |= lift < 0.;
            }
            _ => panic!("unexpected bank material on world {seed}"),
        }
    }
    assert_eq!(rooted, [true; 2], "world {seed}");
}

#[test]
fn high_id_keeps_the_bed_clear_and_both_bank_materials_grounded() {
    check(*wire::worlds::installed().last().unwrap());
}

#[test]
#[ignore = "full installed estuary survey"]
fn every_installed_bank_fits_the_civic_mesh_and_clearances() {
    for &seed in wire::worlds::installed() {
        check(seed);
    }
}
