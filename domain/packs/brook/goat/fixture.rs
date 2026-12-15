use crate::{Grazer, Rules, forage};
use wire::p;

fn goat() -> Grazer {
    Rules::read(&[("goat", include_str!("pack.json"))])
        .unwrap()
        .grazer
}

#[test]
fn grazer_settings() {
    let g = goat();
    assert_eq!(g.mass_kg, 44.);
    assert_eq!(g.follows_fruit_m, 11.);
    assert_eq!(g.speed_mps, 1.7);
    assert_eq!(g.flees_db, 65);
}

#[test]
fn follows_fruit_within_both_sense_and_scent_range() {
    let g = goat();
    let pos = p(0., 0.);
    let home = p(-2., 0.);
    let fruit = p(11., 0.);
    let goal = |q, scent| forage(g, pos, home, Some((q, scent)), 0, false);
    assert_eq!(goal(fruit, 12.), fruit);
    assert_eq!(goal(p(11.1, 0.), 12.), home);
    assert_eq!(goal(fruit, 10.), home);
}

#[test]
fn loud_noise_or_evening_overrides_nearby_fruit() {
    let g = goat();
    let pos = p(0., 0.);
    let home = p(-2., 0.);
    let fruit = p(1., 0.);
    let goal = |noise, evening| forage(g, pos, home, Some((fruit, 3.)), noise, evening);
    assert_eq!(goal(64, false), fruit);
    assert_eq!(goal(65, false), home);
    assert_eq!(goal(0, true), home);
}
