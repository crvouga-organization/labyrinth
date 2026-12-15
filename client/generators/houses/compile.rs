//! One bank with offsets by construction family. Keep selection cheap and lazy.
fn main() -> std::io::Result<()> {
    let mut data = b"MILLh001".to_vec();
    for family in 0..houses::VARIANTS {
        let bytes = houses::bake(family);
        data.extend_from_slice(&(bytes.len() as u32).to_le_bytes());
        data.extend_from_slice(&bytes);
    }
    data.extend_from_slice(blake3::hash(&data).as_bytes());
    std::fs::write(
        std::env::args_os().nth(1).expect("expected output path"),
        data,
    )
}
