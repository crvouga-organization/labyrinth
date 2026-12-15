//! Compile ground colour, flow geometry and civic structures in one frame.
//! This code is linked only by the offline workshop.
use lab_paint::estuary as format;
#[path = "../meadow/littoral.rs"]
mod littoral;
use lab_paint::house as reader;
mod river;
#[path = "../houses/survey.rs"]
mod survey;
mod village;

use format::{Page, Vertex};
use lab_paint::{Paint, tint};
use wire::{
    P,
    harbor::SEA,
    inlet, p, region,
    terrain::{
        format::{CELLS, Grid, ROWS, WIDTH},
        town,
    },
    tracks, worlds,
};

fn short(x: f32) -> i16 {
    assert!(
        x.is_finite() && x.round().abs() <= i16::MAX as f32,
        "survey overflow: {x}"
    );
    x.round() as i16
}

fn byte(x: f32) -> u8 {
    (255. * x.clamp(0., 1.)).round() as u8
}

fn pigment(x: f32) -> u8 {
    assert!(x.is_finite() && (0. ..=1.33).contains(&x));
    (220. * x.sqrt()).round() as u8
}

fn blend(a: u32, b: u32, w: f32) -> u32 {
    let ch = |i| {
        let r = |c: u32| ((c >> i) & 255u32) as f32;
        (r(a) + (r(b) - r(a)) * w.clamp(0., 1.)).round() as u32
    };
    ch(16) << 16 | ch(8) << 8 | ch(0)
}

fn earth(seed: u64, q: P) -> [u8; 7] {
    let height = |a: P| region::height(seed, a.x, a.z);
    let y = height(q);
    let sx = height(q - p(0.5, 0.)) - height(q + p(0.5, 0.));
    let sz = height(q + p(0., 0.5)) - height(q - p(0., 0.5));
    let slope = sx.hypot(sz);
    let soil = inlet::soil(seed, q);
    let wet_height = inlet::stage(seed, q).unwrap_or(SEA).max(SEA);
    let above = y - wet_height;
    let tide = (1. - above * 1.55).clamp(0., 1.);
    let grade = (1. - slope * 1.44).clamp(0., 1.);
    let traffic = town::wear(seed, q).max(tracks::wear(seed, q));
    let bridge = town::bridge(seed);
    let shadow = town::plots(seed)
        .iter()
        .map(|lot| {
            let edge = q - lot.center;
            let outside = (edge.x.abs() - lot.half.x)
                .max(0.)
                .hypot((edge.z.abs() - lot.half.z).max(0.));
            (1. - outside / 1.21).max(0.).powi(2)
        })
        .fold(0., f32::max);
    let shade = shadow.max(if bridge.contains(q, 0.13) { 0.89 } else { 0. });
    let wet = (0.46 * soil.moisture + 0.19 * soil.flood + 0.86 * tide - 0.23 * slope).clamp(0., 1.);
    let foot = (traffic * 1.42).min(1.);
    let churn = foot * (1. - foot) * 3.;
    let fleck = (q.x * 2.219 + q.z * 0.334).sin() * (q.z * 3.39 - q.x * 0.792).cos();
    let edge = q - inlet::site(seed).origin;
    let weight =
        ((inlet::HALF.x - edge.x.abs()).min(inlet::HALF.z - edge.z.abs()) * 0.4).clamp(0., 1.);
    let grasses = blend(
        0xb2a257,
        0x526e39,
        soil.cover * 0.69 + soil.fertility * 0.29 + fleck * 0.10,
    );
    let meadow = littoral::tone(seed, q.x, q.z);
    let growth = blend(meadow, grasses, weight * littoral::turf(slope, tide));
    let earth = blend(0xc19e71, 0x70523f, wet + 0.16 * fleck);
    let walk = blend(earth, 0xd2ad7e, foot * 0.62 - wet * 0.24);
    let turf = blend(growth, earth, shadow * 0.45 + churn * 0.32);
    let road = blend(turf, walk, (foot + 0.07 * fleck * churn) * (1. - tide));
    let rgb = tint(road, 1. + fleck * 0.039 * (grade + churn) * weight);
    let ch = |i| {
        let x = ((rgb >> i) & 255u32) as f32 / 255.;
        pigment(x * x * (0.62 + 0.38 * x))
    };
    let slope_byte = |f: f32| (128. + f * 64.).round().clamp(0., 255.) as u8;
    [
        ch(16),
        ch(8),
        ch(0),
        slope_byte(sx),
        slope_byte(sz),
        byte(shade * 0.81),
        byte(wet),
    ]
}

fn fixtures(seed: u64, mesh: &Paint) -> Vec<Vertex> {
    let origin = inlet::site(seed).origin;
    assert_eq!(mesh.normals.len(), mesh.points.len());
    assert_eq!(mesh.colors.len(), mesh.points.len());
    mesh.points
        .iter()
        .enumerate()
        .map(|(i, &[x, y, z])| {
            let [r, g, b, k] = mesh.colors[i];
            let [mat, damp] = mesh.detail.get(i).copied().unwrap_or_default();
            let normal = mesh.normals[i];
            assert!(normal.iter().all(|v| v.is_finite()) && mat.is_finite() && mat < 12.);
            Vertex {
                xyz: [
                    short((x - origin.x) * 512.),
                    short(y * 256.),
                    short((z + origin.z) * 512.),
                ],
                normal: normal.map(|v| (v * 127.).round() as i8),
                dye: [pigment(r), pigment(g), pigment(b), byte(k)],
                material: mat.floor() as u8,
                contact: byte(mat.fract() * 2.),
                damp: byte(damp),
            }
        })
        .collect()
}

fn houses(seed: u64) -> Vec<format::House> {
    let time = town::history(seed).map_or(1, |h| h.generations.len());
    town::plots(seed)
        .iter()
        .enumerate()
        .map(|(i, plot)| {
            let (fit, trade, style) = survey::address(seed, i);
            let bank = inlet::soil(seed, plot.center);
            let weather = town::household(seed, i).map_or(0.25, |h| {
                let age = time.saturating_sub(h.founded as usize) as f32 / time as f32;
                0.54 * age + 0.22 * f32::from(h.vacant_for) + 0.04 * f32::from(h.shortfall)
            });
            format::House {
                fit,
                trade: trade as u8,
                style: style as u8,
                patina: byte(weather),
                damp: byte(bank.moisture * 0.46 + bank.flood * 0.34),
            }
        })
        .collect()
}

fn page(seed: u64) -> Page {
    let grid = Grid(inlet::site(seed).origin);
    let public = village::build(seed);
    let (river, stream) = river::build(seed);
    Page {
        id: seed,
        houses: houses(seed),
        earth: (0..CELLS).map(|i| earth(seed, grid.point(i))).collect(),
        shore: fixtures(seed, &public),
        faces: public
            .indices
            .into_iter()
            .map(|i| u16::try_from(i).unwrap())
            .collect(),
        river,
        stream,
    }
}

fn grid() -> Vec<u8> {
    let mut buf = Vec::with_capacity((CELLS - WIDTH - ROWS + 1) * 12);
    for row in 0..ROWS - 1 {
        for col in 0..WIDTH - 1 {
            let i = row * WIDTH + col;
            for j in [i, i + 1, i + 1 + WIDTH, i, i + 1 + WIDTH, i + WIDTH] {
                buf.extend(u16::try_from(j).unwrap().to_le_bytes());
            }
        }
    }
    buf
}

pub fn build() {
    let out = std::env::args_os().nth(1).expect("estuary OUTPUT");
    std::fs::write(out, bake()).unwrap();
}

pub fn bake() -> Vec<u8> {
    let mut buf = format::MAGIC.to_vec();
    buf.extend(grid());
    for &seed in worlds::installed() {
        let page = page(seed);
        let data = bincode::serialize(&page).unwrap();
        println!(
            "world {seed} civic {} river {} triangles, {} bytes",
            page.faces.len() / 3,
            page.stream.len() / 3,
            data.len()
        );
        buf.extend(u32::try_from(data.len()).unwrap().to_le_bytes());
        buf.extend(data);
    }
    for &seed in worlds::installed() {
        let d =
            format::read(&buf[8..], seed).expect("verify port mesh bounds and exact identities");
        assert_eq!(d.soil.points.len(), CELLS);
        assert_eq!(d.houses.len(), town::plots(seed).len());
        assert!(d.village.indices.len() / 3 <= 24_000);
        let wheel = inlet::site(seed).wheel;
        let stage = inlet::water(seed, wheel).expect("immersed wheel");
        let mut aerated = false;
        for (&[x, _, z], &[depth, shelter, wake, alpha]) in
            d.water.points.iter().zip(&d.water.colors)
        {
            assert!(depth >= 0. && (0. ..=1.).contains(&shelter) && alpha == 1.);
            if wake > 0. {
                let drive = wire::port::current::drive(seed);
                let reach = drive.radius
                    + drive.half_span
                    + 0.35
                    + (drive.flow.len() + river::SPREAD_MPS) * river::BUBBLE_SECONDS;
                assert!(depth > 0. && wheel.dist(p(x, -z)) <= reach);
                aerated |= wake > 0.1;
            }
        }
        assert!(aerated, "world {seed} lost its working reach");
        assert!(
            d.water
                .points
                .iter()
                .any(|&[x, y, z]| wheel.dist(p(x, -z)) < 0.42 && (stage - y).abs() < 0.13),
            "missing water at wheel {seed}"
        );
    }
    buf.extend(blake3::hash(&buf).as_bytes());
    assert!(buf.len() <= format::LIMIT, "estuary {} bytes", buf.len());
    buf
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn public_works_and_ground_replay_to_the_millimetre() {
        let id = worlds::id(0);
        let a = page(id);
        let b = page(id);
        assert_eq!(
            bincode::serialize(&a).unwrap(),
            bincode::serialize(&b).unwrap()
        );
        let origin = inlet::site(id).origin;
        let paint = village::build(id);
        for (&[x, y, z], v) in paint.points.iter().zip(&a.shore) {
            assert!((x - origin.x - v.xyz[0] as f32 / 512.).abs() < 0.0011);
            assert!((y - v.xyz[1] as f32 / 256.).abs() < 0.0021);
            assert!((z + origin.z - v.xyz[2] as f32 / 512.).abs() < 0.0011);
        }
        let mut broken = grid();
        broken.extend(u32::MAX.to_le_bytes());
        assert!(format::read(&broken, id).is_none());
    }
}
