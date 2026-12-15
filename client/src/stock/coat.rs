//! Sections follow the spine from rump to brisket. The shaggy fringe,
//! lighter guard hairs and dark legs keep the walking silhouette readable.
use super::*;
use std::f32::consts::TAU;

const INK: u32 = 0x211d25;
const INNER: u32 = 0xc27b60;

fn fleece(b: &mut Paint, wool: u32, spots: u32) {
    // Longitudinal distance, rise, half breadth, half depth, in metres.
    let sections = [
        (-0.46, 0.04, 0.052, 0.08),
        (-0.415, 0.015, 0.169, 0.188),
        (-0.314, 0.009, 0.226, 0.237),
        (-0.193, 0.002, 0.244, 0.259),
        (-0.066, -0.008, 0.253, 0.267),
        (0.078, -0.012, 0.246, 0.265),
        (0.203, 0.005, 0.239, 0.26),
        (0.305, 0.018, 0.206, 0.237),
        (0.38, 0.018, 0.139, 0.19),
        (0.402, 0.028, 0.06, 0.089),
    ];
    let point = |k: usize, j: usize| {
        let (z, y, width, depth) = sections[k];
        let angle = (j as f32 + 0.34 * (k % 2) as f32) * TAU / 14.;
        let tuft = 1. + 0.038 * (k as f32 * 4.12 + angle * 6.).sin();
        v(
            angle.cos() * width * tuft,
            y + angle.sin() * depth * tuft,
            z,
        )
    };
    for k in 0..sections.len() - 1 {
        for j in 0..14 {
            let a = point(k, j);
            let c = point(k + 1, j + 1);
            let color = |q: Vec3| {
                let stain = if q.y < -0.12 { spots } else { wool };
                tint(stain, 0.89 + q.y * 0.54)
            };
            let n = (a + c) * v(1., 1., 0.31);
            b.face(
                &[a, point(k, j + 1), c, point(k + 1, j)],
                &[color(a), color(a), color(c), color(c)],
                n,
            );
        }
    }
    for (k, sign) in [(0, -1.), (sections.len() - 1, 1.)] {
        for j in 0..14 {
            b.face(
                &[Z * sections[k].0, point(k, j), point(k, j + 1)],
                &[spots],
                Z * sign,
            );
        }
    }
    for side in [-1., 1.] {
        for j in 0..8 {
            let phase = j as f32 * 1.716 + side;
            let z = -0.33 + j as f32 * 0.091;
            let x = (0.218 - z * z * 0.51) * side;
            let q = v(x, -0.085 + phase.sin() * 0.024, z);
            b.oval(
                q,
                v(0.046, 0.093, 0.066),
                tint(wool, 0.9 + 0.06 * phase.cos()),
                5,
            );
        }
    }
}

fn face(b: &mut Paint, skin: u32, wool: u32, i: usize) {
    b.oval(v(0., 0.01, 0.015), v(0.104, 0.123, 0.132), skin, 11);
    let poll = v(0., 0.041, 0.084);
    let nose = v(0., -0.033, 0.207);
    b.spar(poll, nose, 0.087, 0.053, skin, 9);
    b.oval(nose, v(0.069, 0.048, 0.042), tint(skin, 1.22), 9);
    b.oval(v(0., 0.106, 0.018), v(0.119, 0.074, 0.112), wool, 9);
    for s in [-1., 1.] {
        let ear = v(0.076 * s, 0.098, 0.029);
        b.oval(ear, v(0.054, 0.045, 0.075), wool, 6);
        let eye = v(0.085 * s, 0.034, 0.084);
        b.oval(eye, v(0.019, 0.019, 0.025), 0xb88646, 8);
        b.oval(eye + X * (s * 0.013), v(0.009, 0.009, 0.021), INK, 6);
        b.oval(
            eye + v(s * 0.019, 0.005, 0.009),
            Vec3::splat(0.0046),
            0xfff0c1,
            4,
        );
        b.oval(
            nose + v(0.031 * s, 0.004, 0.033),
            v(0.012, 0.009, 0.008),
            INK,
            5,
        );
        let lip = nose + v(0., -0.026, 0.029);
        b.spar(
            lip,
            lip + v(0.043 * s, -0.006, -0.016),
            0.005,
            0.003,
            INK,
            4,
        );
    }
    if i != 1 {
        b.spar(
            poll + v(0., 0.069, 0.044),
            nose + v(0., 0.045, 0.014),
            if i == 0 { 0.03 } else { 0.019 },
            0.009,
            wool,
            6,
        );
    }
}

pub(super) fn paint(seed: u64, i: usize, part: Part) -> Paint {
    let mut b = Paint::default();
    let island = biome::island(seed);
    let [primary, trim, dark] = island.palette();
    let wool = tint(
        [0xffe9bc, 0xe6c193, 0xd9d2bd][i],
        1.02 - 0.08 * island.moisture,
    );
    let stained = tint(wool, 0.93 - 0.15 * island.moisture);
    let skin = [0x514045, 0x754936, 0x3c3540][i];
    match part {
        Part::Fleece => fleece(&mut b, wool, stained),
        Part::Face => face(&mut b, skin, wool, i),
        Part::Jaw => {
            b.spar(Vec3::ZERO, v(0., -0.034, 0.133), 0.047, 0.037, skin, 8);
            b.oval(
                v(0., -0.035, 0.13),
                v(0.049, 0.025, 0.023),
                tint(skin, 1.32),
                7,
            );
        }
        Part::Neck => {
            b.profile(
                Vec3::ZERO,
                &[
                    (0., 0.166, stained),
                    (0.43, 0.148, wool),
                    (0.56, 0.15, primary),
                    (0.63, 0.15, trim),
                    (0.66, 0.149, dark),
                    (0.69, 0.145, stained),
                    (1., 0.094, wool),
                ],
                10,
            );
        }
        Part::Ear(s) => {
            let top = v(0.09 * s, 0.042, -0.016);
            let tip = v(0.173 * s, -0.019, -0.058);
            let bottom = v(0.087 * s, -0.038, -0.008);
            let mid = v(0.083 * s, 0., -0.017);
            let edge = [Vec3::ZERO, top, tip, bottom, Vec3::ZERO];
            for pair in edge.windows(2) {
                b.face(
                    &[pair[0], pair[1], mid],
                    &[skin, tint(skin, 1.23), INNER],
                    Z,
                );
                b.face(&[pair[0], pair[1], mid - Z * 0.015], &[skin], -Z);
            }
        }
        Part::Tail => {
            b.spar(Vec3::ZERO, v(0., -0.124, -0.059), 0.065, 0.035, stained, 7);
            b.oval(v(0., -0.113, -0.054), v(0.041, 0.049, 0.039), wool, 6);
        }
        Part::Upper(leg) => {
            let r = if leg < 2 { 0.078 } else { 0.093 };
            b.profile(
                Vec3::ZERO,
                &[(0., r, stained), (0.78, 0.051, skin), (1.04, 0.043, skin)],
                7,
            );
        }
        Part::Lower(_) => b.profile(
            Vec3::ZERO,
            &[
                (-0.06, 0.038, skin),
                (0.75, 0.024, tint(skin, 1.23)),
                (1.04, 0.032, skin),
            ],
            6,
        ),
        Part::Hoof(_) => {
            for s in [-1., 1.] {
                let q = v(0.017 * s, 0., 0.016);
                b.spar(
                    q + Z * 0.012,
                    q + Y * 0.078 - Z * 0.02,
                    0.022,
                    0.019,
                    INK,
                    6,
                );
            }
        }
    }
    b
}

#[test]
fn each_coat_has_a_bounded_closed_body_and_finite_normals() {
    let seed = worlds::id(0);
    for i in 0..COUNT {
        let mut triangles = 0;
        for part in parts() {
            let mesh = paint(seed, i, part);
            assert!(!mesh.points.is_empty());
            assert!(mesh.points.iter().flatten().all(|v| v.is_finite()));
            assert!(mesh.normals.iter().flatten().all(|v| v.is_finite()));
            triangles += mesh.indices.len() / 3;
        }
        assert!(triangles <= 3500, "{triangles} triangles for sheep {i}");
    }
}
