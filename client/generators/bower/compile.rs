//! All colour, contact and wind weights are authored here. The client only
//! restores indexed Paint buffers and uploads each reusable mesh once.
use crate::format::{self, Bank, Kind, Plant};
use lab_paint::{Paint, Vec3, v};

fn mix(a: u32, b: u32, t: f32) -> u32 {
    let t = t.clamp(0., 1.);
    let channel = |i: u32| {
        let u = ((a >> i) & 255) as f32;
        let v = ((b >> i) & 255) as f32;
        ((u + (v - u) * t).round() as u32) << i
    };
    channel(16) | channel(8) | channel(0)
}

fn colour(kind: Kind, part: u8, wash: f32, edge: f32) -> u32 {
    let ramp = |low, mid, high| {
        if wash < 0.5 {
            mix(low, mid, wash * 2.)
        } else {
            mix(mid, high, wash * 2. - 1.)
        }
    };
    match part {
        0 => mix(ramp(0x3f3337, 0x77523f, 0xaf8156), 0x526943, edge * 0.89),
        1 | 2 => {
            let leaf = if kind == Kind::Tree {
                ramp(0x1d4242, 0x5b8141, 0x9cb558)
            } else {
                ramp(0x173c42, 0x407557, 0x83a44e)
            };
            mix(leaf, 0xc6c86a, edge * (0.09 + 0.19 * wash))
        }
        // The cup is warm near the pollen. A cooler pale rim separates
        // neighboring petals in the shade, below the value of a useful handle.
        3 => ramp(0xc16a36, 0xc6a782, 0xeee3c5),
        4 => mix(0xc07028, 0xf4ac50, wash),
        5 => mix(ramp(0x143e41, 0x397b56, 0x90b960), 0xc2cf69, edge * 0.22),
        6 => ramp(0x3e513b, 0x779548, 0xbfbe68),
        7 => ramp(0x443335, 0x686339, 0x94a556),
        _ => panic!("unknown botanical part {part}"),
    }
}

fn wind(kind: Kind, part: u8, p: Vec3, edge: f32) -> f32 {
    let span = match kind {
        Kind::Tree => p.y / 10.5,
        Kind::Shrub => p.y / 1.5,
        Kind::Fern => p.length() / 0.84,
    }
    .clamp(0., 1.);
    match part {
        0 => 1.,
        // Negative weights select the two leafage thresholds in wind.wgsl.
        // A tiny lower bound keeps every vertex on the same shader path.
        1 | 2 => -f32::from(part - 1) - 0.004 - span * (0.32 + 0.17 * edge),
        _ if kind == Kind::Shrub => 1. - span * 0.36,
        _ => 1. - span * 0.26 * (p.y / 0.08).clamp(0., 1.),
    }
}

fn take_u16(bytes: &mut &[u8]) -> u16 {
    let (a, rest) = bytes.split_at(2);
    *bytes = rest;
    u16::from_le_bytes(a.try_into().unwrap())
}

fn paint(kind: Kind, bytes: &mut &[u8]) -> (Paint, Vec<[f32; 2]>) {
    let count = take_u16(bytes) as usize;
    let faces = take_u16(bytes) as usize;
    let mut mesh = Paint::default();
    let mut detail = Vec::with_capacity(count);
    for _ in 0..count {
        let mut pos = || (take_u16(bytes) as i16) as f32 / 2048.;
        // glTF and Bevy share a frame. Paint::point takes survey +Z, hence
        // the sign reversal here, undone when storing the point and normal.
        let p = v(pos(), pos(), -pos());
        let (&[x, y, z, part, wash, edge], rest) = bytes.split_first_chunk::<6>().unwrap();
        *bytes = rest;
        let n = v(x as i8 as f32, y as i8 as f32, -(z as i8 as f32)).normalize();
        let (wash, edge) = (wash as f32 / 255., edge as f32 / 255.);
        mesh.point(p, n, colour(kind, part, wash, edge));
        mesh.colors.last_mut().unwrap()[3] = wind(kind, part, p, edge);
        let foot = (1. - p.y * 2.).clamp(0., 1.);
        // Upright grain on bark. All leaf detail comes from the shared atlas
        // or the geometry itself. Fractional X encodes half the occlusion.
        let family = if part == 0 { 8. } else { 0. };
        detail.push([family + 0.15 * foot, 0.51 * foot]);
    }
    for _ in 0..faces * 3 {
        mesh.indices.push(u32::from(take_u16(bytes)));
    }
    (mesh, detail)
}

fn check(plant: &Plant) {
    let mut top = [0_f32; 2];
    for (i, mesh) in [&plant.near, &plant.far].into_iter().enumerate() {
        let mut low = f32::INFINITY;
        for (k, &[x, y, z]) in mesh.points.iter().enumerate() {
            low = low.min(y);
            top[i] = top[i].max(y);
            assert!(x.hypot(z) <= plant.radius + 1e-5);
            assert!((Vec3::from(mesh.normals[k]).length() - 1.).abs() < 1e-4);
            let a = mesh.colors[k][3];
            assert!((-2.0..=1.0).contains(&a) && a != -1. && a != 0.);
            if y <= 0. {
                assert!(a == 1. || (a.abs().fract() - 0.004).abs() < 1e-5);
            }
        }
        assert!((-0.30..=0.).contains(&low), "unrooted {:?}", plant.kind);
        if plant.kind == Kind::Tree {
            check_wood(mesh);
        }
        for f in mesh.indices.chunks_exact(3) {
            let indices = [f[0], f[1], f[2]].map(|v| v as usize);
            let [a, b, c] = indices.map(|k| Vec3::from(mesh.points[k]));
            assert!(
                (b - a).cross(c - a).length_squared() > 0.,
                "empty {:?} face {f:?}",
                plant.kind
            );
            let group = |k: usize| (mesh.detail[k][0].floor(), mesh.colors[k][3].min(0.).floor());
            assert!(
                indices.iter().all(|&k| group(k) == group(indices[0])),
                "mixed surface or wind class"
            );
        }
    }
    assert!((top[0] - top[1]).abs() < 0.085 * plant.height);
    assert!(plant.far.indices.len() * 4 < plant.near.indices.len());
}

// The source's fork collars were open and could separate entirely on an
// edge collapse. Every bark face must now reach the foot through shared
// vertex indices, including on the coarse model.
fn check_wood(mesh: &Paint) {
    // A triangle clipped to the walking-height band has its greatest
    // horizontal reach at one of its original or clipped vertices.
    let within = |p: Vec3| p.x.hypot(p.z) <= 0.55;
    for f in mesh.indices.chunks_exact(3) {
        let points = [f[0], f[1], f[2]].map(|i| Vec3::from(mesh.points[i as usize]));
        if mesh.detail[f[0] as usize][0] < 8. {
            assert!(points.iter().all(|p| p.y >= 2.4), "low crown");
            continue;
        }
        for i in 0..3 {
            let (a, b) = (points[i], points[(i + 1) % 3]);
            if (0.0..=2.15).contains(&a.y) {
                assert!(within(a), "wide trunk");
            }
            for h in [0., 2.15] {
                if a.y.min(b.y) < h && h < a.y.max(b.y) {
                    assert!(within(a.lerp(b, (h - a.y) / (b.y - a.y))), "wide trunk");
                }
            }
        }
    }
    let mut connected: Vec<bool> = mesh.points.iter().map(|p| p[1] < 0.).collect();
    let mut previous = 0;
    loop {
        let count = connected.iter().filter(|&&v| v).count();
        if count == previous {
            break;
        }
        previous = count;
        for f in mesh.indices.chunks_exact(3) {
            if f.iter().any(|&k| connected[k as usize]) {
                for &k in f {
                    connected[k as usize] = true;
                }
            }
        }
    }
    assert!(
        connected
            .iter()
            .zip(&mesh.detail)
            .all(|(&rooted, d)| rooted == (d[0] >= 8.)),
        "a fork is disconnected from the foot or joined to a moving leaf"
    );
}

pub fn build() -> Vec<u8> {
    let mut source = include_bytes!("shapes.bin")
        .strip_prefix(b"STEM0001")
        .unwrap();
    let bank: Bank = Kind::ALL.map(|kind| std::array::from_fn(|_| paint(kind, &mut source)));
    assert!(source.is_empty());
    let mut bytes = format::MAGIC.to_vec();
    bincode::serialize_into(&mut bytes, &bank).unwrap();
    for plant in format::decode(&bytes[8..]).unwrap() {
        check(&plant);
        println!(
            "{:?}  {:.3} m high  {:.3} m radius  {}/{} triangles",
            plant.kind,
            plant.height,
            plant.radius,
            plant.near.indices.len() / 3,
            plant.far.indices.len() / 3
        );
    }
    bytes.extend(blake3::hash(&bytes).as_bytes());
    assert!(bytes.len() <= format::LIMIT);
    bytes
}

#[test]
fn deterministic_checked_bank_round_trip() {
    let bytes = build();
    assert_eq!(bytes, build());
    let end = bytes.len() - 32;
    assert_eq!(blake3::hash(&bytes[..end]).as_bytes(), &bytes[end..]);
    let body = &bytes[8..end];
    assert!(format::decode(&body[..body.len() - 1]).is_err());
    assert!(format::decode(&bytes[8..]).is_err());
    let plants = format::decode(body).unwrap();
    for p in plants {
        assert!(p.near.colors.iter().any(|a| a[3] < 1.));
        assert!((p.kind != Kind::Fern) == p.near.colors.iter().any(|a| a[3] < -1.));
        assert!(p.near.points.iter().any(|v| v[1] <= 0.));
        assert!(p.radius > 0. && p.height > 0.);
    }
}

#[test]
fn gust_response_increases_toward_exposed_tips() {
    let tip = v(0., 8., 0.);
    assert_eq!(wind(Kind::Tree, 0, tip, 1.), 1.);
    let core = wind(Kind::Tree, 1, tip, 0.);
    let edge = wind(Kind::Tree, 1, tip, 1.);
    assert!(edge < core && core < 0.);
    assert!((wind(Kind::Tree, 2, tip, 1.) - edge + 1.).abs() < 1e-6);
    assert_eq!(wind(Kind::Fern, 5, Vec3::ZERO, 1.), 1.);
    assert!(wind(Kind::Fern, 5, v(0., 0.56, 0.), 1.) < 1.);
}
