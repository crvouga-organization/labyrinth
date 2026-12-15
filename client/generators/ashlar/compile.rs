//! Complete stone treatments in a local frame. Only the fit to the collision
//! survey and the soil sample are left to the presentation owner.
use lab_paint::{Dice, tint};
use wire::stream;
mod coping;
mod ivy;
#[cfg(test)]
mod tests;

// Fraction along the run, signed flank with a millimetre offset, fraction
// from buried skirt to coping bed, millimetres above it, sRGB. Keep the lip
// the same physical size on a thin and on a thick wall.
type Corner = (i16, i16, u8, i16, [u8; 3]);
// Outward axis (±1, +2, ±3), moisture trapped, edge wear, ivy threshold,
// corners. A triangle repeats its last corner. Zero threshold means stone.
type Face = (i8, u8, u8, u8, [Corner; 4]);
type Treatment = (Vec<Face>, Vec<Face>);

fn corner(x: f32, side: i8, relief: f32, course: u8, rise: f32, c: u32) -> Corner {
    assert!((-1. ..=1.).contains(&x) && (-0.3..=0.13).contains(&relief));
    (
        (x * 32767.).round() as i16,
        side as i16 * (500 + (relief * 1000.).round() as i16),
        course,
        (rise * 1000.).round() as i16,
        [(c >> 16) as u8, (c >> 8) as u8, c as u8],
    )
}

// Alternate headers and stretchers. Both returns meet the same horizontal
// ledge. Only a narrow fillet of eroded mortar interrupts each stone face.
fn courses(mesh: &mut Vec<Face>, d: &mut Dice, length: f32, count: usize, root: (f32, i8, f32)) {
    let bed = d.between(72., 112.) as u8;
    let upper = d.between(159., 195.) as u8;
    let rows = [
        (0, bed, 0x333e3c, 0x756848),
        (bed + 3, upper, 0x47483f, 0x84734c),
        (upper + 3, 255, 0x58503f, 0x766445),
    ];
    for (r, (lo, hi, low, high)) in rows.into_iter().enumerate() {
        let at = |x, side, y, c| {
            let z = if y == lo && r != 0 { -0.021 } else { 0. };
            corner(x, side, z, y, 0., c)
        };
        for side in [-1, 1] {
            let mut a = -1.;
            let mut b = -1.;
            let drain = r == 2 && side == root.1;
            let stones = (count - usize::from(r != 1)).max(if drain { 2 } else { 1 });
            let split = ((root.0 + 1.) * 0.5 * stones as f32).round() as usize;
            let mut under_drain = false;
            for i in 1..=stones {
                let last = i == stones;
                let leak = drain && i == split.clamp(1, stones - 1);
                let u = if last {
                    1.
                } else if leak {
                    root.0 + d.between(-0.25, 0.25) / length
                } else {
                    2. * (i as f32 + d.between(-0.21, 0.21)) / stones as f32 - 1.
                };
                let v = if last {
                    1.
                } else if leak {
                    root.0
                } else {
                    u + d.between(-0.19, 0.19) / length
                };
                let gap = if last {
                    0.
                } else {
                    d.between(0.056, 0.128) / length
                };
                let upper_gap = if leak {
                    0.28 / length
                } else {
                    gap * d.between(0.5, 1.3)
                };
                let grain = d.between(0.86, 1.11);
                let l = tint(low, grain);
                let h = tint(high, grain);
                mesh.push((
                    3 * side,
                    32,
                    6,
                    0,
                    [
                        at(a, side, lo, l),
                        at(u - gap, side, lo, tint(l, 0.86)),
                        at(v - upper_gap, side, hi, if leak { 0x4c4935 } else { h }),
                        at(
                            b,
                            side,
                            hi,
                            if under_drain { 0x4a5038 } else { tint(h, 1.08) },
                        ),
                    ],
                ));
                if !last {
                    mesh.push((
                        3 * side,
                        if leak { 238 } else { 130 },
                        0,
                        0,
                        [
                            at(u - gap, side, lo, 0x3c3c33),
                            at(u, side, lo, 0x474434),
                            at(v, side, hi, if leak { 0x293529 } else { 0x4e4836 }),
                            at(v - upper_gap, side, hi, 0x34352e),
                        ],
                    ));
                }
                (a, b) = (u, v);
                under_drain = leak;
            }
            let end = side as f32;
            mesh.push((
                side,
                40,
                12,
                0,
                [
                    at(end, -1, lo, low),
                    at(end, 1, lo, tint(low, 0.92)),
                    at(end, 1, hi, high),
                    at(end, -1, hi, tint(high, 0.94)),
                ],
            ));
            if r != 0 {
                mesh.push((
                    side * 3,
                    80,
                    96,
                    0,
                    [
                        at(-1., side, lo - 3, 0x99855e),
                        at(1., side, lo - 3, 0x99855e),
                        at(1., side, lo, 0x514d3b),
                        at(-1., side, lo, 0x514d3b),
                    ],
                ));
                mesh.push((
                    side,
                    74,
                    83,
                    0,
                    [
                        at(end, -1, lo - 3, 0x96835d),
                        at(end, 1, lo - 3, 0x8e805b),
                        at(end, 1, lo, 0x514d3b),
                        at(end, -1, lo, 0x4a4638),
                    ],
                ));
            }
        }
    }
}

fn treatment(class: usize, seed: u64) -> Treatment {
    let length = [3.6, 7., 10., 21.][class];
    let count = [2, 3, 3, 4][class];
    let (mut near, mut far) = (Vec::new(), Vec::new());
    let caps = count + usize::from(class == 2 && stream(seed, 4).is_multiple_of(4));
    let root = coping::fit(
        &mut near,
        &mut far,
        &mut Dice(stream(seed, 2)),
        length,
        caps,
    );
    courses(&mut near, &mut Dice(stream(seed, 1)), length, count, root);
    ivy::hang(&mut near, &mut Dice(stream(seed, 3)), length, root);
    (near, far)
}

fn bank() -> Vec<Treatment> {
    (0..128)
        .map(|i| treatment(i / 32, stream(0x4153484c, i as u64)))
        .collect()
}

fn tris(faces: &[Face]) -> usize {
    faces
        .iter()
        .map(|f| if f.4[2] == f.4[3] { 1 } else { 2 })
        .sum()
}

fn check_fit(face: &Face, length: f32, width: f32, height: f32) {
    let [a, b, c, d] = face.4.map(|(x, z, y, mm, _)| {
        let u = x as f32 / 32767.;
        lab_paint::v(
            u * length * 0.5,
            y as f32 * (height - 0.52) / 255. + mm as f32 * 0.001,
            z.signum() as f32 * (width * 0.5 - (1. + u) * 0.013 + (z.abs() - 500) as f32 * 0.001),
        )
    });
    let n = (b - a).cross(c - a);
    assert!(n.length() > 0.000001, "zero area: {face:?}");
    assert!(
        c == d || n.dot((c - a).cross(d - a)) > 0.,
        "inverted quad: {face:?}"
    );
}

fn validate(bank: &[Treatment]) {
    assert_eq!(bank.len(), 128);
    let mut total = 0;
    let mut worst = 0;
    for (near, far) in bank {
        let n = tris(near);
        total += n;
        worst = worst.max(n);
        assert!(n <= 224 && tris(far) == 28, "near {n}, far {}", tris(far));
        assert!(far.iter().all(|f| f.3 == 0));
        for mesh in [near, far] {
            assert!(
                mesh.iter()
                    .any(|face| face.4.iter().any(|v| v.2 == 255 && v.3 == 520))
            );
            for face @ (_, _, _, threshold, vertices) in mesh {
                check_fit(face, 3., 1., 3.);
                check_fit(face, 26., 4., 10.);
                for &(_, z, _, y, _) in vertices {
                    assert!((200..=630).contains(&z.abs()) && (0..=520).contains(&y));
                    assert!(*threshold != 0 || z.abs() <= 500);
                }
            }
        }
    }
    println!(
        "128 treatments, fully vegetated mean {:.1}, peak {worst} triangles",
        total as f32 / 128.
    );
}

pub fn build() {
    let bank = bank();
    validate(&bank);
    let mut bytes = b"MILLa001".to_vec();
    bincode::serialize_into(&mut bytes, &bank).unwrap();
    bytes.extend(blake3::hash(&bytes).as_bytes());
    assert!(bytes.len() <= 800_000);
    std::fs::write(std::env::args().nth(1).unwrap(), bytes).unwrap();
}
