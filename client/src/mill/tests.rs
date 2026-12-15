use super::*;

#[test]
fn selected_port_loads_only_local_foundations_and_finite_poses() {
    for &i in wire::port::current::installed() {
        let pieces = build(i);
        let triangles = pieces
            .iter()
            .map(|(m, _)| m.indices.len() / 3)
            .sum::<usize>();
        assert!(triangles <= 12_000);
        assert_eq!(pieces.len(), stock::STOCK + 1);
        let d = drive(i);
        let top = wire::port::wheel(i).top;
        let period = d.pitch() / d.radians_per_second.abs();
        for (mesh, part) in pieces {
            assert!(!mesh.points.is_empty());
            if let Some(part) = part {
                for j in 0..144 {
                    let transform = part.pose(j as f32 / 24. * period);
                    assert!(transform.translation.is_finite());
                    assert!(transform.rotation.is_normalized());
                    assert!(transform.scale.is_finite() && transform.scale.min_element() > 0.);
                    if matches!(part.motion, Motion::Shaft) {
                        assert_eq!(transform.translation, hub(d));
                    }
                }
            } else {
                for [x, y, z] in mesh.points {
                    assert!(y <= top);
                    assert!((x - d.center.x).abs() < 3.0);
                    assert!((-z - d.center.z).abs() < 2.21);
                }
            }
        }
    }
}
