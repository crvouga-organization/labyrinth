//! The Fold. The builders carried the plan of each corridor up the face of
//! the escarpment. From the road the gaps in that plan are full of trees.
use super::paint::*;
use bevy::prelude::Vec3;
use std::f32::consts::TAU;
use wire::{Layout, stream};

const GULF: u32 = 0x121d24;
const SHALE: u32 = 0x364448;
const LAPIS: u32 = 0x4b575b;
const MOSS: u32 = 0x455430;
const BARK: u32 = 0x322c2b;

pub(super) fn build(m: &Layout) -> Paint {
    let mut b = Paint::default();
    let mut d = Dice(stream(m.seed, 0x472395));
    for side in [-1., 1.] {
        let west = side < 0.;
        // The next two circuits rise behind the crest. Enormous walls seen
        // end-on alternate with broad slabs running across the view.
        for (x, end, z, h) in [
            (m.width + 0.28, 29., 52., if west { 81. } else { 62. }),
            (29., 63., 48., if west { 69. } else { 92. }),
            (63., 81., 53., if west { 53. } else { 84. }),
            (81., 150., 42., 67.),
            (m.width + 0.13, 18., 28., if west { 37. } else { 53. }),
            (18., 37., 22., if west { 49. } else { 44. }),
            (37., 64., 26., if west { 73. } else { 61. }),
            (64., 126., 21., if west { 61. } else { 54. }),
        ] {
            let q = v(side * (x + end) * 0.5, 0., z);
            let w = end - x;
            let c = d.pick(&[0x3e494f, LAPIS, SHALE]);
            mass(&mut b, q, w - 0.1, h, 15., c);
            let mut y = 2.;
            while y + 0.28 < h {
                let height = (h - y).min(d.between(7., 17.));
                let face = q + Y * y - Z * d.between(0.51, 2.24);
                mass(
                    &mut b,
                    face,
                    w - 0.33,
                    height - 0.26,
                    2.3,
                    tint(c, d.between(1.03, 1.46)),
                );
                y += height;
            }
            for _ in 0..2 {
                let tree = q + v(w * d.between(-0.39, 0.39), h, 1.6);
                let height = d.between(3., 7.);
                cedar(&mut b, &mut d, tree, height);
            }
        }
        // Walking clearance is kept along the front plane. The overhangs
        // cantilever outward, cutting light off at different heights.
        for (x, end, h, front) in [
            (1.97, 5.42, if west { 24. } else { 15. }, 7.87),
            (5.42, 12.4, if west { 31. } else { 38. }, 7.85),
            (12.4, 15.6, if west { 22. } else { 31. }, 7.89),
            (15.6, 29.2, if west { 43. } else { 33. }, 7.84),
            (29.2, 34., if west { 35. } else { 49. }, 7.86),
            (34., 48.5, if west { 58. } else { 46. }, 7.86),
            (48.5, 67., 41., 7.91),
            (67., 103., 49., 7.86),
        ] {
            let width = end - x;
            let centre = v(side * (x + end) * 0.5, -0.5, front);
            let depth = if x < 12. { 4.28 } else { 10. };
            mass(&mut b, centre, width + 0.01, h, depth, GULF);
            let shade = if x < 5. || x == 12.4 || x == 29.2 {
                0x354146
            } else {
                d.pick(&[0x626b6b, 0x596562, 0x777973, 0x546064])
            };
            let mut y = 0.;
            let mut course = 0;
            let mut crest = 0.;
            while y < h {
                let height = (h - y).min(if course == 0 {
                    3.98
                } else {
                    d.between(4.25, 11.4)
                });
                let projection = if course == 0 {
                    0.066
                } else if x < 5. || x == 12.4 || x == 29.2 {
                    0.23
                } else {
                    match course {
                        1 => {
                            if west {
                                1.44
                            } else {
                                1.08
                            }
                        }
                        2 => {
                            if west {
                                2.68
                            } else {
                                3.75
                            }
                        }
                        _ => {
                            if x < 6. {
                                3.1
                            } else {
                                d.between(1.7, 5.4)
                            }
                        }
                    }
                };
                let left = centre + Y * y - Z * projection - X * width * 0.5;
                if height > 0.083 {
                    crest = projection;
                }
                let mut prev = 0.;
                while prev < width - 0.01 {
                    let w = if width - prev > 9. {
                        d.between(4.2, 8.2)
                    } else {
                        width - prev
                    };
                    let q = left + X * (prev + w * 0.5) - Z * d.between(0., 0.06);
                    let visible = height - 0.083;
                    if visible > 0. {
                        let color = tint(shade, d.between(0.82, 1.16));
                        mass(&mut b, q, w - 0.11, visible, projection + 0.33, color);
                        if x < 48. {
                            weather(&mut b, &mut d, q, w - 0.11, visible, color);
                        }
                    }
                    prev += w;
                }
                if course == 1 && x > 5. && x < 48. {
                    let head = left + Y * (height - 0.31) - Z * 0.075;
                    let base = d.between(0.16, 0.87);
                    for _ in 0..6 {
                        let root = head + X * width * (base + d.between(-0.13, 0.13));
                        let len = d.between(1.25, height * 0.84);
                        hanging(&mut b, &mut d, root, len, 0.23);
                    }
                }
                course += 1;
                y += height;
            }
            // Close vertical seams catch a wall of vegetation. Leave
            // adjacent faces bare for contrast and a sense of distance.
            if x < 49. {
                let stem = centre + X * side * (width * 0.5 - 1.21) + Y * (h - 0.31) - Z * crest;
                for _ in 0..9 {
                    let root = stem + v(d.between(-1.08, 1.08), 0., d.between(-0.23, -0.08));
                    let len = d.between(1.4, 13.);
                    hanging(&mut b, &mut d, root, len, 0.36);
                    if d.r() < 0.45 {
                        let size = d.between(0.32, 0.81);
                        b.oval(root + Z * 0.36, v(size * 1.5, size, size), MOSS, 5);
                    }
                }
            }
        }
    }
    throat(&mut b, &mut d);
    b
}

// Large aggregate blocks. The exposed returns are stained an almost
// blue-black in the joints. A battered top lip catches grazing light.
fn mass(b: &mut Paint, q: Vec3, w: f32, h: f32, depth: f32, c: u32) {
    let a = q - X * w * 0.5;
    let u = X * w;
    let z = Z * depth;
    let y = Y * h;
    let cut = (h * 0.06).min(0.12);
    let lip = a + y - Y * cut;
    let cap = a + y + Z * cut;
    let cool = tint(c, 0.61);
    b.face(
        &[a, a + u, lip + u, lip],
        &[cool, tint(c, 0.71), c, tint(c, 1.08)],
        -Z,
    );
    b.face(&[lip, lip + u, cap + u, cap], &[tint(c, 1.21)], Y - Z);
    b.face(&[cap, cap + u, a + y + u + z, a + y + z], &[c], Y);
    b.face(&[a, a + z, a + u + z, a + u], &[tint(c, 0.38)], -Y);
    b.face(&[a + z, a + u + z, a + u + z + y, a + y + z], &[cool], Z);
    for (offset, normal) in [(Vec3::ZERO, -X), (u, X)] {
        let p = a + offset;
        b.face(
            &[p, p + y - Y * cut, p + y + Z * cut, p + y + z, p + z],
            &[cool, cool, cool, GULF, GULF],
            normal,
        );
    }
}

fn weather(b: &mut Paint, d: &mut Dice, q: Vec3, w: f32, h: f32, c: u32) {
    if h < 0.5 {
        return;
    }
    let top = q + Y * (h - 0.12) - Z * 0.016;
    let anchor = top + X * w * d.between(-0.34, 0.34);
    for i in 0..9 {
        let p = anchor + X * w * d.between(-0.13, 0.13) - Z * i as f32 * 0.004;
        let width = w * d.between(0.004, 0.031);
        let delta = Y * h * d.between(0.06, 0.91);
        let k = tint(c, d.between(0.56, 0.93));
        b.face(
            &[
                p,
                p + X * width,
                p - delta * 0.9 + X * width * 0.91,
                p - delta,
            ],
            &[k, k, tint(k, 0.84), tint(k, 0.93)],
            -Z,
        );
    }
    if d.r() < 0.49 {
        let mut p = top + X * w * d.between(-0.26, 0.26) - Z * 0.06;
        let mut width = d.between(0.016, 0.071);
        for _ in 0..5 {
            let end = p + v(w * d.between(-0.06, 0.06), -h * d.between(0.026, 0.119), 0.);
            b.face(
                &[p - X * width, p, end, end - X * width * 0.68],
                &[tint(c, 0.43), tint(c, 0.51)],
                -Z,
            );
            p = end;
            width *= 0.68;
        }
    }
}

fn throat(b: &mut Paint, d: &mut Dice) {
    // The mouth runs back through the mass. Flush surfaces in the shade
    // give way to much larger, staggered slabs overhead.
    for side in [-1., 1.] {
        for i in 0..4 {
            let z = 7.765 + i as f32 * 1.125;
            let top = v(side * (1.815 + 0.014 * (i % 2) as f32), 8.37, z);
            let low = v(top.x, -0.06, z);
            b.face(
                &[low, top, top + Z * 1.126, low + Z * 1.126],
                &[0x273434, GULF, 0x192733, 0x223236],
                -X * side,
            );
            for y in [0.56, 3.67, 6.9] {
                let end = v(top.x - side * 0.02, y, z);
                b.face(
                    &[
                        end,
                        end + Y * 0.052,
                        end + Z * 1.121 + Y * 0.052,
                        end + Z * 1.121,
                    ],
                    &[GULF],
                    -X * side,
                );
            }
        }
        let jamb = v(side * 2.46, -0.15, 7.716);
        mass(b, jamb, 1.24, 8.57, 4.56, 0x354040);
        mass(b, jamb + X * side * 1.66, 1.68, 8.57, 4.56, SHALE);
        for x in [2.56, 4.08] {
            let q = v(side * x, 0., 7.703);
            weather(b, d, q, 1.14, 8.46, SHALE);
        }
    }
    mass(b, v(0., 8.24, 7.505), 10.73, 3.97, 4.69, 0x213038);
    mass(b, v(-0.41, 12.25, 6.31), 11.65, 3.38, 5.64, 0x46504f);
    mass(b, v(1.63, 15.71, 5.48), 13.87, 2.81, 6.7, 0x5b6464);
    weather(b, d, v(-0.41, 12.25, 6.31), 11.65, 3.38, 0x46504f);
    weather(b, d, v(1.63, 15.71, 5.48), 13.87, 2.81, 0x5b6464);
    for _ in 0..14 {
        let root = v(d.between(-5.51, 3.8), 15.66, 6.19);
        let len = d.between(1.41, 7.1);
        hanging(b, d, root, len, 0.226);
    }
    for _ in 0..12 {
        let root = v(d.between(-4.64, 5.12), 12.24, 7.4);
        let len = d.between(0.71, 5.91);
        hanging(b, d, root, len, 0.17);
    }
    // The roots here are older than the forest on the crown. Their curved
    // buttresses make the size of the masonry visible from the clearing.
    for side in [-1., 1.] {
        let west = side < 0.;
        let knot = if west {
            v(-6.3, 5.74, 6.11)
        } else {
            v(7.21, 6.96, 6.36)
        };
        let elbow = if west {
            v(-5.69, 9.46, 5.86)
        } else {
            v(5.82, 10.3, 5.82)
        };
        let shoulder = if west {
            v(-8.4, 13.9, 4.83)
        } else {
            v(7.44, 13.1, 3.72)
        };
        let fork = if west {
            v(-8.57, 15.64, 5.61)
        } else {
            v(7.29, 15.32, 4.83)
        };
        branch(
            b,
            &[
                knot,
                knot.lerp(elbow, 0.33) - X * side * 0.61,
                elbow,
                elbow.lerp(shoulder, 0.43) + Z * 0.26,
                shoulder,
                fork,
            ],
            if west { 0.63 } else { 0.48 },
            0.27,
            BARK,
        );
        let feet = if west {
            &[2.43, 3.14, 4.8, 6.87, 8.91, 11.73][..]
        } else {
            &[2.87, 5.18, 6.0, 7.91, 9.72][..]
        };
        for &x in feet {
            let end = v((x + d.between(-0.11, 0.11)) * side, -0.27, 7.98);
            let spread = if west { x - 6.3 } else { x - 7.21 };
            let shoulder = knot + v(d.between(-0.68, 0.65), d.between(0.65, 1.59), 0.);
            let reach = knot.lerp(end, 0.39) + v(side * spread * 0.21, -d.r(), -0.19);
            let twist = v(d.between(-0.38, 0.38), d.between(-0.24, 0.44), -0.11);
            let foot = end + v(side * d.between(-0.13, 0.34), 0.83, 0.0);
            let knee = reach.lerp(foot, 0.54) + v(side * 0.28, 0., 0.13);
            let thick = d.between(0.17, 0.46);
            let shade = d.pick(&[BARK, 0x4c4142, 0x534a42]);
            branch(
                b,
                &[
                    shoulder,
                    knot,
                    knot.lerp(reach, 0.64) + twist,
                    reach,
                    reach.lerp(knee, 0.58) - twist * 0.51,
                    knee,
                    knee.lerp(foot, 0.44) + twist * 0.43,
                    foot,
                    end,
                ],
                thick,
                0.036,
                shade,
            );
            for turn in [-1., 1.] {
                let tip = v(
                    side * (end.x.abs() + turn * d.between(0.31, 0.78)).max(2.25),
                    end.y,
                    end.z,
                );
                let bridge = knee.lerp(tip, 0.55) + v(side * turn * 0.12, 0.24, 0.07);
                branch(
                    b,
                    &[
                        reach,
                        reach.lerp(bridge, 0.44) + twist,
                        bridge,
                        bridge.lerp(tip, 0.6) + twist * 0.22,
                        tip,
                    ],
                    thick * 0.29,
                    0.017,
                    BARK,
                );
            }
            let len = d.between(0.68, 2.3);
            hanging(b, d, reach - Z * 0.14, len, 0.12);
        }
        for j in 0..6 {
            let f = j as f32 / 5.;
            let q = v(
                (0.9 + 13.1 * f + d.r()) * side,
                11.7 + 7.21 * f + d.between(-1., 1.4),
                6.52,
            );
            let mid =
                elbow.lerp(q, 0.47) + v(-side * d.between(0.4, 1.76), d.between(-1.84, 0.19), 0.17);
            let bend = mid.lerp(q, 0.66) + v(0.56 * side, -0.41, 0.);
            let palm = elbow.lerp(mid, 0.59) + v(-side * 0.38, 0.06, -0.14);
            branch(b, &[elbow, palm, mid, bend, q], 0.25, 0.017, BARK);
            let finger = bend + v(side * d.between(-1.33, 1.47), 1.5, 0.13);
            branch(
                b,
                &[mid, bend.lerp(finger, 0.45) + X * 0.19, finger],
                0.13,
                0.013,
                BARK,
            );
            for p in [q, mid, bend] {
                let len = d.between(0.74, 3.7);
                hanging(b, d, p, len, 0.15);
            }
        }
    }
}

fn branch(b: &mut Paint, chain: &[Vec3], thick: f32, tip: f32, shade: u32) {
    let ring = |j: usize, k: usize| {
        let t = j as f32 / (chain.len() - 1) as f32;
        let axis =
            (chain[(j + 1).min(chain.len() - 1)] - chain[j.saturating_sub(1)]).normalize_or_zero();
        let u = axis.cross(Z).normalize_or_zero();
        let a = k as f32 * TAU / 6. + t * 0.24;
        chain[j] + (u * a.cos() + axis.cross(u) * a.sin()) * (thick * (1. - t) + tip * t)
    };
    for j in 1..chain.len() {
        for i in 0..6 {
            let p = ring(j - 1, i);
            let q = ring(j - 1, i + 1);
            b.face(
                &[p, q, ring(j, i + 1), ring(j, i)],
                &[tint(shade, 0.92 + 0.08 * (i % 3) as f32)],
                (p + q) * 0.5 - chain[j - 1],
            );
        }
    }
}

fn hanging(b: &mut Paint, d: &mut Dice, q: Vec3, length: f32, width: f32) {
    let k = d.pick(&[0x324939, MOSS, 0x56633a, 0x667139, 0x2d483d]);
    let reach = d.between(-0.8, 1.66) * width;
    let point = |t: f32| {
        q + v(
            reach * t + width * 0.64 * ((t * 6.1 + q.x).sin() - q.x.sin()),
            -length * t,
            -0.21 * t,
        )
    };
    let close = q.x.abs() < 9. && q.y < 13.;
    let n = (length / 0.4).clamp(3., if close { 11. } else { 8. }) as usize;
    for i in 0..n {
        let t = i as f32 / n as f32;
        let p = point(t);
        let a = point((i + 1) as f32 / n as f32);
        let w = width * (1. - t * 0.71) * d.between(0.63, 1.41);
        let r = 0.13 * width;
        b.face(
            &[p - X * r, p + X * r, a + X * r, a - X * r],
            &[tint(k, 0.67), k],
            -Z,
        );
        let h = (a - p).length();
        for s in [-1., 1.] {
            let apex = p + v(
                w * s * d.between(0.52, 1.37),
                -h * d.between(0.63, 1.33),
                -w * 0.74,
            );
            let base = p.lerp(a, if s < 0. { 0. } else { 0.23 });
            let ridge = base.lerp(apex, 0.43) - Z * w * 0.57;
            let edge = v(s * 0.63, 0.33, 0.54) * w;
            if !close {
                b.face(
                    &[base, ridge + edge, apex, ridge - edge * 0.58],
                    &[k, tint(k, 1.27), k, tint(k, 0.79)],
                    -Z,
                );
                continue;
            }
            b.face(
                &[base, ridge + edge, apex, ridge],
                &[k, tint(k, 1.21), tint(k, 1.37), k],
                -Z,
            );
            b.face(
                &[base, ridge, apex, ridge - edge * 0.58],
                &[k, tint(k, 1.17), k, tint(k, 0.61)],
                -Z,
            );
        }
    }
}

fn cedar(b: &mut Paint, d: &mut Dice, q: Vec3, h: f32) {
    let h = h * d.between(0.67, 1.26);
    let u = d.between(0.012, 0.25);
    let at = |t: f32| q + v(h * u * t * t, t * h, 0.);
    branch(b, &[q, at(0.72), at(1.)], h * 0.039, 0.002, BARK);
    let leaf = d.pick(&[0x253c34, 0x203836, 0x2a4140, 0x1a3236]);
    for i in 0..8 {
        let t = 0.24 + i as f32 * 0.09;
        let p = at(t);
        for side in [-1., 1.] {
            let w = d.between(0.14, 0.36) * h * (1. - t * 0.84);
            let e = p + v(
                w * side * (1. + side * 0.22),
                -h * d.between(0.01, 0.082),
                0.,
            );
            b.face(
                &[
                    p + Y * h * 0.19,
                    e + Y * h * 0.033,
                    e - X * side * w * 0.63 - Y * h * 0.021,
                    p - Y * h * 0.034,
                ],
                &[tint(leaf, 1.13), leaf, tint(leaf, 0.74), leaf],
                -Z,
            );
            b.face(
                &[p + Y * h * 0.1, e - Z * w * 0.32, p - Y * h * 0.027],
                &[leaf],
                -Z,
            );
        }
    }
}

#[test]
fn keep_the_entrance_and_both_corridor_turns_clear() {
    use bevy::prelude::Mesh;
    for (seed, width) in [(7, 7.5), (42, 9.1), (93, 11.35)] {
        let layout = Layout {
            seed,
            width,
            ..Layout::default()
        };
        let mesh = build(&layout).mesh();
        let points = mesh
            .attribute(Mesh::ATTRIBUTE_POSITION)
            .unwrap()
            .as_float3()
            .unwrap();
        assert!(points.iter().flatten().all(|p| p.is_finite()));
        for &[x, y, depth] in points {
            let z = -depth;
            if y > wire::height(z) + 1.81 {
                continue;
            }
            let half = if z < 12.4 {
                1.78
            } else if z < 24. {
                8.9
            } else {
                width
            };
            assert!(
                x.abs() >= half,
                "Exterior crosses the walking lane at {x}, {y}, {z} on seed {seed}"
            );
        }
        let triangles = mesh.indices().unwrap().len() / 3;
        assert!(
            triangles <= 45_000,
            "{triangles} exterior triangles on seed {seed}, budget 45000"
        );
    }
}
