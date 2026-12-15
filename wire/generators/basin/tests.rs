use super::*;

#[test]
fn bank_keeps_exact_vertex_bits_and_blends_to_ordinary_country() {
    let bytes = bake(seeds(), |_, _| {});
    assert_eq!(bytes.len(), 10_116_584);
    assert_eq!(bytes, bake(seeds(), |_, _| {}));
    let (content, checksum) = bytes.split_at(bytes.len() - 32);
    assert_eq!(checksum, blake3::hash(content).as_bytes());
    assert!(content.starts_with(b"MILLb002"));
    let mut cursor = 8;
    for seed in seeds() {
        assert_eq!(&content[cursor..cursor + 8], &seed.to_le_bytes());
        cursor += 8;
        let mut bias = 0.;
        let mut runoff = 0;
        let mut wetter = 0;
        let mut drier = 0;
        for z in (-448..=96).step_by(2) {
            for x in (-192..=192).step_by(2) {
                let h = region::source_sample(seed, x as f32, z as f32);
                assert_eq!(&content[cursor..cursor + 4], &h.to_le_bytes());
                let climate = country::moisture(seed, x as f32, z as f32);
                let damp = content[cursor + 4];
                if x == 192 || x == -192 || z == -448 || z == 96 {
                    assert_eq!(damp, quantize(climate));
                }
                let delta = damp as f32 / 255. - climate;
                bias += delta;
                wetter += usize::from(delta > 0.04);
                drier += usize::from(delta < -0.04);
                runoff += usize::from(content[cursor + 5] >= 128);
                cursor += 6;
            }
        }
        let mean = bias / (WIDTH * ROWS) as f32;
        println!(
            "seed {seed}, mean moisture change {mean:.3}, wetter {wetter}, drier {drier}, channels {runoff}"
        );
        assert!(mean.abs() < 0.05 && wetter > 500 && drier > 500 && runoff > 100);
    }
    assert_eq!(cursor, content.len());
}
