use crate::{Food, Grazer, Rules, forage};
use wire::{forward, p};

const APPLE: &str = include_str!("pack.json");

fn apple() -> Food {
    Rules::read(&[("apple", APPLE)]).unwrap().food
}

#[test]
fn scent_reaches_ten_metres() {
    let grazer = Grazer {
        follows_fruit_m: 15.,
        flees_db: 50,
        ..Grazer::default()
    };
    let fruit = p(0., 0.);
    let home = p(-3., 0.);
    let stimulus = Some((fruit, apple().scent_m));
    let goal = |pos| forage(grazer, pos, home, stimulus, 0, false);
    assert_eq!(goal(p(6., 8.)), fruit);
    assert_eq!(goal(p(6., 8.01)), home);
}

#[test]
fn drop_projects_in_front_of_player() {
    let pos = p(2., 3.);
    let target = pos + forward(std::f32::consts::FRAC_PI_2) * apple().drop_m;
    assert!(target.dist(p(3.22, 3.)) < 0.00001);
}

#[test]
fn rejects_out_of_bounds_distances() {
    for (field, value) in [
        ("scent_m", 0.99),
        ("scent_m", 20.01),
        ("drop_m", 0.59),
        ("drop_m", 1.71),
    ] {
        let mut pack: serde_json::Value = serde_json::from_str(APPLE).unwrap();
        pack["gadget"][field] = value.into();
        assert!(
            Rules::read(&[("apple", &pack.to_string())]).is_err(),
            "accepted {field} = {value}"
        );
    }
}
