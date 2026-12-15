use super::*;

fn specimen(key: u16, turn: u8) -> u64 {
    let form = Form::new(key);
    let crown = Crown {
        model: key,
        years: if form.mature { 72 } else { 12 },
        turn,
        buds: std::array::from_fn(|i| form.branches[(i + 8 - turn as usize) % 8]),
        sweep: form.sweep,
        water: 0.67,
        light: 0.72,
    };
    let [a, b, c, d, e] = crown.encode();
    u64::from_le_bytes([key as u8 + 1, 71, 0, a, b, c, d, e])
}

#[test]
fn shared_models_match_the_placed_tree_in_bevy_coordinates() {
    let base = v(82.5, 6.1, -213.4);
    let height = 11.83;
    for key in 0..Form::COUNT {
        for lod in [0, 1] {
            let source = model(Crown::page(specimen(key, 0)), key, lod);
            for turn in 0..8 {
                let seed = specimen(key, turn);
                let (group, yaw) = instance(seed);
                assert_eq!(group, key);
                let (s, c) = yaw.sin_cos();
                let mut b = Paint::default();
                tree(&mut b, seed, base, height, lod);
                assert_eq!(source.indices, b.indices);
                assert_eq!(source.colors, b.colors);
                assert_eq!(source.points.len(), b.points.len());
                for (&[x, y, z], &q) in source.points.iter().zip(&b.points) {
                    let scaled = v(c * x + s * z, y, -s * x + c * z) * height;
                    let expected = scaled + v(base.x, base.y, -base.z);
                    assert!(
                        expected.distance(Vec3::from(q)) < 0.001,
                        "model {key} turn {turn} LOD {lod} offset {expected:?} {q:?}"
                    );
                }
            }
        }
    }
}

#[test]
fn a_warmer_canopy_keeps_its_stems_and_swept_clearance() {
    use wire::{biome, inlet, worlds};
    let island = *worlds::installed()
        .iter()
        .map(|&seed| biome::island(seed))
        .filter(|island| island.jungle())
        .max_by(|a, b| a.climate.jungle.total_cmp(&b.climate.jungle))
        .expect("installed catalogue has no humid woodland");
    // Only change the regional growing climate. The same woodlot, root
    // moisture, years, load-bearing limbs, model, yaw and wind apply.
    let mut cool = island;
    cool.climate.jungle = 0.;
    let soil = inlet::Soil {
        moisture: 0.58,
        fertility: 0.94,
        flood: 0.02,
        cover: 0.97,
    };
    let growth = |i: &biome::Island| Rain::from_patch(i, i.jungle_suitability(soil));
    let mut with_climbers = 0;
    for key in 0..Form::COUNT {
        let seed = specimen(key, (key % 8) as u8);
        let form = Form::new(key);
        let q = wire::haven::site(Crown::page(seed)).forest;
        let base = v(q.x, region::height(Crown::page(seed), q.x, q.z), q.z);
        let h = [19., 4.7, 11.36][key as usize % 3];
        for (lod, cap) in [36, 280, 1_768, 6_500].into_iter().enumerate() {
            let draw = |island| {
                let mut b = Paint::default();
                placed(&mut b, seed, base, h, lod as u8, growth(island));
                b
            };
            let old = draw(&cool);
            let wet = draw(&island);
            let wood = |b: &Paint| {
                b.points
                    .iter()
                    .zip(&b.detail)
                    .filter_map(|(q, tag)| (tag[0] == 10.).then_some(*q))
                    .collect::<Vec<_>>()
            };
            assert!(!wood(&wet).is_empty());
            assert_eq!(wood(&wet), wood(&old));
            assert!(
                wet.indices.len() <= old.indices.len() && wet.indices.len() <= cap * 3,
                "form {key} LOD {lod} exceeds the foliage allocation"
            );
            assert!(wet.indices.iter().all(|&i| (i as usize) < wet.len()));
            assert!(wet.points.iter().flatten().all(|x| x.is_finite()));
            assert!(
                wet.normals
                    .iter()
                    .all(|n| (Vec3::from(*n).length_squared() - 1.).abs() < 0.01)
            );
            assert_eq!(wet.points.len(), wet.colors.len());
            let pad = form.species.clearance(h);
            for (&[x, _, z], color) in wet.points.iter().zip(&wet.colors) {
                if color[3] < 1. {
                    assert!(
                        (x - base.x).hypot(z + base.z) + wire::grove::SWAY <= pad,
                        "form {key} LOD {lod} crosses its reserved crown"
                    );
                }
            }
            let top = wet.points.iter().map(|q| q[1] - base.y).fold(0., f32::max);
            assert!(
                (0.96..1.21).contains(&(top / h)),
                "form {key} LOD {lod} grew to {top}"
            );
            if form.species == Species::Pine {
                assert_eq!(wet.points, old.points);
                assert_eq!(wet.colors, old.colors);
            } else {
                assert_ne!(wet.points, old.points);
                assert_ne!(wet.colors, old.colors);
            }
            if lod == 2 {
                let flexible = |b: &Paint| {
                    b.colors
                        .iter()
                        .filter(|c| (0. ..1.).contains(&c[3]))
                        .count()
                };
                with_climbers += usize::from(flexible(&wet) > flexible(&old));
            }
        }
    }
    assert!(with_climbers > 0);
}

#[test]
fn woodland_lod_budget_and_height() {
    let mut max_triangles = [0; 4];
    let mut max_vertices = [0; 4];
    let mut total = [0; 4];
    for key in 0..Form::COUNT {
        let seed = specimen(key, (key % 8) as u8);
        let p = match key % 3 {
            0 => wire::haven::site(Crown::page(seed)).forest,
            1 => p(32.01, -193.),
            _ => p(-64.04, -146.),
        };
        let base = v(p.x, region::height(Crown::page(seed), p.x, p.z), p.z);
        let height = [19., 4.7, 11.36][key as usize % 3];
        for (lod, cap) in [36, 280, 1_768, 6_500].into_iter().enumerate() {
            let mut b = Paint::default();
            tree(&mut b, seed, base, height, lod as u8);
            let count = b.indices.len() / 3;
            max_triangles[lod] = max_triangles[lod].max(count);
            max_vertices[lod] = max_vertices[lod].max(b.len());
            total[lod] += count;
            assert!(
                count <= cap,
                "model {key} level {lod} used {count} triangles"
            );
            assert_eq!(b.len(), b.normals.len());
            assert_eq!(b.len(), b.colors.len());
            assert!(b.indices.iter().all(|&i| (i as usize) < b.len()));
            assert!(b.colors.iter().any(|c| c[3] == 1.), "rigid trunk");
            assert!(
                b.colors.iter().any(|c| (-1.0..0.).contains(&c[3])),
                "canopy"
            );
            assert_eq!(b.colors.iter().any(|c| c[3] < -1.), lod >= 2, "fringe");
            let pad = Form::new(key).species.clearance(height);
            for (&[x, _, z], color) in b.points.iter().zip(&b.colors) {
                if color[3] < 0. {
                    let radius = (x - base.x).hypot(z + base.z);
                    assert!(
                        radius + wire::grove::SWAY <= pad,
                        "model {key} level {lod} reached {radius} m before wind, reserved {pad} m"
                    );
                }
            }
            assert!(b.points.iter().flatten().all(|f| f.is_finite()));
            assert!(
                b.normals
                    .iter()
                    .all(|n| (Vec3::from(*n).length_squared() - 1.).abs() < 0.01)
            );
            let top = b.points.iter().map(|q| q[1] - base.y).fold(0., f32::max);
            assert!(
                (0.96..1.21).contains(&(top / height)),
                "model {key} level {lod} grew to {top} m"
            );
        }
    }
    println!(
        "max triangles {max_triangles:?}, mean {:?}, max vertices {max_vertices:?}",
        total.map(|n| n as f32 / Form::COUNT as f32)
    );
}

#[test]
#[ignore = "all installed trees and walls, checking actual swept meshes"]
fn installed_canopies_keep_clear_of_stone_without_per_tree_repairs() {
    use wire::{grove, valley, worlds};
    let mut observed = 0;
    for &world in worlds::installed() {
        let walls = valley::walls(world);
        for x in grove::X {
            for z in grove::Z {
                for sample in region::trees(world, (x, z)) {
                    assert_eq!(Crown::page(sample.seed), world);
                    let (key, _) = instance(sample.seed);
                    let reach = Form::new(key).species.clearance(sample.height);
                    // Ignore remote walls. For every nearby cutting, compare
                    // the swept crown itself against the real wall footprint.
                    let mut near = walls
                        .iter()
                        .filter(|wall| wall.contains(sample.pos, reach + 2.))
                        .peekable();
                    if near.peek().is_none() {
                        continue;
                    }
                    let q = sample.pos;
                    let base = v(q.x, region::height(world, q.x, q.z), q.z);
                    let mut b = Paint::default();
                    tree(&mut b, sample.seed, base, sample.height, 2);
                    for wall in near {
                        for (&[a, y, c], color) in b.points.iter().zip(&b.colors) {
                            let margin = if color[3] < 0. { grove::SWAY } else { 0. };
                            assert!(
                                y > wall.top || !wall.contains(p(a, -c), margin),
                                "world {world} at {q:?} grows into stone"
                            );
                        }
                    }
                    observed += 1;
                }
            }
        }
    }
    assert!(observed > 0, "no canopies near any surveyed wall");
    eprintln!("{observed} wall-adjacent tree meshes checked");
}

#[test]
fn every_distant_crown_has_a_horizontal_silhouette_from_every_side() {
    // Compare the projection bounds independently of the view and shader.
    for key in 0..Form::COUNT {
        let world = Crown::page(specimen(key, 0));
        let far = model(world, key, 0);
        let middle = model(world, key, 1);
        for i in 0..12 {
            let axis = radial(i as f32 * TAU / 24.);
            let span = |b: &Paint| {
                b.points
                    .iter()
                    .zip(&b.colors)
                    .filter(|(_, c)| c[3] < 0.)
                    .map(|(q, _)| Vec3::from(*q).dot(axis))
                    .fold((f32::INFINITY, f32::NEG_INFINITY), |(lo, hi), d| {
                        (lo.min(d), hi.max(d))
                    })
            };
            let (a, z) = span(&far);
            let (c, d) = span(&middle);
            let ratio = (z - a) / (d - c);
            assert!(
                z - a > 0.21 && (0.64..1.12).contains(&ratio),
                "model {key} bearing {i}: far width {}, middle width {}, ratio {ratio}",
                z - a,
                d - c
            );
        }
    }
}
