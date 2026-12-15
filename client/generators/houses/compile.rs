//! Explicit content compiler entry. No generation in ordinary client builds.
fn main() -> std::io::Result<()> {
    std::fs::write(
        std::env::args_os().nth(1).expect("expected output path"),
        houses::bake(houses::RELEASE),
    )
}

#[test]
fn release_is_bounded_and_framed() {
    use houses::kit::*;
    let data = houses::bake(houses::RELEASE);
    assert!(data.len() <= BYTE_LIMIT);
    assert!(data.starts_with(MAGIC));
    let n = data.len() - 32;
    assert_eq!(&data[n..], blake3::hash(&data[..n]).as_bytes());
    let mut body = &data[8..n];
    for _ in 0..TRADES.len() * STYLES * 2 {
        let (size, tail) = body.split_first_chunk::<4>().unwrap();
        let size = u32::from_le_bytes(*size) as usize;
        assert!(size > 0);
        body = &tail[size..];
    }
    assert!(body.is_empty());
}
