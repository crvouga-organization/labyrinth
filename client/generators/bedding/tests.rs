use super::*;
use arches::{CLEAR, FLARE};
use lab_paint::Vec3;

#[test]
fn every_detail_keeps_the_road_open_and_the_end_stones_in_bearing() {
    let pack = bake();
    let raw = &pack[8..pack.len() - 32];
    let kit = arches::forms(raw).expect("all forms decoded");
    let mut near_max = 0;
    let mut far_max = 0;
    for [a, b] in &kit {
        near_max = near_max.max(a.indices.len() / 3);
        far_max = far_max.max(b.indices.len() / 3);
        for m in [a, b] {
            for face in m.indices.chunks_exact(3) {
                let point = |i: usize| Vec3::from(m.points[face[i] as usize]);
                let area = (point(1) - point(0)).cross(point(2) - point(0));
                assert!(
                    area.length_squared() > 1e-12
                        && area.dot(Vec3::from(m.normals[face[0] as usize])) > 0.
                );
            }
        }
    }
    let mut total = 0;
    let mut min = f32::MAX;
    let mut chosen = [0usize; arches::FORMS];
    for &seed in worlds::installed() {
        let sheet = read(raw, seed).unwrap();
        assert!(!sheet.arches.is_empty(), "no structural ribs at {seed}");
        let mut seen = std::collections::BTreeSet::new();
        for r in sheet.arches {
            let mut broken = r;
            broken.support[0] = broken.support[1];
            assert!(!broken.valid(seed));
            assert!(seen.insert(r.bay));
            for i in r.support {
                assert_eq!(sheet.courses[i as usize].growth, 0);
            }
            total += 1;
            chosen[r.model as usize] += 1;
            let mut girth = [0; 2];
            for m in &kit[r.model as usize] {
                for &[x, y, z] in &m.points {
                    let q = r.center + r.across() * (x * r.radius) - r.along() * (z * r.depth);
                    let height = r.spring + y * r.lift;
                    let free = height - region::height(seed, q.x, q.z);
                    assert!(free >= CLEAR - 0.001, "{seed}, {}: {free}", r.bay);
                    min = min.min(free);
                    if x.abs() >= 0.999 {
                        let side = usize::from(x > 0.);
                        let block = &valley::walls(seed)[r.support[side] as usize];
                        assert!(block.contains(q, 0.) && height <= block.top);
                        girth[side] += 1;
                    }
                }
                assert!(girth.into_iter().all(|n| n >= 4));
                girth = [0; 2];
            }
            for j in -5..=5 {
                let q = r.center
                    + r.across() * (r.radius * j as f32 / 5.)
                    + r.along() * (FLARE * r.depth);
                assert!(r.soffit(q) - region::height(seed, q.x, q.z) >= CLEAR);
            }
        }
    }
    eprintln!(
        "{total} ribs {chosen:?}, clearance ≥{min:.3} m, peak {near_max}/{far_max} triangles"
    );
}

#[test]
fn an_invalid_vault_or_directory_cannot_reach_the_renderer() {
    let mut inventory = archkit::inventory();
    inventory[0][1].0.points[0][1] = -1.;
    let mut data = vec![0; table()];
    bincode::serialize_into(&mut data, &inventory).unwrap();
    let end = data.len() as u32;
    data[..4].copy_from_slice(&end.to_le_bytes());
    assert!(arches::forms(&data).is_err());
    assert!(arches::forms(&data[..15]).is_err());
    assert!(arches::forms(&data[..3]).is_err());
}
