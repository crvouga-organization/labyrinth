use super::*;

#[test]
fn waterworks_rise_with_the_shelf_and_leave_the_village_in_place() {
    for (seed, bend) in [(0, -6.9), (1, 4.), (2, -4.), (3, 6.9)] {
        let layout = Layout {
            seed,
            bend,
            width: 8.,
            ..Layout::default()
        };
        let check = |name: &str, mesh: Paint| {
            let mut works = 0;
            let mut village = 0;
            for [x, y, z] in mesh.points {
                // Paint stores -Z after the survey conversion. The orchard
                // includes the mill race and village cypresses as well.
                let z = -z;
                let altitude = if z < -COUNTRY {
                    village += 1;
                    y - ground(x, z)
                } else {
                    works += 1;
                    y - height(z)
                };
                assert!(
                    (-1.0..18.).contains(&altitude),
                    "{name} seed {seed}, {altitude} m above its site at {x}, {z}"
                );
            }
            assert!(works > 0);
            village
        };
        check("trees", trees(&layout));
        check("cistern", undercroft::build(&layout));
        check("roots", thicket::build(&layout));
        check("swifts", entrance_swifts::build(&layout));
        check("garden", entrance_garden::build(&layout));
        assert!(check("orchard", orchard::landmarks(&layout)) > 0);
    }
}

#[test]
fn waterworks_meet_the_coarse_terrain_on_the_survey_grid() {
    let mesh = terrain(&Layout::default());
    for x in [-14., 14.] {
        for step in 16..=112 {
            let z = step as f32 * 0.5;
            assert!(mesh.points.contains(&[x, height(z), -z]), "rim {x}, {z}");
        }
    }
}

#[test]
fn both_lamps_sit_inside_the_glass() {
    let mesh = undercroft::build(&Layout {
        bend: 4.,
        ..Layout::default()
    });
    for sign in [-1., 1.] {
        let center = undercroft::lamp_center(sign);
        // The octagonal milk-glass profile has a 27 cm radius.
        for axis in [X, -X, Z, -Z] {
            let rim = center + axis * 0.27;
            let on_glass = |&[x, y, z]: &[f32; 3]| v(x, y, -z).distance(rim) < 1e-4;
            assert!(mesh.points.iter().any(on_glass), "lamp at {center:?}");
        }
    }
}
