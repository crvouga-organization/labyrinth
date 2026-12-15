#[test]
fn clay_scale() {
    let rules = crate::Rules::read(&[("clay", include_str!("pack.json"))]).unwrap();
    assert!((rules.pot - 0.32).abs() < 0.001);
}
