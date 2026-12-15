use super::*;

#[test]
fn walking_between_the_quay_and_the_high_ridge_preserves_the_entire_horizon() {
    for seed in [wire::worlds::id(0),wire::worlds::id(wire::worlds::COUNT-1)] {
        let boat = region::key(wire::harbor::seat(seed,0,0));
        let mut previous = None;
        for eye in [
            boat,
            region::key(wire::haven::site(seed).forest),
            (-1, 0),
            (9, -3),
        ] {
            let patches = layout(seed, eye);
            let mut ground = BTreeMap::new();
            for (&(origin, _), patch) in &patches {
                if matches!(patch, Patch::Ground) {
                    for key in sheet(origin) {
                        assert!(ground.insert(key, origin).is_none(), "overlap at {key:?}");
                    }
                }
            }
            for x in wire::grove::X {
                for z in wire::grove::Z {
                    let key = (x, z);
                    if offshore(key) {
                        assert!(!ground.contains_key(&key));
                        continue;
                    }
                    assert_eq!(ground[&key], sheet_origin(key));
                    let lod = level(key, eye);
                    if lod > 0 || !region::trees(seed, key).is_empty() {
                        assert!(matches!(patches[&(key,Layer::Plants)],Patch::Growth(n) if n==lod));
                    } else {
                        assert!(!patches.contains_key(&(key, Layer::Plants)));
                    }
                }
            }
            if let Some(first) = previous.replace(ground.clone()) {
                assert_eq!(first, ground);
            }
        }
    }
}

#[test]
fn only_empty_seafloor_is_skipped_on_every_page() {
    let x = wire::grove::X;
    let z = wire::grove::Z;
    let edges = x
        .clone()
        .flat_map(|i| [(i, z.start - 1), (i, z.end)])
        .chain(z.clone().flat_map(|j| [(x.start - 1, j), (x.end, j)]))
        .collect::<Vec<_>>();
    for &seed in wire::worlds::installed() {
        for &key in &edges {
            assert!(offshore(key));
            assert!(region::trees(seed, key).is_empty());
            assert!(
                submerged(seed, key, &heights(seed, key)),
                "exposed {seed} {key:?}"
            );
        }
    }
}

#[test]
fn indexed_ground_keeps_the_diagonal_and_matches_light_across_edges() {
    let mut seams = [BTreeMap::new(), BTreeMap::new()];
    for x in [0, 1] {
        let mut b = Paint::default();
        terrain_mesh(7, (x, -8), &mut b);
        let vertices = b
            .points
            .iter()
            .map(|&[x, _, z]| (x as i32, z as i32))
            .collect::<std::collections::BTreeSet<_>>();
        assert_eq!(vertices.len(), (CELLS + 1).pow(2));
        assert!(b.len() <= 3 * vertices.len());
        assert_eq!(b.indices.len(), CELLS * CELLS * 6);
        for tri in b.indices.chunks_exact(3) {
            let family = b.detail[tri[0] as usize][0].floor();
            assert!(
                tri.iter()
                    .all(|&k| b.detail[k as usize][0].floor() == family)
            );
            let point = |i: usize| Vec3::from(b.points[tri[i] as usize]);
            let (a, c, f) = (point(0), point(1), point(2));
            assert!((c - a).cross(f - a).y > 0.);
            let mid = (a + c + f) / 3.;
            assert!((region::height(7, mid.x, -mid.z) - mid.y).abs() < 0.0001);
        }
        for (i, &[px, y, z]) in b.points.iter().enumerate() {
            if px == region::SIZE {
                let data = (y, b.normals[i]);
                if let Some(previous) = seams[x as usize].insert(z as i32, data) {
                    assert_eq!(previous, data);
                }
            }
        }
    }
    assert_eq!(seams[0].len(), CELLS + 1);
    assert_eq!(seams[0], seams[1]);
}

#[test]
fn the_tide_covers_no_grass_roots_and_cuts_no_visible_ground() {
    let seed = 7;
    let mut roots = 0;
    let mut shore = 0;
    for x in -2..=1 {
        for z in -13..=-12 {
            let key = (x, z);
            let rows = heights(seed, key);
            let q = region::corner(key);
            let mut ground = Paint::default();
            terrain_mesh(seed, key, &mut ground);
            let mut expected = 0;
            for j in 0..CELLS {
                for i in 0..CELLS {
                    let center = p(q.x + (i as f32 + 0.5) * STEP, q.z + (j as f32 + 0.5) * STEP);
                    if region::detailed(seed,center.x, center.z) {
                        continue;
                    }
                    let h = [
                        rows[j][i],
                        rows[j][i + 1],
                        rows[j + 1][i],
                        rows[j + 1][i + 1],
                    ];
                    if h.iter().any(|&y| y >= SEA_FLOOR) || sea_depth(seed, center) <= 0. {
                        expected += 6;
                    }
                    if h.iter().any(|&y| y > harbor::SEA) && h.iter().any(|&y| y < harbor::SEA) {
                        shore += 1;
                    }
                }
            }
            assert_eq!(ground.indices.len(), expected);
            let mut plots = [(); 4].map(|_| Paint::default());
            sward(&mut plots, seed, key, 2, &rows);
            for grass in plots {
                for (pos, col) in grass.points.iter().zip(&grass.colors) {
                    if col[3] == 1. - ROOT_FLEX {
                        assert_eq!(
                            sea_depth(seed, p(pos[0], -pos[2])),
                            0.,
                            "submerged root {pos:?}"
                        );
                        roots += 1;
                    }
                }
            }
        }
    }
    assert!(shore > 0 && roots > 0);
}
