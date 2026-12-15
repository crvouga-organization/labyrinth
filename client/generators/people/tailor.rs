//! Cut around the work. Carriers need bare elbows, the sea coat protects
//! forearms and a walking mantle covers one shoulder above the map hand.
use super::*;
type Section = (f32, f32, f32, f32, u32);

pub(super) fn sleeve(p: &mut Vec3, style: Cut, row: usize, a: f32, base: u32) -> u32 {
    let Cut {
        work,
        hide,
        dye,
        facing,
        ..
    } = style;
    let fullness = ((p.y - 1.02) / 0.3).clamp(0., 1.);
    let shape = match work {
        Cargo::Clay | Cargo::Bread | Cargo::Tray => {
            1. + (0.13 + 0.051 * (a * 7.).cos()) * (PI * fullness).sin()
        }
        Cargo::Map | Cargo::Book => 0.9,
        Cargo::Parcel => {
            if row < 11 {
                0.86
            } else {
                0.96
            }
        }
        Cargo::Catch if row < 5 => 1.27,
        _ => 1.,
    };
    p.x *= shape;
    p.z *= shape;
    match work {
        Cargo::Clay | Cargo::Bread | Cargo::Tray if row > 8 => {
            if row <= 10 {
                facing
            } else {
                paint(FLAX, dye, 0.16)
            }
        }
        Cargo::Parcel if row > 4 => match row {
            5..=12 => tint(hide, 1.05 - 0.19 * fullness),
            13 => facing,
            14 => tint(dye, 0.57),
            _ => paint(FLAX, dye, 0.45),
        },
        Cargo::Catch if row >= 2 => match row {
            2 | 4 | 7 | 13 => FLAX,
            3 | 5 | 8 => facing,
            _ => tint(dye, 0.86),
        },
        Cargo::Book | Cargo::Map if row > 1 => match row {
            2 | 6 | 7 => BRASS,
            3..=5 => LEATHER,
            _ => tint(dye, 0.76),
        },
        _ => base,
    }
}

pub(super) fn layer(b: &mut Block, style: Cut, body: &[Section]) {
    let Cut {
        build: w,
        work,
        dye,
        facing,
        ..
    } = style;
    if matches!(work, Cargo::Map | Cargo::Book) {
        mantle(b, style);
        return;
    }
    // Sample the fitted coat's cross-section, including its forward lean.
    // Raised plackets, braces and lapels then follow breathing and flexion.
    let on_coat = |a: f32, y: f32, gap: f32| {
        let hi = body
            .partition_point(|&(h, ..)| h < y)
            .clamp(1, body.len() - 2);
        let lo = hi - 1;
        let t = ((y - body[lo].0) / (body[hi].0 - body[lo].0)).clamp(0., 1.);
        let x = (body[lo].1 * (1. - t) + body[hi].1 * t) * w;
        let d = (body[lo].2 * (1. - t) + body[hi].2 * t) * w.sqrt();
        let z = body[lo].3 * (1. - t) + body[hi].3 * t;
        v(a.sin() * (x + gap), y, a.cos() * (d + gap) + z)
    };
    let apron = matches!(work, Cargo::Bread | Cargo::Clay);
    let porter = matches!(work, Cargo::Parcel);
    let high = matches!(work, Cargo::Tray | Cargo::Clay);
    let collar = if porter { LEATHER } else { facing };
    b.patch(26, 6, true, |u, j| {
        let a = u * TAU;
        let drop = a.cos().max(0.).powi(if porter { 8 } else { 2 });
        let h = if high { 1.414 } else { 1.401 };
        let p = match j {
            0 => on_coat(a, 1.372 - 0.049 * drop, 0.009),
            1 => on_coat(a, 1.376 - 0.04 * drop, 0.014),
            2 => on_coat(a, 1.383 - 0.021 * drop, 0.016),
            3 => v(0.103 * a.sin(), h - 0.012, 0.094 * a.cos()),
            4 => v(0.089 * a.sin(), h, 0.084 * a.cos()),
            _ => v(0.062 * a.sin(), h + 0.002, 0.064 * a.cos()),
        };
        let thread = if apron { FLAX } else { BRASS };
        let c = [
            tint(collar, 0.71),
            thread,
            collar,
            collar,
            thread,
            tint(collar, 0.6),
        ][j];
        (p, c, on(Chest))
    });
    if porter || apron {
        // Reinforced shoulder leather runs diagonally across the hauling
        // coat. An apron tucks under narrower, paired linen straps.
        for &side in if porter { &[1.][..] } else { &SIDE[..] } {
            for back in [false, true] {
                let width = if porter { 0.193 } else { 0.105 };
                b.patch(5, 14, false, |u, j| {
                    let t = j as f32 / 13.;
                    let y = 1.023 + 0.353 * t;
                    let x = if porter {
                        -0.81 + t * 1.501
                    } else {
                        side * (0.78 - 0.081 * t)
                    };
                    let a = (if back { PI - x } else { x }) + (u * 2. - 1.) * width;
                    let p = on_coat(a, y, 0.012 + 0.006 * (u * PI).sin());
                    let shade = if !(0.14..=0.86).contains(&u) {
                        if porter { BRASS } else { tint(FLAX, 0.63) }
                    } else if porter {
                        LEATHER
                    } else {
                        facing
                    };
                    (p, shade, between(Hip, Chest, (p.y - 0.995) / 0.252))
                });
            }
            let point = on_coat(if porter { 0.11 } else { side * 0.71 }, 1.239, 0.022);
            let accent = if porter {
                v(0.036, 0.03, 0.013)
            } else {
                v(0.015, 0.016, 0.01)
            };
            b.bead(Chest, point, accent, BRASS, 7);
            if porter {
                b.bead(Chest, point + Z * 0.007, accent * 0.72, facing, 7);
            }
        }
        if apron {
            b.patch(14, 5, false, |u, j| {
                let a = (u * 2. - 1.) * 0.74;
                let t = j as f32 / 4.;
                let y = 1.213 + 0.075 * t + 0.036 * a * a;
                let edge = match j {
                    0 | 3 => facing,
                    4 => FLAX,
                    _ => paint(dye, FLAX, 0.42),
                };
                (
                    on_coat(a, y, 0.011),
                    edge,
                    between(Hip, Chest, (y - 0.995) / 0.252),
                )
            });
        }
    } else {
        // Double-breasted waistcoat. Wide lapels follow the fold back.
        for side in SIDE {
            b.patch(5, 12, false, |u, j| {
                let t = j as f32 / 11.;
                let y = 1.112 + 0.256 * t;
                let centre = side * (0.055 + 0.58 * t);
                let flap = if j == 8 { 0.112 } else { 0.17 };
                let a = centre + (2. * u - 1.) * flap;
                let p = on_coat(a, y, 0.011 + 0.01 * (u * PI).sin());
                let color = if u == 0. || u == 1. {
                    BRASS
                } else {
                    tint(facing, 0.83)
                };
                (p, color, between(Hip, Chest, (p.y - 0.995) / 0.252))
            });
            for j in 0..3 {
                let y = 1.082 + j as f32 * 0.047;
                b.bead(
                    Chest,
                    on_coat(side * 0.407, y, 0.013),
                    v(0.013, 0.014, 0.011),
                    BRASS,
                    6,
                );
            }
        }
    }
}

fn mantle(b: &mut Block, style: Cut) {
    let deep = matches!(style.work, Cargo::Map);
    let side = if deep { -1. } else { 1. };
    let dye = paint(style.dye, style.facing, if deep { 0.63 } else { 0.42 });
    // Angular folds settle into a longer fall over one arm. The shoulder
    // contributes most of the motion only where fabric rests on the sleeve.
    let edge = |a: f32, j: usize| {
        let (s, c) = a.sin_cos();
        let width = [0.311, 0.312, 0.309, 0.301, 0.281, 0.22, 0.135, 0.094, 0.074][j];
        let depth = [0.18, 0.181, 0.184, 0.181, 0.171, 0.146, 0.121, 0.103, 0.084][j];
        let lift = [0., 0.012, 0.034, 0.103, 0.171, 0.211, 0.222, 0.229, 0.242][j];
        let ease = 1. - lift / 0.242;
        let folds = (8. * a + ease).sin();
        let drop = (side * s * 0.084 + c * 0.058 + 0.014 * folds) * ease;
        v(
            s * (width * style.build + folds * 0.007 * ease),
            1.177 + lift + drop,
            c * (depth + 0.011 * folds * ease),
        )
    };
    b.patch(38, 9, true, |u, j| {
        let a = u * TAU;
        let p = edge(a, j);
        let col = match j {
            0 => BRASS,
            1 | 7 => style.facing,
            2 => tint(style.dye, 0.7),
            _ => dye,
        };
        let arm = ARMS[usize::from(p.x >= 0.)][0];
        let influence = ((p.x.abs() - 0.091) / 0.187).clamp(0., 1.);
        (
            p,
            tint(col, 0.99 + 0.081 * (8. * a).sin()),
            between(Chest, arm, influence),
        )
    });
    let q = edge(0.26 * side, 4);
    b.bead(Chest, q, v(0.039, 0.032, 0.018), BRASS, 8);
    b.bead(Chest, q + Z * 0.014, v(0.021, 0.019, 0.009), style.dye, 7);
}
