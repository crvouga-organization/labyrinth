//! Fixed-stride, seed-tagged habitat records in survey metres.
pub const MAGIC: &[u8; 8] = b"MILLn003";
pub const LIMIT: usize = 1_700_000;
pub const BANK_SIDE: usize = 45;
pub const BANK_STEP: usize = 2;
pub const MASK_SIDE: usize = 129;
pub const MASK_STEP: usize = 4;
pub const MASK: usize = MASK_SIDE * MASK_SIDE;
pub const BANK: usize = BANK_SIDE * BANK_SIDE;
pub const ROW: usize = 8 + 40 + 2 * MASK + 3 * BANK;

pub fn header(n: usize) -> [u8; 8] {
    let [lo, hi] = u16::try_from(n)
        .expect("too many installed habitats")
        .to_le_bytes();
    [
        lo,
        hi,
        MASK_SIDE as u8,
        MASK_STEP as u8,
        BANK_SIDE as u8,
        BANK_STEP as u8,
        0,
        0,
    ]
}
