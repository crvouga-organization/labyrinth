pub const MAGIC: &[u8; 8] = b"MILLW001";
pub const MAX: usize = 256;

pub fn validate(ids: &[u64]) -> Result<(), &'static str> {
    if !(1..=MAX).contains(&ids.len()) {
        return Err("a release needs 1..=256 expedition IDs");
    }
    if ids.windows(2).any(|w| w[0] >= w[1]) {
        return Err("expedition IDs must be unique and in strictly increasing order");
    }
    Ok(())
}
