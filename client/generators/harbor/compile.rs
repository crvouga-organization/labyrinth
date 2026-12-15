//! The Tideglass, its negative in the bow, and the light station all share
//! a brass six-lobed shell. Metres, local +Z points towards the pier.
use lab_paint::*;
use std::f32::consts::{PI, TAU};
use wire::harbor::*;

mod boat;
mod coast;
mod sea;
use lab_paint::tide;
mod tideglass;
const PITCH: u32 = 0x192e3b;
const BOTTLE: u32 = 0x11565c;
const BRONZE: u32 = 0xad5b2f;
const IVORY: u32 = 0xfbe3ba;
const LINE: u32 = 0xae8153;
const RED: u32 = 0xae3925;

fn radial(angle: f32) -> Vec3 {
    v(angle.cos(), 0., angle.sin())
}
fn ring(b: &mut Paint, q: Vec3, u: Vec3, w: Vec3, r: f32, thick: f32, n: usize, c: u32) {
    let pt = |i: usize| {
        let a = i as f32 * TAU / n as f32;
        q + (u * a.cos() + w * a.sin()) * r
    };
    for i in 0..n {
        b.beam(pt(i), pt(i + 1), thick, c);
    }
}
fn line(b: &mut Paint, from: Vec3, to: Vec3, droop: f32, w: f32, c: u32) {
    let mut a = from;
    for i in 1..=10 {
        let t = i as f32 / 10.;
        let z = from.lerp(to, t) - Y * (4. * t * (1. - t) * droop);
        b.beam(a, z, w, c);
        a = z;
    }
}

fn sculptures(seed: u64) -> [Paint; 6] {
    let mut d = Dice(seed);
    let mut quay = Paint::default();
    coast::quay(&mut quay, &mut d);
    let mut craft = Paint::default();
    boat::cutter(&mut craft, &mut d);
    let mut lamp = Paint::default();
    let mut glass = Paint::default();
    coast::tower(&mut lamp, &mut glass);
    let mut reliquary = Paint::default();
    tideglass::carve(&mut reliquary);
    let mut fasten = Paint::default();
    tideglass::clasps(&mut fasten);
    [quay, craft, lamp, reliquary, fasten, glass]
}
fn check(parts: &[Paint; 6]) {
    let mut total = 0;
    for (i, b) in parts.iter().enumerate() {
        let n = b.indices.len() / 3;
        assert!(n > 20 && b.indices.iter().all(|&ix| (ix as usize) < b.len()));
        assert!(
            b.normals
                .iter()
                .all(|&a| (Vec3::from(a).length() - 1.).abs() < 0.001)
        );
        assert!(
            b.points
                .iter()
                .flatten()
                .all(|v| v.is_finite() && v.abs() < 500.)
        );
        if i == 3 {
            assert!(b.points.iter().all(|&[x, y, z]| x.hypot(z) <= RADIUS + 0.01
                && (-0.001..=2. * HALF_HEIGHT + 0.001).contains(&y)));
            assert!(b.points.iter().any(|q| q[1] > 0.64));
        }
        if i == 5 {
            assert_eq!(n, 4 * tide::MULLIONS);
            assert!(
                b.points
                    .iter()
                    .all(|&[x, y, z]| (x.hypot(z) - tide::LENS_RADIUS).abs() < 0.0001
                        && ((y - LIGHT).abs() - tide::LENS_HALF).abs() < 0.0001)
            );
        }
        total += n;
    }
    assert!(total < 36000, "{total} triangles exceed harbor budget");
    println!("island harbor: {total} triangles");
}
pub fn build() {
    let mut args = std::env::args().skip(1);
    let out = args.next().unwrap();
    let seed = args.next().unwrap().parse().unwrap();
    std::fs::write(out, bake(seed)).unwrap();
}

/// The recipe seed shapes the fittings. Sea surveys use the active world IDs.
pub fn bake(seed: u64) -> Vec<u8> {
    let parts = sculptures(seed);
    check(&parts);
    let mut buf = tide::MAGIC.to_vec();
    bincode::serialize_into(&mut buf, &parts).unwrap();
    for part in &parts {
        bincode::serialize_into(&mut buf, &part.detail).unwrap();
    }
    let start = buf.len();
    let mut survey = Vec::new();
    for &page in wire::worlds::installed() {
        let water = sea::survey(page);
        let data = bincode::serialize(&water).unwrap();
        buf.extend((data.len() as u32).to_le_bytes());
        buf.extend(data);
        survey.push((
            water.index_buffer().unwrap().len() / 3,
            page,
            water.vertices.len(),
        ));
    }
    survey.sort();
    let page = tide::select(&buf[start..], wire::worlds::id(0)).expect("harbor directory");
    let water: tide::Tide = bincode::deserialize(page).unwrap();
    assert!(water.paint().unwrap().points.iter().all(|p| p[1] == SEA));
    println!(
        "sea min / median / max (triangles, page, vertices): {:?} {:?} {:?}",
        survey[0],
        survey[survey.len() / 2],
        survey.last().unwrap()
    );
    buf.extend(blake3::hash(&buf).as_bytes());
    assert!(
        buf.len() <= tide::LIMIT,
        "harbor bank is {} bytes",
        buf.len()
    );
    buf
}
#[test]
fn cut_and_weather_preserve_contacts() {
    for s in [0, 1927, 95379] {
        check(&sculptures(s));
    }
}
