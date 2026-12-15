use super::super::paint::{Z, winch::DIAL};
use super::*;
use wire::valley::lock::{DEPTH, HEIGHT, LIFT, PRELOAD_KG, RATE, ROLL};

fn fitted(seed: u64, spur: bool) -> Tower {
    build(seed)
        .into_iter()
        .map(|(_, Part(t, _))| t)
        .find(|t| t.spur == spur)
        .unwrap()
}

#[test]
fn both_shutters_and_the_pressure_court_fit_the_draw_budget() {
    let mut most = 0;
    let mut bytes = 0;
    let mut worst = 0;
    for &seed in wire::worlds::installed() {
        let parts = build(seed);
        assert_eq!(parts.len(), 16);
        let mut triangles = 0;
        let mut size = 0;
        let mut families = [false; 14];
        for (paint, Part(t, piece)) in parts {
            assert!(!paint.points.is_empty());
            assert_eq!(paint.points.len(), paint.normals.len());
            assert_eq!(paint.points.len(), paint.colors.len());
            assert!(paint.detail.is_empty() || paint.detail.len() == paint.points.len());
            assert_eq!(paint.indices.len() % 3, 0);
            assert!(
                paint
                    .indices
                    .iter()
                    .all(|&i| (i as usize) < paint.points.len())
            );
            for d in &paint.detail {
                families[d[0].floor() as usize] = true;
            }
            for &[x, y, z] in &paint.points {
                assert!(v(x, y, z).is_finite());
                match piece {
                    Piece::Frame => {
                        let w = t.portal(site(seed)).half_width;
                        if (0.05..HEIGHT + LIFT).contains(&y) && z.abs() <= DEPTH * 0.5 {
                            assert!(
                                x.abs() >= w - 0.01,
                                "guide inside the shutter stroke at {x}, {y}, {z}"
                            );
                        }
                    }
                    Piece::Sled => {
                        assert!(x.abs().max(z.abs()) <= ROLL + 1e-5);
                        assert!((-1e-5..=2. * ROLL + 1e-5).contains(&y));
                    }
                    Piece::Shutter => {
                        let w = t.portal(site(seed)).half_width;
                        assert!(
                            x.abs() <= w - 0.01 + 1e-5 && (-1e-5..=HEIGHT + 1e-5).contains(&y),
                            "shutter outside guide at {x}, {y}, {z}"
                        );
                        // Only the high rope attachment projects beyond the grille.
                        if y < SHOE - 0.11 {
                            assert!(z.abs() <= DEPTH * 0.5 + 1e-5, "shutter at {x}, {y}, {z}");
                        }
                    }
                    _ => {}
                }
            }
            triangles += paint.indices.len() / 3;
            size += paint.points.len() * 48 + paint.indices.len() * 4;
        }
        assert!(families[0] && families[1] && families[4] && families[8]);
        if triangles > most {
            worst = seed;
            most = triangles;
        }
        bytes = bytes.max(size);
    }
    eprintln!("counterpoise maximum {most} triangles at page {worst}, {bytes} upload bytes");
    assert!(most <= 14_000 && bytes <= 2_000_000);
}

#[test]
fn independent_strokes_keep_both_taut_lines_seated() {
    let mut axes = [false; 2];
    for &seed in wire::worlds::installed() {
        let s = site(seed);
        for spur in [false, true] {
            let t = fitted(seed, spur);
            let p = t.portal(s);
            axes[(p.outward.x == 0.) as usize] = true;
            for fraction in [0., 0.13, 0.61, 1.] {
                let state = State {
                    lift: fraction * LIFT,
                    shortcut_lift: (1. - fraction) * LIFT,
                    ..Default::default()
                };
                let pose = |piece| Part(t, piece).pose(seed, &state);
                let lift = if spur {
                    state.shortcut_lift
                } else {
                    state.lift
                };
                let gate = pose(Piece::Shutter);
                let center = gate.translation;
                assert!(center.distance(v(p.center.x, p.base + lift, -p.center.z)) < 1e-4);
                assert!((gate.rotation * -Z).distance(v(p.outward.x, 0., -p.outward.z)) < 1e-4);
                let rope = |weight| pose(Piece::Rope(weight));
                let eye =
                    gate.transform_point(v(t.side * (p.half_width - R), SHOE, t.depth + 0.35));
                assert!(rope(false).transform_point(-Y).distance(eye) < 1e-4);
                assert!(
                    rope(true)
                        .transform_point(-Y)
                        .distance(pose(Piece::Weight).translation)
                        < 1e-4
                );
                let total = rope(true).scale.y + rope(false).scale.y;
                assert!((total - (2. * HEAD - HOOK - SHOE)).abs() < 1e-4);
            }
        }
    }
    assert!(axes.iter().all(|&a| a), "portal axes {axes:?}");
}

#[test]
fn standing_on_the_pan_keeps_the_gauge_and_passage_in_one_glance() {
    for &seed in wire::worlds::installed() {
        let s = site(seed);
        let tower = fitted(seed, false);
        let dial = Part(tower, Piece::Gauge);
        let q = dial.pose(seed, &State::default()).translation;
        let eye = v(s.plate.x, q.y, -s.plate.z);
        let door = v(s.gate.center.x, q.y, -s.gate.center.z);
        for edge in [q - DIAL * X, q + DIAL * X] {
            let gap = (door - eye).angle_between(edge - eye);
            assert!(
                gap < 37_f32.to_radians(),
                "gauge edge at {}° on page {seed}",
                gap.to_degrees()
            );
        }
        let mut last = -2.;
        for load in [
            0.,
            wire::valley::lock::MASS,
            PRELOAD_KG,
            PRELOAD_KG + RATE * LIFT,
        ] {
            let at = dial.pose(
                seed,
                &State {
                    load,
                    ..Default::default()
                },
            );
            assert_eq!(at.translation, q);
            let tip = at.rotation * Y;
            assert!(tip.x > last && tip.y > 0.);
            last = tip.x;
        }
    }
}
