//! Shared offline RG8 filter. Uploaded directly by paint::tile.
pub fn mip_chain(magic: &[u8; 8], mut field: Vec<[u8; 2]>) -> Vec<u8> {
    let mut bytes = magic.to_vec();
    let mut side = 512;
    assert_eq!(field.len(), side * side);
    loop {
        bytes.extend_from_slice(field.as_flattened());
        if side == 1 {
            break;
        }
        let mut smaller = vec![[0; 2]; side * side / 4];
        for (i, pixel) in smaller.iter_mut().enumerate() {
            let k = i % (side / 2) * 2 + i / (side / 2) * 2 * side;
            *pixel = std::array::from_fn(|c| {
                let sum = [k, k + 1, k + side, k + side + 1]
                    .into_iter()
                    .map(|p| field[p][c] as u16)
                    .sum::<u16>();
                ((sum + 2) / 4) as u8
            });
        }
        field = smaller;
        side /= 2;
    }
    let sum = blake3::hash(&bytes);
    bytes.extend_from_slice(sum.as_bytes());
    bytes
}
