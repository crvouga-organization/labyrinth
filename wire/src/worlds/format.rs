pub const MAGIC: &[u8; 8] = b"MILLW001";
pub const MAX: usize = 256;

pub fn encode(ids: &[u64]) -> Result<Vec<u8>, &'static str> {
    validate(ids)?;
    let mut bytes = MAGIC.to_vec();
    for seed in ids {
        bytes.extend(seed.to_le_bytes());
    }
    bytes.extend(blake3::hash(&bytes).as_bytes());
    Ok(bytes)
}

pub fn validate(ids: &[u64]) -> Result<(), &'static str> {
    if !(1..=MAX).contains(&ids.len()) {
        return Err("a release needs 1..=256 expedition IDs");
    }
    if ids.windows(2).any(|w| w[0] >= w[1]) {
        return Err("expedition IDs must be unique and in strictly increasing order");
    }
    Ok(())
}
