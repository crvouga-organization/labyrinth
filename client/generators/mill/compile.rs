//! Off-line millwright. Build the mechanical stock once, fit feet to
//! every channel and reject buried collars or floats that strike a bank.
mod frame;
mod rotor;
#[path = "format.rs"]
mod stock;
mod wash;
use lab_paint::{Dice, Paint, Vec3, X, Y, Z, tint, v};
use wire::{
    port::{
        self,
        current::{Drive, drive},
    },
    terrain::{format, town},
    worlds::installed,
};

const OAK: u32 = 0x995735;
const IRON: u32 = 0x253738;
const JADE: u32 = 0x32746b;
const GOLD: u32 = 0xf3c073;
const COPPER: u32 = 0xc97f4f;

fn insert(data: &mut Vec<u8>, i: usize, mesh: Paint) {
    let start = data.len() as u32;
    data[i * 4..i * 4 + 4].copy_from_slice(&start.to_le_bytes());
    for p in &mesh.points {
        assert!(p.iter().all(|x| x.is_finite()));
    }
    let record = (&mesh, &mesh.detail);
    bincode::serialize_into(&mut *data, &record).unwrap();
    let end = data.len() as u32;
    data[i * 4 + 4..i * 4 + 8].copy_from_slice(&end.to_le_bytes());
    let roundtrip = stock::mesh(data, i);
    assert_eq!(roundtrip.points, mesh.points);
    assert_eq!(roundtrip.detail, mesh.detail);
}

fn validate(seed: u64, d: Drive) {
    let shaft = port::shaft(seed);
    assert!(shaft.half.x > 0.);
    assert!((shaft.top - shaft.half.z - d.axle).abs() < 1e-4);
    assert!(
        d.radians_per_second.is_finite() && d.radians_per_second * d.flow.z > 0.,
        "stationary wheel on page {seed} in {:?} m/s",
        d.flow
    );
    let block = port::wheel(seed);
    assert!(d.axle + d.radius < block.top);
    assert!(d.half_span + 0.27 < block.half.x);
    assert!(d.radius < block.half.z);
    for i in -32..=32 {
        let a = std::f32::consts::FRAC_PI_2 * i as f32 / 32.;
        let bottom = d.axle - d.radius * a.cos();
        for j in -8..=8 {
            let q = d.center + wire::p(d.half_span * j as f32 / 8., d.radius * a.sin());
            let bed = town::height(seed, q);
            assert!(
                bottom > bed + 0.018,
                "page {seed} bed strikes paddle at {q:?}, bottom={bottom} bed={bed}"
            );
        }
    }
    for (sign, crossing) in [(-1., d.entry), (1., d.exit)] {
        let q = d.center + wire::p(0., sign * d.flow.z.signum() * d.radius * crossing.sin());
        let water = wire::inlet::water(seed, q).expect("contact at a wet point");
        let y = d.axle - d.radius * crossing.cos();
        assert!(
            (y - water).abs() < 0.002,
            "page {seed} disconnected water contact"
        );
    }
}

pub fn bake() -> Vec<u8> {
    let mut data = vec![0; stock::table()];
    let worlds = installed();
    let d = drive(worlds[0]);
    let shaft = port::shaft(worlds[0]);
    insert(&mut data, 0, rotor::wheel(d, shaft));
    insert(&mut data, 1, frame::bearings(d, shaft));
    for i in 0..4 {
        let side = if i % 2 == 0 { -1. } else { 1. };
        insert(&mut data, 2 + i, wash::wake(d, side));
    }
    for i in 0..stock::GROUPS {
        insert(&mut data, 6 + i, wash::drops(d, i));
    }
    let mut min_speed = f32::INFINITY;
    let mut max_speed = 0_f32;
    let mut peak = 0;
    for (i, &seed) in worlds.iter().enumerate() {
        let survey = drive(seed);
        validate(seed, survey);
        assert_eq!(survey.paddles, d.paddles);
        assert!((survey.half_span - d.half_span).abs() < 1e-4);
        assert!((survey.radius - d.radius).abs() < 1e-4);
        assert!((port::shaft(seed).half.x - shaft.half.x).abs() < 1e-4);
        min_speed = min_speed.min(survey.radians_per_second.abs());
        max_speed = max_speed.max(survey.radians_per_second.abs());
        let feet = frame::feet(seed, survey);
        let mut triangles = feet.indices.len() / 3;
        for j in 0..stock::STOCK {
            triangles += stock::mesh(&data, j).indices.len() / 3;
        }
        peak = peak.max(triangles);
        insert(&mut data, stock::STOCK + i, feet);
    }
    assert!(peak <= 12_000, "oversized mill on one page");
    let mut out = stock::MAGIC.to_vec();
    out.extend(data);
    out.extend(blake3::hash(&out).as_bytes());
    assert!(
        out.len() <= stock::LIMIT,
        "mill bank exceeds budget: {} bytes",
        out.len()
    );
    eprintln!(
        "mill: {} reaches, {min_speed:.3}..{max_speed:.3} rad/s, {peak} triangles max, {} bytes",
        worlds.len(),
        out.len()
    );
    out
}
