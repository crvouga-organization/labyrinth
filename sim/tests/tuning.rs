use sim::{Expedition, Rules};

#[test]
fn changing_sense_ranges_preserves_the_live_scene_but_resizing_a_collider_requires_a_new_one() {
    let mut game = Expedition::new(7);
    game.join(0);
    game.step([None; 4]);
    let view = bincode::serialize(game.view()).unwrap();
    let mut config = Rules::load();
    config.grazer.follows_fruit_m = 5.;
    assert!(game.tune(config));
    let stable = game.hash();
    config.scale.half_m += 0.1;
    assert!(!game.tune(config));
    assert_eq!(game.hash(), stable);
    assert_eq!(bincode::serialize(game.view()).unwrap(), view);
}
