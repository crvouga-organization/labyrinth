//! A tide mark on fractured slates. The same measurements decide which
//! ledges carry soil, expose pale beds, or are scoured by the sea.
use lab_paint::tint;
use wire::{basin, harbor::SEA, region};

fn mix(a: u32, b: u32, t: f32) -> u32 {
    let t = t.clamp(0., 1.);
    let ch = |i: u32| {
        let read = |c: u32| ((c >> i) & 255) as f32;
        (read(a) + (read(b) - read(a)) * t).round() as u32
    };
    ch(16) << 16 | ch(8) << 8 | ch(0)
}

pub fn tone(seed: u64, x: f32, z: f32) -> u32 {
    let h = |x: f32, z: f32| region::height(seed, x, z);
    let height = h(x, z);
    let crest = height - SEA;
    let dx = h(x + 0.72, z) - h(x - 0.72, z);
    let dz = h(x, z + 0.72) - h(x, z - 0.72);
    let grade = dx.hypot(dz) / 1.44;
    let stratum = (height + 0.4 * x + 0.18 * z + 0.28 * (x * 0.7).cos()) / 2.6;
    let bed = (stratum.floor() * 18.47).cos();
    let fold = (0.28 * z + 0.94 * x).sin() * (z * 1.35 - x * 0.72).sin();
    let grain = ((z * 1.92 - x * 3.4).sin() * 73.25).fract();
    let exposure = grade + 0.28 * fold + 0.14 * grain;
    let moss = mix(0x354532, 0x899347, 0.52 + 0.34 * fold + 0.26 * grain);
    let rock = mix(
        0x3b464d,
        0xa39079,
        0.53 + 0.25 * bed + 0.18 * fold + 0.09 * grain,
    );
    let seam = (stratum.rem_euclid(1.) - 0.07).abs();
    let stone = tint(rock, 0.6 + 0.4 * (seam * 4.).min(1.));
    let face = mix(moss, stone, (exposure - 0.42) * 2.2);
    let shingle = mix(
        0x526269,
        0xc4aa7d,
        0.66 * crest + 0.21 * fold + 0.18 * grain,
    );
    let beach = mix(shingle, stone, grade - 0.1);
    let c = mix(beach, face, crest - 1.2 + 0.32 * fold);

    tint(c, 0.7 + 0.3 * (crest + 0.2).clamp(0., 1.))
}

/// Only keep the wet slates and exposed shingle. Meadow owns the soil above.
pub fn shingle(seed: u64) -> Vec<(u32, u32)> {
    let mut points = Vec::new();
    for j in 0..basin::ROWS {
        let z = basin::SOUTH + j as f32 * region::STEP;
        for i in 0..basin::WIDTH {
            let x = basin::WEST + i as f32 * region::STEP;
            let elevation = region::sample(seed, x, z) - SEA;
            if (-0.8..=2.1).contains(&elevation) {
                points.push(((j * basin::WIDTH + i) as u32, tone(seed, x, z)));
            }
        }
    }
    points
}
