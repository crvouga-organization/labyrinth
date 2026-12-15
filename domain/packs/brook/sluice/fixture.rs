use crate::Rules;

#[test]
fn supplied_weight_exceeds_the_balance_load() {
    let scale = Rules::read(&[("sluice", include_str!("pack.json"))])
        .unwrap()
        .scale;
    assert_eq!(scale.weight_kg, 58.);
    assert_eq!(scale.threshold_kg, 36.);
    assert_eq!(scale.half_m, 1.18);
    assert_eq!(scale.travel_ticks, 46);
    assert!(scale.weight_kg > scale.threshold_kg);
}
