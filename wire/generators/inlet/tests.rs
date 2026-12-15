use super::*;

#[test]
fn compact() {
    assert!(PAGE * PAGES + 40 < 9_000_000);
}
