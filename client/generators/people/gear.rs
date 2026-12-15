//! Handles are saved in load-local space. The same measured anchor used
//! to weave each handle is the wrist solver's target.
use super::*;

pub(super) fn fit(b: &mut Block, s: Cut) {
    use Cargo::*;
    let o = b.pivot(Load);
    let grip = match s.work {
        Basket | Catch | Bread | Miller | Reaper => {
            let willow = if matches!(s.work, Catch) {
                0x7c4b34
            } else {
                0xb4713d
            };
            b.patch(32, 11, true, |u, j| {
                let t = j as f32 / 10.;
                let a = u * TAU;
                let reed = (16. * a + j as f32 * PI).cos();
                let w = 0.148 + t * 0.054 + reed * 0.002;
                let d = 0.085 + t * 0.029 + reed * 0.002;
                let h = -0.127 + t * 0.178;
                let col = match j {
                    0 | 9 | 10 => 0xcd9152,
                    _ => tint(willow, 0.89 + t * 0.11 + 0.20 * reed),
                };
                (o + v(a.sin() * w, h, a.cos() * d), col, on(Load))
            });
            let [width, bottom, depth] = BASKET_BASE;
            b.loft(
                o,
                on(Load),
                24,
                &[
                    (-0.121, 0.002, 0.002, 0., tint(willow, 0.63)),
                    (bottom, width, depth, 0., tint(willow, 0.76)),
                    (-0.046, 0.171, 0.093, 0., tint(willow, 0.84)),
                    (0.052, 0.189, 0.105, 0., tint(willow, 0.76)),
                    (0.056, 0.204, 0.117, 0., 0xe5ad65),
                    (0.042, 0.201, 0.113, 0., 0xbb7b44),
                ],
            );
            for side in SIDE {
                let x = side * 0.189;
                b.stroke(Load, 7, 9, |t| {
                    let a = PI * t;
                    (
                        o + v(x, 0.042 + 0.058 * a.sin(), 0.051 * a.cos()),
                        0.009,
                        0xdfa058,
                    )
                });
            }
            if matches!(s.work, Miller | Reaper) {
                sack(b, o);
            } else if matches!(s.work, Catch) {
                for i in 0..3 {
                    let q = o + v(
                        -0.016 + 0.023 * i as f32,
                        0.044 + i as f32 * 0.009,
                        i as f32 * 0.051 - 0.053,
                    );
                    let r = 0.136 - 0.012 * i as f32;
                    b.bead(Goods, q, v(r, 0.049, 0.027), 0x7ba5a0, 8);
                    b.bead(
                        Goods,
                        q + v(0.77 * r, 0.019, 0.011),
                        Vec3::splat(0.009),
                        INK,
                        6,
                    );
                    for y in [0., 0.033] {
                        b.seam(
                            Goods,
                            [
                                q - X * r * 0.79,
                                q - v(r, y, 0.),
                                q + v(-1.42 * r, y + 0.045, 0.003),
                            ],
                            0.013,
                            0x3a6976,
                        );
                    }
                }
            } else if matches!(s.work, Bread) {
                for i in 0..3 {
                    let p = o + v(i as f32 * 0.104 - 0.104, 0.058, 0.);
                    b.bead(Goods, p, v(0.062, 0.051, 0.104), 0xdb8d42, 8);
                    b.seam(
                        Goods,
                        [
                            p + v(-0.027, 0.046, 0.),
                            p + v(0., 0.057, -0.023),
                            p + v(0.026, 0.042, -0.047),
                        ],
                        0.004,
                        FLAX,
                    );
                }
            } else {
                // A striped linen cover gathers around a knot. The authority
                // supplies the weight without exposing a worker's provisions.
                b.patch(32, 10, true, |u, j| {
                    let a = u * TAU;
                    let t = j as f32 / 9.;
                    let (h, w) = (t * 1.55).sin_cos();
                    let twist = (a * 11. + 1.7 * t + 0.65 * (a * 3.).cos()).cos();
                    let width = w * (1. + twist * 0.083 * t);
                    let p = v(
                        0.181 * a.sin() * width + 0.035 * t,
                        -0.008 + 0.114 * h + 0.012 * twist * w + 0.009 * a.sin() * w,
                        0.098 * a.cos() * width - 0.015 * t,
                    );
                    let edge = match j {
                        4 | 7 => s.facing,
                        6 => s.dye,
                        _ => FLAX,
                    };
                    (o + p, tint(edge, 0.89 + 0.11 * twist), on(Goods))
                });
                let knot = o + v(0.035, 0.106, -0.015);
                b.bead(Goods, knot, v(0.021, 0.014, 0.02), FLAX, 6);
                for side in SIDE {
                    let fold = knot + v(side * 0.045, 0.052, 0.);
                    let end = knot + v(side * 0.061, 0.007, side * 0.023);
                    b.stroke(Goods, 6, 7, |t| {
                        (
                            arc(knot, fold, end, t),
                            0.004 + 0.013 * (PI * t).sin(),
                            if t > 0.72 { s.facing } else { FLAX },
                        )
                    });
                }
            }
            (0.189, 0.105)
        }
        Clay => {
            b.loft(
                o,
                on(Load),
                22,
                &[
                    (-0.153, 0.004, 0.004, 0., tint(s.dye, 0.57)),
                    (-0.152, 0.083, 0.083, 0., 0xaf6131),
                    (-0.13, 0.097, 0.097, 0., BRASS),
                    (-0.076, 0.127, 0.127, 0., s.facing),
                    (-0.018, 0.134, 0.134, 0., 0x235860),
                    (0.013, 0.122, 0.122, 0., BRASS),
                    (0.019, 0.117, 0.117, 0., FLAX),
                    (0.046, 0.093, 0.093, 0., 0x235860),
                    (0.058, 0.076, 0.076, 0., s.facing),
                    (0.117, 0.055, 0.055, 0., 0x338483),
                    (0.125, 0.072, 0.072, 0., BRASS),
                    (0.135, 0.073, 0.073, 0., BRASS),
                    (0.137, 0.051, 0.051, 0., 0x245257),
                    (0.062, 0.046, 0.046, 0., 0x14293b),
                    (0.06, 0.002, 0.002, 0., 0x14293b),
                ],
            );
            for side in SIDE {
                b.stroke(Load, 7, 10, |t| {
                    let a = PI * t;
                    let p = v(side * (0.09 + 0.071 * a.sin()), 0.024 + a.cos() * 0.074, 0.);
                    (o + p, 0.013, 0xbc793a)
                });
            }
            (0.161, 0.033)
        }
        Map | Book => {
            let book = matches!(s.work, Book);
            let w = if book { 0.146 } else { 0.208 };
            let sheet = |x: f32, z: f32| {
                let arch = if book {
                    x.abs() * 0.19
                } else {
                    0.018 * (28. * x).cos()
                };
                o + v(x, arch - 0.49 * z, z)
            };
            b.patch(18, 7, false, |u, j| {
                let x = (u * 2. - 1.) * w;
                let z = 0.108 - 0.036 * j as f32;
                let c = if j == 6 || j == 0 || x.abs() > w * 0.94 {
                    s.dye
                } else {
                    FLAX
                };
                (sheet(x, z), c, on(Load))
            });
            for sign in SIDE {
                for i in 0..4 {
                    let z = i as f32 * 0.036 - 0.054;
                    let c = if book { DARK } else { COPPER };
                    b.seam(
                        Load,
                        [
                            sheet(sign * 0.023, z) + Y * 0.004,
                            sheet(sign * w * 0.45, z + 0.008) + Y * 0.005,
                            sheet(sign * w * 0.76, z) + Y * 0.004,
                        ],
                        0.0022,
                        c,
                    );
                }
            }
            (w * 0.9, 0.022)
        }
        Tray | Parcel => {
            let parcel = matches!(s.work, Parcel);
            b.patch(24, 7, true, |u, j| {
                let a = u * TAU;
                let h = if parcel { 0.104 } else { 0.045 };
                let y = [-h, -h, -0.85 * h, 0.79 * h, h, h, h][j];
                let r = [0.01, 0.91, 1., 1., 0.95, 0.87, 0.002][j];
                let l = |k: f32| k.signum() * k.abs().powf(0.41);
                let c = if parcel { FLAX } else { 0x9f6339 };
                let p = o + v(l(a.sin()) * r * 0.18, y, l(a.cos()) * r * 0.115);
                (
                    p,
                    tint(c, [0.69, 0.74, 0.8, 1., 1.1, 0.91, 0.82][j]),
                    on(Load),
                )
            });
            for side in SIDE {
                let z = if parcel { 0.107 } else { 0.058 };
                let x = side * 0.074;
                if !parcel {
                    b.bead(
                        Goods,
                        o + v(x, 0.078, 0.),
                        v(0.059, 0.054, 0.079),
                        0xf2d6a8,
                        8,
                    );
                }
                b.seam(
                    Load,
                    [
                        o + v(x, z, -0.116),
                        o + v(x, z + 0.011, 0.),
                        o + v(x, z, 0.116),
                    ],
                    0.008,
                    s.facing,
                );
            }
            (0.175, -0.008)
        }
    };
    b.0.handles = SIDE.map(|side| [side * grip.0, grip.1, 0.]);
}

/// Both grain brought down the cartway and meal sent to market travel in
/// the same tied sack. The narrow neck gathers above the handle clearance.
fn sack(b: &mut Block, o: Vec3) {
    let rows = [
        (-0.092, 0.084, 0.048, 0xc08a54),
        (-0.063, 0.151, 0.085, 0xca975f),
        (0.039, 0.164, 0.094, 0xd4af7e),
        (0.079, 0.149, 0.101, FLAX),
        (0.108, 0.141, 0.094, FLAX),
        (0.121, 0.136, 0.09, 0x9f4531),
        (0.133, 0.131, 0.087, FLAX),
        (0.142, 0.128, 0.085, 0xa64b37),
        (0.152, 0.124, 0.081, FLAX),
        (0.196, 0.102, 0.069, 0xedce9b),
        (0.235, 0.044, 0.034, 0xbe8956),
        (0.242, 0.048, 0.037, 0x6d4434),
        (0.255, 0.047, 0.036, 0x96603a),
        (0.259, 0.039, 0.033, 0xbc915b),
        (0.296, 0.071, 0.048, FLAX),
        (0.291, 0.058, 0.041, 0xb2835b),
        (0.26, 0.002, 0.002, 0x7c4732),
    ];
    let tilt = |y: f32| (y - 0.05).max(0.) * 0.13;
    b.patch(20, rows.len(), true, |u, j| {
        let (y, width, depth, col) = rows[j];
        let a = u * TAU;
        let crease = (7. * a + 11. * y + (3. * a).sin()).cos();
        let gathered = 1. + crease * 0.013 * (1. + 7. * (y / 0.29).powi(4));
        let p = v(
            tilt(y) + width * a.sin() * gathered,
            y + 0.012 * a.sin() + if j >= 14 { crease * 0.012 } else { 0. },
            depth * a.cos() * gathered,
        );
        (o + p, tint(col, 0.95 + 0.075 * crease), on(Goods))
    });
    for side in SIDE {
        let knot = o + v(tilt(0.245), 0.245, 0.035);
        let end = o + v(0.038 * side, 0.174 + side * 0.014, 0.089);
        b.seam(
            Goods,
            [knot, knot + v(0.066 * side, 0.017, 0.04), end],
            0.009,
            LEATHER,
        );
    }
}
