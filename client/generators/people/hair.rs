//! A sweep of combed hair follows the scalp under hats and working wraps.
//! Keep profile and rear silhouettes as distinct as the face.
use super::*;

// Leave five millimetres above the pinna. Ease the lift into the
// neighbouring folds either side of the temple, just forward of the crown
// centre. The same cut clears the low side of an asymmetric straw brim.
fn ear_lift(a: f32, top: f32, hem: f32) -> f32 {
    let t = ((0.69 - (a.cos() - 0.065).abs()) / 0.44).clamp(0., 1.);
    (top + 0.005 - hem).max(0.) * (t * t * (3. - 2. * t))
}

// Check actual triangles, including the low side of a tilted brim and the
// undersides of the folds. Ear and cloth are both rigid on the Head joint.
#[cfg(test)]
fn check_clearance(b: &Block, s: Cut, start: usize) {
    let mut ears = Block::new(s);
    for side in SIDE {
        ancestry::pinna(&mut ears, s, side);
    }
    let triangles = |b: &Block, from| {
        let mesh = &b.0.mesh;
        mesh.indices[from..]
            .as_chunks::<3>()
            .0
            .iter()
            .map(|tri| tri.map(|i| Vec3::from(mesh.points[i as usize])))
            .collect::<Vec<_>>()
    };
    let ears = triangles(&ears, 0);
    assert_eq!(ears.is_empty(), matches!(s.hair, Cap::Hood));
    for cloth in triangles(b, start) {
        let [a, b, c] = cloth;
        let lo = a.min(b).min(c);
        let hi = a.max(b).max(c);
        for &ear in &ears {
            let [d, e, f] = ear;
            if d.min(e).min(f).cmpgt(hi).any() || d.max(e).max(f).cmplt(lo).any() {
                continue;
            }
            // Separating axes for two triangles: the two face normals
            // and the cross products of each pair of edges.
            let separates = |axis: Vec3| {
                let l = cloth.map(|q| q.dot(axis));
                let r = ear.map(|q| q.dot(axis));
                let l = Vec3::from(l);
                let r = Vec3::from(r);
                l.min_element() > r.max_element() || r.min_element() > l.max_element()
            };
            let clear = separates((b - a).cross(c - a))
                || separates((e - d).cross(f - d))
                || [b - a, c - b, a - c].into_iter().any(|u| {
                    [e - d, f - e, d - f]
                        .into_iter()
                        .any(|v| separates(u.cross(v)))
                });
            assert!(clear, "{:?} ear cuts through {:?}", s.habitat, s.hair);
        }
    }
}

pub(super) fn arrange(b: &mut Block, s: Cut) {
    use Cap::*;
    let Cut {
        hair,
        locks,
        dye,
        facing,
        age,
        ..
    } = s;
    let pale = tint(locks, 1.24);
    let bare = matches!(hair, Knot | Plait);
    // The descending back and temple locks are one continuous ridged cap.
    b.patch(48, 10, true, |u, j| {
        let a = TAU * u;
        let t = j as f32 / 9.;
        let ridge = (a * 13. + t * 3.1 + 1.63 * a.sin()).sin();
        let hairline = if matches!(hair, Hood | Plait | Turban) {
            1.433
        } else {
            1.466
        };
        let fringe = ((a.cos() - 0.18) / 0.74).clamp(0., 1.);
        let start = hairline
            + (1.608 - hairline) * fringe * fringe * (3. - 2. * fringe)
            + (0.006 * ridge + 0.012 * (a * 2.).sin());
        let y = start + t * (1.731 - start);
        let radius = (1. - ((y - 1.581) / 0.1501).max(0.).powi(2)).sqrt();
        let ear = (-((y - 1.516) / 0.046).powi(2) - ((a.cos() - 0.095) / 0.203).powi(2)).exp();
        let r = (if bare { 0.151 } else { 0.143 }) * radius + 0.0028 * ridge - 0.031 * ear;
        let fringe = if bare { 0.022 } else { 0.015 };
        let p = v(
            a.sin() * r - 0.005 * t * t,
            y,
            a.cos() * (r + fringe * radius * a.cos().max(0.)) - 0.015,
        );
        (p, tint(locks, 0.84 + 0.19 * ridge + 0.16 * t), on(Head))
    });
    // Sideburns and wisps, in a different parting for each head shape.
    for side in SIDE {
        let (start, mid, tip) = if bare {
            (
                v(side * 0.025, 1.688, 0.085),
                v(side * 0.155, 1.632, 0.157),
                v(side * 0.118, 1.506 + side * 0.027, 0.067),
            )
        } else if matches!(hair, Kerchief | Turban | Hood) {
            // The band draws the side locks back against the temple.
            (
                v(side * 0.067, 1.611, 0.067),
                v(side * 0.106, 1.581, 0.092),
                v(side * 0.114, 1.484 + side * 0.009, 0.044),
            )
        } else {
            (
                v(side * 0.067, 1.611, 0.067),
                v(side * 0.126, 1.581, 0.118),
                v(side * 0.12, 1.484 + side * 0.009, 0.048),
            )
        };
        b.stroke(Head, 7, 7, |t| {
            (
                arc(start, mid, tip, t),
                0.002 + (if bare { 0.024 } else { 0.015 }) * (PI * t).sin(),
                tint(locks, 1.11 - t * 0.32),
            )
        });
    }
    let o = v(0., 1.592, -0.019);
    #[cfg(test)]
    let start = b.0.mesh.indices.len();
    match hair {
        Straw => {
            let rows = [
                (0.016, 0.126, 0.122, 0., 0xbb7a36),
                (0.024, 0.262, 0.238, 0., 0xf2b555),
                (0.034, 0.269, 0.242, 0., 0xffd77b),
                (0.041, 0.24, 0.218, 0., 0xeab361),
                (0.061, 0.178, 0.157, -0.01, 0xe9a546),
                (0.069, 0.153, 0.15, -0.012, facing),
                (0.104, 0.15, 0.147, -0.012, facing),
                (0.112, 0.149, 0.143, -0.012, BRASS),
                (0.157, 0.126, 0.114, -0.013, 0xedb256),
                (0.178, 0.067, 0.063, -0.013, 0xf4c366),
                (0.182, 0.003, 0.003, -0.013, 0xf5bb61),
            ];
            let tilt = 0.085;
            let top = s.habitat.ear_top(rows[1].1);
            b.patch(36, rows.len(), true, |u, j| {
                let a = u * TAU;
                let (mut p, col) = profile(&rows, j, a);
                let edge = o.y + rows[1].0 + rows[1].1 * a.sin() * tilt;
                let lift = ear_lift(a, top, edge) * (1. - p.y / 0.17).max(0.);
                p.y += p.x * tilt + (p.x.abs() + p.z.abs()).powi(2) * 0.16 * (a * 3.).cos() + lift;
                (o + p, tint(col, 0.975 + 0.05 * (a * 17.).cos()), on(Head))
            });
            #[cfg(test)]
            check_clearance(b, s, start);
            let flower = v(-0.129, 1.693, 0.082);
            for j in 0..5 {
                let a = j as f32 * TAU / 5.;
                b.bead(
                    Head,
                    flower + v(0.019 * a.cos(), 0.021 * a.sin(), -0.002),
                    v(0.016, 0.015, 0.011),
                    0xdc4832,
                    5,
                );
            }
            b.bead(Head, flower + Z * 0.01, Vec3::splat(0.013), 0xffd358, 6);
        }
        Watch | Beard => {
            let fisher = matches!(hair, Watch);
            let color = if fisher { facing } else { tint(dye, 0.83) };
            b.patch(26, 9, true, |u, j| {
                let t = j as f32 / 8.;
                let a = TAU * u;
                let w = [
                    0.139, 0.163, 0.167, 0.166, 0.158, 0.151, 0.119, 0.077, 0.003,
                ][j];
                let h = [
                    0.012, 0.018, 0.029, 0.058, 0.066, 0.101, 0.138, 0.152, 0.159,
                ][j];
                let q = v(
                    w * a.sin() - 0.036 * t * t,
                    h + 0.017 * (2. * a + t).cos() * (1. - t * t),
                    w * a.cos() - 0.012 * t,
                );
                let shade = if j == 2 || j == 4 {
                    0.76
                } else {
                    1. + 0.08 * (13. * a).cos()
                };
                (o + q, tint(color, shade), on(Head))
            });
            #[cfg(test)]
            check_clearance(b, s, start);
            if matches!(hair, Beard) || age > 0.38 {
                b.patch(13, 8, false, |u, j| {
                    let t = j as f32 / 7.;
                    let a = (u - 0.5) * PI;
                    let k = 0.003 * (5. * a).cos();
                    let width = 0.039 + 0.098 * t.sqrt();
                    let p = v(
                        a.sin() * width,
                        1.373 + t * 0.147 - 0.066 * t * a.cos().max(0.) + k,
                        (0.023 + 0.115 * a.cos()) * (0.63 + 0.37 * t.sqrt()) + k,
                    );
                    (p, tint(locks, 0.86 + k * 72. + t * 0.2), on(Head))
                });
                for side in SIDE {
                    b.seam(
                        Head,
                        [
                            v(0., 1.488, 0.145),
                            v(side * 0.05, 1.482, 0.143),
                            v(side * 0.072, 1.458, 0.103),
                        ],
                        0.012,
                        pale,
                    );
                }
            }
        }
        Knot | Plait => {
            let side = if matches!(hair, Knot) { 1. } else { -1. };
            let q = v(0.036 * side, 1.696, -0.129);
            for i in 0..6 {
                let a = i as f32 * TAU / 6.;
                let point = q + v(a.sin() * 0.054, a.cos() * 0.051, -0.028);
                b.bead(
                    Head,
                    point,
                    v(0.052, 0.049, 0.06),
                    tint(locks, 0.91 + (a * 2.).cos() * 0.21),
                    8,
                );
            }
            b.loft(
                q,
                on(Head),
                14,
                &[
                    (-0.074, 0.063, 0.077, 0., tint(facing, 0.68)),
                    (-0.06, 0.082, 0.093, 0., facing),
                    (-0.046, 0.092, 0.106, 0., BRASS),
                ],
            );
            if matches!(hair, Plait) {
                for i in 0..9 {
                    let t = i as f32 / 9.;
                    let q = v(
                        -0.037 + 0.024 * (i as f32 * PI).cos(),
                        1.658 - 0.317 * t,
                        -0.184 + 0.045 * t,
                    );
                    b.bead(
                        Head,
                        q,
                        Vec3::splat(0.042 - 0.014 * t),
                        tint(locks, 1.08 - 0.18 * t),
                        6,
                    );
                }
            } else {
                for side in SIDE {
                    b.seam(
                        Head,
                        [
                            v(side * 0.044, 1.666, 0.112),
                            v(side * 0.105, 1.629, 0.147),
                            v(side * 0.139, 1.616, 0.060),
                        ],
                        0.005,
                        BRASS,
                    );
                }
            }
        }
        Hood | Kerchief | Turban => {
            let hood = matches!(hair, Hood);
            let wraps = matches!(hair, Turban);
            let cloth = if hood { dye } else { facing };
            let width = if hood { 0.18 } else { 0.161 };
            let pleat = 0.006;
            let top = s.habitat.ear_top(width + pleat);
            b.patch(30, 11, true, |u, j| {
                let t = j as f32 / 10.;
                let a = TAU * u;
                let end = if hood { 1.342 } else { 1.501 };
                let h = end + (1.61 - end) * a.cos().max(0.).powi(2) + (0.013 * (3. * a).cos());
                let h = if hood { h } else { h + ear_lift(a, top, h) };
                let fold = (2. * a + 19. * t).sin();
                let y = h + (1.774 - h) * t;
                let cap = (1. - ((y - 1.622) / 0.1521).max(0.).powi(2)).sqrt();
                let r =
                    (width + pleat * fold) * cap + if wraps { 0.021 * (t * PI).sin() } else { 0. };
                let q = v(a.sin() * r - 0.024 * t, y, a.cos() * r * 1.14 - 0.028);
                let dye = if j == 0 || (wraps && j == 5) {
                    BRASS
                } else {
                    tint(cloth, 0.89 + 0.15 * fold)
                };
                (q, dye, on(Head))
            });
            #[cfg(test)]
            check_clearance(b, s, start);
        }
    }
    if age > 0.82 {
        for side in SIDE {
            let q = v(side * 0.055, 1.544, 0.149);
            b.stroke(Head, 4, 16, |t| {
                let a = t * TAU;
                (
                    q + v(0.042 * a.sin(), 0.034 * a.cos(), -side * 0.013 * a.sin()),
                    0.0036,
                    LEATHER,
                )
            });
            b.seam(
                Head,
                [
                    q + X * side * 0.043 - Z * 0.011,
                    v(side * 0.129, 1.558, 0.088),
                    v(side * 0.142, 1.55, -0.02),
                ],
                0.004,
                BRASS,
            );
        }
        b.seam(
            Head,
            [
                v(-0.016, 1.544, 0.164),
                v(0., 1.552, 0.163),
                v(0.016, 1.544, 0.164),
            ],
            0.004,
            BRASS,
        );
    }
}
