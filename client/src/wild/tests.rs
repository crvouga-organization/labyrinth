use super::*;

#[test]
fn walking_between_the_quay_and_the_high_ridge_preserves_the_entire_horizon() {
    for seed in [
        wire::worlds::id(0),
        wire::worlds::id(wire::worlds::COUNT - 1),
    ] {
        let boat = region::key(wire::harbor::seat(seed, 0, 0));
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
    for seed in [
        wire::worlds::id(0),
        wire::worlds::id(wire::worlds::COUNT - 1),
    ] {
        check_plain(seed);
    }
}

#[test]
fn shared_paving_matches_traffic_on_both_sides_of_every_lock() {
    use wire::valley;
    for &seed in wire::worlds::installed() {
        let plate = valley::lock::site(seed).plate;
        let (x, z) = region::key(plate);
        let mut edges = BTreeMap::new();
        let mut mixed = false;
        let mut pad = false;
        let mut seam = false;
        for key in [(x, z), (x - 1, z), (x + 1, z), (x, z - 1), (x, z + 1)] {
            let Some(tile) = cover::lookup(seed, key) else {
                continue;
            };
            let mut b = Paint::default();
            terrain_mesh(seed, key, &mut b);
            let mut kinds = vec![0u8; b.len()];
            let mut triangles = b.indices.chunks_exact(6);
            for j in 0..CELLS {
                for i in 0..CELLS {
                    let Some(bed) = tile.bed(i, j) else { continue };
                    let cell = triangles.next().unwrap();
                    if bed == Bed::Rock {
                        continue;
                    }
                    for &k in cell {
                        let n = k as usize;
                        kinds[n] |= if bed == Bed::Grass { 1 } else { 2 };
                        mixed |= kinds[n] == 3;
                        assert_eq!(b.detail[n][0].floor(), 14.);
                    }
                }
            }
            assert!(triangles.next().is_none());
            for (k, &[wx, y, wz]) in b.points.iter().enumerate() {
                if kinds[k] == 0 {
                    continue;
                }
                let q = p(wx, -wz);
                let u = ((q.x - tile.corner.x) / STEP) as usize;
                let v = ((q.z - tile.corner.z) / STEP) as usize;
                let wear = if valley::works(seed, q) {
                    tile.vertex(u, v).wear
                } else {
                    0.
                };
                assert_eq!(b.colors[k][3], 1. + 0.75 * wear);
                if q.dist(plate) < 1.55 {
                    assert_eq!(wear, 1., "bare spring plate on {seed} at {q:?}");
                    pad = true;
                }
                if u == 0 || v == 0 || u == CELLS || v == CELLS {
                    let value = (y, b.colors[k], b.normals[k], b.detail[k]);
                    if let Some(other) = edges.insert((wx as i32, wz as i32), value) {
                        assert_eq!(value, other, "mismatched paving at {seed} {q:?}");
                        seam = true;
                    }
                }
            }
        }
        assert!(
            mixed && seam && pad,
            "missing contact observations on {seed}"
        );
    }
}

fn check_plain(seed: u64) {
    // Straddle the nearest survey seam to the plain on this island.
    let plain = wire::haven::site(seed).plain;
    let split = (plain.x / region::SIZE).round() as i32;
    let row = region::key(plain).1;
    let mut seams = [BTreeMap::new(), BTreeMap::new()];
    for (side, x) in [split - 1, split].into_iter().enumerate() {
        let mut b = Paint::default();
        terrain_mesh(seed, (x, row), &mut b);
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
            assert!((region::height(seed, mid.x, -mid.z) - mid.y).abs() < 0.0001);
        }
        for (i, &[px, y, z]) in b.points.iter().enumerate() {
            if px == split as f32 * region::SIZE {
                let data = (y, b.normals[i]);
                if let Some(previous) = seams[side].insert(z as i32, data) {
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
    for seed in [
        wire::worlds::id(0),
        wire::worlds::id(wire::worlds::COUNT - 1),
    ] {
        check_tide(seed);
    }
}

fn check_tide(seed: u64) {
    let (u, v) = region::key(wire::inlet::site(seed).origin);
    // Check at least one full coarse tile beyond the fine harbor survey.
    let half = wire::inlet::HALF;
    let reach = (half.x.max(half.z) / region::SIZE).ceil() as i32 + 1;
    let mut roots = 0;
    let mut town_roots = 0;
    let mut shore = 0;
    for x in u - reach..=u + reach {
        for z in v - reach..=v + reach {
            let key = (x, z);
            if offshore(key) {
                continue;
            }
            let rows = heights(seed, key);
            let q = region::corner(key);
            let mut ground = Paint::default();
            terrain_mesh(seed, key, &mut ground);
            let mut expected = 0;
            for j in 0..CELLS {
                for i in 0..CELLS {
                    let center = p(q.x + (i as f32 + 0.5) * STEP, q.z + (j as f32 + 0.5) * STEP);
                    if region::detailed(seed, center.x, center.z) {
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
                        let q = p(pos[0], -pos[2]);
                        assert_eq!(sea_depth(seed, q), 0., "submerged root {pos:?}");
                        if wire::terrain::town::inside(seed, q) {
                            let y = wire::terrain::town::height(seed, q);
                            assert!(
                                (y - pos[1] - ROOT_DEPTH).abs() < 0.0001,
                                "root missed the fine mesh at {seed} {q:?}"
                            );
                            town_roots += 1;
                        }
                        roots += 1;
                    }
                }
            }
        }
    }
    assert!(shore > 0 && roots > 0, "missing beach or grass at {seed}");
    assert!(town_roots > 0, "no meadow inside the port on {seed}");
}
