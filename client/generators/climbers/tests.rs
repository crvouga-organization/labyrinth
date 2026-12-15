use super::*;
use lab_paint::Vec3;

#[test]
fn admitting_light_changes_flowering_and_drainage_changes_the_established_plant() {
    let damp = habitat(0.84, 0.18, 0.41);
    let exposed = habitat(0.84, 0.79, 0.41);
    let drained = habitat(0.10, 0.79, 0.41);
    assert_eq!([damp.0, exposed.0, drained.0], [0, 1, 2]);
    assert!(habitat(0.10, 0.18, 0.41).1 < damp.1);
    assert!(habitat(0.10, 0.79, 0.02).1 < drained.1);
}

#[test]
fn roots_hold_and_flutter_stays_in_the_supported_skin() {
    for i in 0..FORMS * KINDS {
        let model = shoot::model(i);
        let mut extent = Vec::new();
        for (m, cap) in model.iter().zip([NEAR, FAR]) {
            assert!(
                m.indices.len() <= cap * 3,
                "form {i}, {} triangles",
                m.indices.len() / 3
            );
            let mut low = Vec3::ZERO;
            let mut high = Vec3::ZERO;
            for (&point, color) in m.points.iter().zip(&m.colors) {
                let v = Vec3::from_array(point);
                low = low.min(v);
                high = high.max(v);
                let sway = (1. - color[3]) * 0.268;
                assert!(
                    sway <= GUST && -v.z + sway < 0.24,
                    "form {i} point {v} sway {sway}"
                );
                if v.y < 0. {
                    assert_eq!(color[3], 1.);
                }
            }
            assert!(
                low.y < 0. && high.y > 4. && high.y < 5.2,
                "form {i} {low} {high}"
            );
            for tri in m.indices.chunks_exact(3) {
                let [a, b, c] = [0, 1, 2].map(|k| Vec3::from_array(m.points[tri[k] as usize]));
                assert!(
                    (b - a).cross(c - a).length() > 1e-9,
                    "form {i} collapsed triangle"
                );
            }
            extent.push(high - low);
        }
        let delta = (extent[0] - extent[1]).abs();
        assert!(
            delta.x < 0.95 && delta.y < 0.48,
            "form {i}, LOD extents {extent:?}"
        );
    }
}

#[test]
fn installed_roots_match_survey_and_stay_out_of_mechanisms() {
    let bank = bake();
    let body = &bank[8..bank.len() - 32];
    let mut total = [0; KINDS];
    for &seed in worlds::installed() {
        let (models, roots) = read(body, seed).unwrap();
        let walls = valley::walls(seed);
        let mut kinds = [0; KINDS];
        for r in &roots {
            let support = &walls[r.wall as usize];
            let (at, normal) = r.frame(support);
            let foot = at + normal * 0.045;
            let shape = Form::measure(&models[r.model as usize]);
            let [spread, reach, _] = r.scale();
            let radius = spread * shape.radius;
            assert!(clear(seed, at, radius));
            assert!(r.grade + shape.height * reach <= support.top + 0.261);
            assert!(support.contains(at, 0.001));
            assert_eq!(region::height(seed, foot.x, foot.z), r.grade);
            assert!(inlet::water(seed, foot).is_none());
            kinds[r.model as usize / FORMS] += 1;
        }
        assert!(
            !roots.is_empty() && roots.len() < walls.len(),
            "seed {seed} growth {kinds:?}"
        );
        for (sum, n) in total.iter_mut().zip(kinds) {
            *sum += n;
        }
    }
    // A dry district can lack the flowering climber. Assess diversity
    // over the catalogue without requiring every plant on every island.
    assert!(total.iter().all(|&n| n > 0), "no viable habitat {total:?}");
    assert!(read(&body[..body.len() - 1], worlds::installed()[0]).is_err());
    let mut wrong = body.to_vec();
    let start = u32::from_le_bytes(wrong[..4].try_into().unwrap()) as usize;
    wrong[start] ^= 1;
    assert!(read(&wrong, worlds::installed()[0]).is_err());
}
