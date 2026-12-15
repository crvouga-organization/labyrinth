use super::*;

#[test]
fn land_and_trees_keep_their_full_range_from_both_cameras() {
    let boat = region::key(wire::harbor::seat(0, 0));
    for center in [boat, (0, -10), (1, -7), (-1, 0)] {
        for basin in [false, true] {
            let patches = layout(center, basin);
            let mut ground = BTreeMap::new();
            for (&((x, z), _), patch) in &patches {
                if let Patch::Ground(sheet) = patch {
                    for (i, &lod) in sheet.iter().enumerate() {
                        if lod >= 0 {
                            let key = (x + i as i32 % SIDE, z + i as i32 / SIDE);
                            assert!(ground.insert(key, lod).is_none(), "overlap at {key:?}");
                        }
                    }
                }
            }
            let radius: i32 = if basin { 33 } else { 14 };
            for i in -radius..=radius {
                for j in -radius..=radius {
                    let key = (center.0 + i, center.1 + j);
                    let lod = level(key, center);
                    if lod < 0 && !basin {
                        // A resident sheet may have a narrow apron past
                        // the radius. Only ground is padded, never trees.
                        assert!(!patches.contains_key(&(key, Layer::Plants)));
                        continue;
                    }
                    if region::corner(key).z + region::SIZE
                        <= region::MILL_START - 2. * region::SIZE
                    {
                        assert!(!ground.contains_key(&key));
                        continue;
                    }
                    let distant = i.abs().max(j.abs()) > 14;
                    assert_eq!(ground[&key], if distant { 3 } else { 0 });
                    if !distant && (lod > 0 || !region::trees(7, key).is_empty()) {
                        assert!(
                            matches!(patches[&(key, Layer::Plants)], Patch::Growth(n) if n == lod.max(0))
                        );
                    }
                }
            }
        }
    }
}

#[test]
fn only_empty_seafloor_is_skipped_on_every_page() {
    let z = region::key(p(0., region::MILL_START - 2. * region::SIZE)).1;
    for seed in 0..valley::PAGES as u64 {
        for i in -16..16 {
            let key = (i, z - 1);
            assert!(region::trees(seed, key).is_empty());
            assert!(
                submerged(key, &heights(seed, key)),
                "exposed {seed} {key:?}"
            );
        }
    }
}

#[test]
fn indexed_ground_keeps_the_diagonal_and_matches_light_across_edges() {
    let mut seam = BTreeMap::new();
    for x in [0, 1] {
        let mut b = Paint::default();
        terrain_mesh(7, (x, -8), 0, &mut b);
        assert_eq!(b.len(), (CELLS + 1).pow(2));
        assert_eq!(b.indices.len(), CELLS * CELLS * 6);
        for tri in b.indices.chunks_exact(3) {
            let point = |i: usize| Vec3::from(b.points[tri[i] as usize]);
            let (a, c, f) = (point(0), point(1), point(2));
            assert!((c - a).cross(f - a).y > 0.);
            let mid = (a + c + f) / 3.;
            assert!((region::height(7, mid.x, -mid.z) - mid.y).abs() < 0.0001);
        }
        for (i, &[px, y, z]) in b.points.iter().enumerate() {
            if px == region::SIZE {
                let data = (y, b.normals[i], b.colors[i]);
                if x == 0 {
                    seam.insert(z as i32, data);
                } else {
                    assert_eq!(seam.remove(&(z as i32)), Some(data));
                }
            }
        }
    }
    assert!(seam.is_empty());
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
            terrain_mesh(seed, key, 0, &mut ground);
            let mut expected = 0;
            for j in 0..CELLS {
                for i in 0..CELLS {
                    let center = p(q.x + (i as f32 + 0.5) * STEP, q.z + (j as f32 + 0.5) * STEP);
                    if region::detailed(center.x, center.z) {
                        continue;
                    }
                    let h = [
                        rows[j][i],
                        rows[j][i + 1],
                        rows[j + 1][i],
                        rows[j + 1][i + 1],
                    ];
                    if h.iter().any(|&y| y >= SEA_FLOOR)
                        || center.z + STEP * 0.5 > region::MILL_START
                    {
                        expected += 6;
                    }
                    if h.iter().any(|&y| y > harbor::SEA) && h.iter().any(|&y| y < harbor::SEA) {
                        shore += 1;
                    }
                }
            }
            assert_eq!(ground.indices.len(), expected);
            let [grass, _] = paint(seed, key, Patch::Growth(2));
            for (pos, col) in grass.points.iter().zip(&grass.colors) {
                if col[3] == 1. - ROOT_FLEX && harbor::water(p(pos[0], -pos[2])) {
                    assert!(pos[1] >= harbor::SEA, "submerged root {pos:?}");
                    roots += 1;
                }
            }
        }
    }
    assert!(shore > 0 && roots > 0);
}
