use super::*;

#[test]
fn waterworks_rise_with_the_shelf_and_the_actual_town_has_a_river() {
    for (slot, bend) in [-6.9, 4., -4., 6.9].into_iter().enumerate() {
        let seed = wire::worlds::id(slot % wire::worlds::COUNT);
        let layout = Layout {
            seed,
            bend,
            width: 8.,
            ..Layout::default()
        };
        let check = |name: &str, mesh: Paint| {
            let mut works = 0;
            for [x, y, z] in mesh.points {
                let z = -z;
                let altitude = y - height(seed, z);
                works += 1;
                assert!(
                    (-1.0..18.).contains(&altitude),
                    "{name} seed {seed}, {altitude} m above its site at {x}, {z}"
                );
            }
            assert!(works > 0);
        };
        check("trees", trees(&layout));
        check("cistern", undercroft::build(&layout));
        check("roots", thicket::build(&layout));
        check("swifts", entrance_swifts::build(&layout));
        check("garden", entrance_garden::build(&layout));
        check("orchard", orchard::landmarks(&layout));
        let district = hamlet::build(seed).unwrap();
        let site = wire::inlet::site(seed);
        assert!(
            district
                .water
                .points
                .iter()
                .any(|&[x, _, z]| site.wheel.dist(p(x, -z)) < 0.5)
        );
        assert_eq!(district.soil.points.len(), wire::terrain::format::CELLS);
    }
}

#[test]
fn waterworks_meet_the_coarse_terrain_on_the_survey_grid() {
    let seed = wire::worlds::id(wire::worlds::COUNT - 1);
    let mesh = terrain(&Layout {
        seed,
        ..Layout::default()
    });
    for x in [-14., 14.] {
        for step in 16..=112 {
            let z = step as f32 * 0.5;
            assert!(
                mesh.points.contains(&[x, height(seed, z), -z]),
                "rim {x}, {z}"
            );
        }
    }
}

#[test]
fn every_light_survey_and_cistern_use_the_walkable_floor() {
    let mut first = None;
    for &seed in wire::worlds::installed() {
        let sill = wire::region::height(seed, 0., wire::RAMP_START);
        assert!((daylight::origin(seed).w - sill).abs() < 1e-4);
        for side in [-1., 1.] {
            let lamp = undercroft::lamp_center(seed, side);
            let gap = lamp.y - wire::region::height(seed, lamp.x, lamp.z);
            assert!((2.4..2.7).contains(&gap), "lamp clearance {gap} on {seed}");
            assert!((gap - *first.get_or_insert(gap)).abs() < 1e-4);
        }
    }
}

#[test]
fn both_lamps_sit_inside_the_glass() {
    let seed = wire::worlds::id(0);
    let mesh = undercroft::build(&Layout {
        seed,
        bend: 4.,
        ..Layout::default()
    });
    for sign in [-1., 1.] {
        let center = undercroft::lamp_center(seed, sign);
        // The octagonal milk-glass profile has a 27 cm radius.
        for axis in [X, -X, Z, -Z] {
            let rim = center + axis * 0.27;
            let on_glass = |&[x, y, z]: &[f32; 3]| v(x, y, -z).distance(rim) < 1e-4;
            assert!(mesh.points.iter().any(on_glass), "lamp at {center:?}");
        }
    }
}
