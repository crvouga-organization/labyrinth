use super::*;
use std::f32::consts::TAU;
pub fn terrain(m: &Layout) -> Paint {
    let mut b = Paint::default();
    let mut d = Dice(stream(m.seed, 701));
    // Broad strokes vary in both hue and value. Path edges feather into the orchard.
    let ground = |x: f32, z: f32| v(x, height(z), z);
    let distance = |x: f32, z: f32| {
        let mut dist = x.abs();
        if z < 8. {
            dist = (x - 0.32 * (z * 0.8).sin()).abs()
        }
        if z > 10. && z < 26. {
            dist = 0.
        }
        if z > 26. && z < 39. {
            dist = dist.min((x - m.side * 2.7).abs() + ((z - 33.).abs() - 3.).max(0.))
        }
        dist
    };
    for j in -10..110 {
        for i in -22..22 {
            let corner = |i: i32, j: i32| {
                let x = i as f32 * 0.5;
                let z = j as f32 * 0.5;
                let a = (x * 6.13 + z * 3.28).sin();
                let h = (x * 1.25 + z * 0.87).sin() * 0.45
                    + (x * 0.52 - z * 1.5).cos() * 0.36
                    + a * 0.19;
                let l = distance(x, z) + h * 0.38;
                let c = if z >= 8. && z < 26. {
                    0xad9a7f
                } else if l < 1.14 {
                    0xd39c64
                } else if l < 1.6 {
                    0xb6a152
                } else if l < 2.2 {
                    0x99a346
                } else {
                    0x739248
                };
                (ground(x + a * 0.12, z), tint(c, 1. + h * 0.13))
            };
            let ((a, r), (e, s), (f, t), (g, u)) = (
                corner(i, j),
                corner(i + 1, j),
                corner(i + 1, j + 1),
                corner(i, j + 1),
            );
            b.face(&[a, e, f, g], &[r, s, t, u], Y);
        }
    }
    for _ in 0..3700 {
        let x = d.between(-9., 9.);
        let z = d.between(-4., 54.);
        if m.blocks.iter().any(|a| a.contains(p(x, z), 0.)) {
            continue;
        }
        let q = ground(x, z);
        let l = distance(x, z);
        if l < 1.42 || z > 8. && z < 26. {
            let s = d.between(0.02, 0.24);
            let c = d.pick(&[0xeaba83, 0x997052, 0xbf8b5a, 0xb99176, 0xf4cb90]);
            let u = X * s;
            let w = (ground(x, z + s * 0.48) - q) * d.between(0.55, 1.);
            let a = q + Y * 0.008;
            b.face(
                &[
                    a - u,
                    a + w - u * 0.38,
                    a + w * 0.65 + u * 0.74,
                    a + u,
                    a - w * 0.6,
                ],
                &[c],
                Y,
            );
        } else {
            grasses(&mut b, &mut d, q, distance(x, z) > 1.8);
        }
    }
    for _ in 0..550 {
        let z = d.between(-2., 7.95);
        let x = d.between(1.38, 3.52) * if d.r() < 0.5 { 1. } else { -1. };
        let q = ground(x, z);
        grasses(&mut b, &mut d, q, true);
        if d.r() < 0.22 {
            flower(&mut b, &mut d, q)
        }
    }
    for (i, a) in m.blocks.iter().enumerate() {
        if [3, 4, 22, 23].contains(&i) {
            continue;
        }
        stone(&mut b, &mut d, a);
    }
    for (x, y, z, s) in [
        (2.53, 0., 6.85, 1.02),
        (-2.62, 0., 5.5, 0.73),
        (-5., 0., -3., 1.4),
        (5.8, 0., -3.8, 1.5),
        (-6.8, 2.8, 28., 1.3),
        (6.8, 2.8, 38., 1.02),
        (4.7, 2.8, 49., 1.35),
        (-9.5, 2.8, 44., 1.65),
    ] {
        tree(&mut b, &mut d, v(x, y, z), s);
    }
    for _ in 0..70 {
        let x = d.between(-9., 9.);
        let z = d.between(26., 53.);
        if distance(x, z) > 1.85 {
            flower(&mut b, &mut d, ground(x, z))
        }
    }
    // Overlapping silhouettes beyond the parapets.
    for i in 0..52 {
        let a = i as f32 * TAU / 52.;
        let r = d.between(49., 78.);
        let q = v(a.cos() * r, -12., a.sin() * r + 24.);
        let h = d.between(12., 33.);
        b.oval(
            q,
            v(20., h, 20.),
            d.pick(&[0x637e98, 0x426479, 0x4a8183]),
            9,
        );
    }
    for i in -9..10 {
        let x = i as f32 * 5.;
        for j in 0..7 {
            let z = 59. + j as f32 * 4.;
            let h = 6. + (x * 0.2 + z * 0.23).cos() * 1.5 + j as f32 * 0.84;
            b.block(v(x, h * 0.5, z), v(5.2, h, 0.75), 0x8e988a);
            if d.r() < 0.7 {
                b.block(v(x, h * 0.5, z + 2.), v(0.82, h, 4.6), 0x9c9584)
            }
        }
    }
    b
}
fn grasses(b: &mut Paint, d: &mut Dice, q: Vec3, big: bool) {
    let h = if big { d.between(0.16, 0.52) } else { 0.12 };
    let shade = d.pick(&[0x9ab649, 0xced653, 0x77ae55, 0xc3bc56, 0x8fa741]);
    for i in 0..7 {
        let a = i as f32 * 2.4;
        let u = v(a.cos(), 0., a.sin());
        let r = q + u * h * 0.17;
        let base = r - u.cross(Y) * 0.042;
        let tip = q + (Y * d.between(0.55, 1.2) + u * 0.52 + X * 0.3) * h;
        b.face(
            &[base, r + u.cross(Y) * 0.042, tip],
            &[0x445f39, 0x688238, shade],
            Y,
        );
    }
}
pub fn flower(b: &mut Paint, d: &mut Dice, q: Vec3) {
    let q1 = q + v(d.between(-0.12, 0.12), d.between(0.35, 0.74), 0.04);
    b.beam(q, q1, 0.015, 0x4f7336);
    let c = d.pick(&[0xffc338, 0xf45529, 0xfff1bd, 0xefa8a0, 0xd82b24]);
    for i in 0..6 {
        let a = i as f32 * 1.047;
        let u = v(a.cos(), a.sin(), 0.38 * a.sin());
        let w = v(-a.sin(), a.cos(), 0.2);
        b.face(
            &[
                q1,
                q1 + u * 0.064 + w * 0.044,
                q1 + u * 0.103,
                q1 + u * 0.06 - w * 0.04,
            ],
            &[GOLD, c, c, c],
            Y - Z,
        );
    }
    b.oval(q1 - Z * 0.014, Vec3::splat(0.035), 0x9c5124, 5);
}
fn tree(b: &mut Paint, d: &mut Dice, q: Vec3, s: f32) {
    let elbow = q + v(0.17, 1.72, -0.1) * s;
    b.spar(q, elbow, 0.28 * s, 0.18 * s, DARK, 8);
    for i in 0..7 {
        let a = i as f32 * 2.4;
        let arm = v(a.sin(), 0., a.cos());
        let mid = elbow + (arm * 0.74 + Y * d.between(0.45, 1.32)) * s;
        let tip = mid + (arm * 0.68 + Y * d.between(0.56, 1.7)) * s;
        b.spar(elbow, mid, 0.145 * s, 0.105 * s, 0x684133, 7);
        b.spar(mid, tip, 0.11 * s, 0.05 * s, DARK, 6);
        for _ in 0..6 {
            let o = tip
                + v(
                    d.between(-0.74, 0.74),
                    d.between(-0.21, 0.65),
                    d.between(-0.74, 0.74),
                ) * s;
            let c = d.pick(&[0x497942, 0x91aa37, 0x7b952d, 0x597e32, 0xb2b338]);
            b.oval(o, v(0.98, 0.59, 0.96) * s, c, 7);
            for _ in 0..22 {
                let a = d.r() * TAU;
                let u = v(a.sin(), 0., a.cos());
                let pt = o + (u * d.between(0.65, 1.1) + Y * d.between(-0.36, 0.36)) * s;
                let h = d.between(0.08, 0.23) * s;
                let w = (u.cross(Y) + Y) * h * 0.55;
                b.face(
                    &[pt - w, pt + u * h * 1.7, pt + w, pt - u * h],
                    &[c, tint(c, 1.26), c, tint(c, 0.66)],
                    Y,
                );
            }
        }
    }
}
fn stone(b: &mut Paint, d: &mut Dice, a: &Block) {
    let x = a.center.x;
    let z = a.center.z;
    let top = a.top;
    let low = height(z - a.half.z) - 0.32;
    let color = if z < 12. {
        0xdeb276
    } else if z < 26. {
        0x868681
    } else {
        0xbf9d78
    };
    let q = v(x, 0., z);
    let hw = a.half.x;
    let hz = a.half.z;
    b.block(
        q + Y * (top + low) * 0.5,
        v(hw * 2., top - low, hz * 2.),
        tint(color, 0.68),
    );
    for (u, n, length, depth) in [(X, Z, hw, hz), (Z, X, hz, hw)] {
        for sign in [-1., 1.] {
            let normal = n * sign;
            let mid = q + normal * depth;
            if mid.x.abs() > 12. || mid.z > 55. {
                continue;
            }
            let mut y = low;
            while y < top - 0.03 {
                let h = (top - y).min(d.between(0.45, 0.92));
                let mut l = -length;
                while l < length - 0.04 {
                    let w = (length - l).min(d.between(0.74, 2.18));
                    let c = tint(
                        color,
                        d.between(0.84, 1.11) * if y < low + 0.4 { 0.73 } else { 1. },
                    );
                    let p = mid
                        + u * (l + w * 0.5)
                        + Y * (y + h * 0.5)
                        + normal * d.between(0.035, 0.102);
                    let rx = w * 0.5 - 0.012;
                    let ry = h * 0.5 - 0.012;
                    let cut = d.between(0.022, 0.094).min(rx * 0.6).min(ry * 0.6);
                    let corners = [
                        (-rx + cut, -ry),
                        (rx - cut, -ry),
                        (rx, -ry + cut),
                        (rx, ry - cut),
                        (rx - cut, ry),
                        (-rx + cut, ry),
                        (-rx, ry - cut),
                        (-rx, -ry + cut),
                    ]
                    .map(|(s, t)| p + u * s + Y * t);
                    b.face(
                        &corners,
                        &[tint(c, 0.89), tint(c, 0.9), c, c, c, c, c, c],
                        normal,
                    );
                    for i in 0..8 {
                        let s = corners[i];
                        let t = corners[(i + 1) % 8];
                        let deep = |r: Vec3| r - normal * 0.13 + (r - p) * 0.026;
                        b.face(&[s, t, deep(t), deep(s)], &[c], (s + t) * 0.5 - p);
                    }
                    if d.r() < 0.42 {
                        let p = p + normal * 0.004 + u * d.between(-rx * 0.55, rx * 0.55);
                        b.face(
                            &[
                                p - u * rx * 0.36,
                                p + u * rx * 0.23 + Y * 0.035,
                                p + u * rx * 0.34 - Y * 0.015,
                                p - Y * 0.041,
                            ],
                            &[tint(c, 0.92)],
                            normal,
                        );
                    }
                    l += w;
                }
                y += h;
            }
            for _ in 0..(length * 2.) as usize {
                let root = mid + u * d.between(-length, length) + Y * top + normal * 0.16;
                let count = d.between(1., 17.) as usize;
                for j in 0..count {
                    let r = root + u * (j as f32 * 0.66).sin() * 0.085 - Y * j as f32 * 0.14;
                    let c = d.pick(&[0x425c43, 0x607337, 0x8b993e]);
                    b.face(
                        &[
                            r + Y * 0.1,
                            r - u * 0.15,
                            r - Y * 0.24 + normal * 0.09,
                            r + u * 0.1,
                        ],
                        &[c, c, tint(c, 1.22), c],
                        normal,
                    );
                }
            }
        }
    }
    b.block(
        q + Y * (top + 0.095),
        v(hw * 2. + 0.24, 0.21, hz * 2. + 0.24),
        tint(color, 1.05),
    );
}
