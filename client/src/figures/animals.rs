use super::*;

const FLEECE: u32 = 0xffebbb;
const CHESTNUT: u32 = 0xaf5934;
const SLATE: u32 = 0x33445c;
const SMOKE: u32 = 0x688091;
const LEG: f32 = 0.29;

pub(super) fn paint(b: &mut Paint, hunter: bool, part: Part) {
    let coat = if hunter { SLATE } else { FLEECE };
    let patch = if hunter { INK } else { CHESTNUT };
    let zero = Vec3::ZERO;
    match part {
        Part::Body => {
            carve(
                b,
                zero,
                Z,
                &[
                    (-0.435, 0.01, 0.108, 0.14, patch),
                    (-0.30, 0., 0.208, 0.245, patch),
                    (-0.15, -0.015, 0.222, 0.25, coat),
                    (0.08, 0., 0.215, 0.254, coat),
                    (0.265, 0.03, 0.218, 0.258, coat),
                    (0.404, 0.04, 0.125, 0.154, coat),
                ],
            );
            for s in SIDES {
                if hunter {
                    // Split the ruff into a high mantle and trailing cheek feathers.
                    for i in 0..3 {
                        let q = v(s * 0.135, 0.13 - i as f32 * 0.085, 0.285);
                        b.spar(
                            q,
                            q + v(s * 0.129, -0.09, -0.285),
                            0.132,
                            0.009,
                            [INK, BLUE, SLATE][i],
                            6,
                        );
                    }
                } else {
                    b.oval(v(s * 0.15, 0.052, -0.125), v(0.078, 0.158, 0.138), patch, 8);
                    b.oval(
                        v(s * 0.181, 0.031, 0.037),
                        v(0.049, 0.085, 0.064),
                        CHESTNUT,
                        8,
                    );
                }
            }
        }
        Part::Neck => {
            if hunter {
                carve(
                    b,
                    zero,
                    Z,
                    &[
                        (-0.06, 0.02, 0.22, 0.225, INK),
                        (0.137, 0., 0.224, 0.253, SLATE),
                        (0.36, 0., 0.141, 0.147, SLATE),
                    ],
                );
                b.spar(
                    v(0., -0.098, 0.241),
                    v(0., -0.322, 0.068),
                    0.115,
                    0.01,
                    SMOKE,
                    7,
                );
            } else {
                carve(
                    b,
                    zero,
                    Z,
                    &[
                        (-0.072, 0., 0.193, 0.201, FLEECE),
                        (0.15, 0., 0.156, 0.163, FLEECE),
                        (0.38, 0., 0.111, 0.123, FLEECE),
                    ],
                );
                b.spar(Z * 0.172, Z * 0.247, 0.168, 0.153, JADE, 12);
                b.spar(Z * 0.173, Z * 0.188, 0.17, 0.168, BLUE, 12);
                b.spar(Z * 0.236, Z * 0.251, 0.158, 0.155, GOLD, 12);
            }
        }
        Part::Head => head(b, hunter),
        Part::Ear(s) => {
            let tip = if hunter {
                v(s * 0.07, 0.221, -0.076)
            } else {
                v(s * 0.236, 0.067, -0.098)
            };
            let span = if hunter { X * 0.083 } else { Y * 0.076 };
            let middle = tip * 0.46;
            b.spar(zero, middle, 0.048, 0.078, patch, 6);
            b.spar(middle, tip, 0.078, 0.005, patch, 6);
            petal(
                b,
                Z * 0.053,
                tip * 0.88 + Z * 0.032,
                span * 0.68,
                Z * 0.055,
                if hunter { COPPER } else { 0xffb27a },
            );
        }
        Part::Bell => {
            b.profile(
                zero,
                &[
                    (-0.14, 0.087, COPPER),
                    (-0.124, 0.089, GOLD),
                    (-0.099, 0.071, GOLD),
                    (-0.049, 0.057, CREAM),
                    (-0.033, 0.031, WOOD),
                    (0.018, 0.019, WOOD),
                ],
                9,
            );
            b.oval(-Y * 0.145, Vec3::splat(0.031), DARK, 6);
        }
        Part::Tail if hunter => {
            carve(
                b,
                zero,
                Z,
                &[
                    (-0.624, -0.243, 0.012, 0.014, SMOKE),
                    (-0.47, -0.227, 0.092, 0.096, SLATE),
                    (-0.257, -0.122, 0.125, 0.132, INK),
                    (0.038, 0., 0.065, 0.066, INK),
                ],
            );
        }
        Part::Tail => {
            let high = v(0., 0.098, -0.134);
            b.spar(zero, high, 0.049, 0.074, patch, 7);
            b.spar(high, v(0., 0.21, -0.19), 0.074, 0.012, FLEECE, 7);
        }
        Part::Leg { fore, joint, .. } => match joint {
            Joint::Upper => {
                let haunch = fore < 0.;
                let fur = if haunch { patch } else { coat };
                b.spar(
                    Y * 0.055,
                    -Y * LEG,
                    if haunch { 0.124 } else { 0.096 },
                    0.052,
                    fur,
                    7,
                );
                b.oval(-Y * LEG, Vec3::splat(0.056), fur, 7);
            }
            Joint::Lower => {
                b.spar(zero, -Y * 0.163, 0.051, 0.038, coat, 7);
                b.spar(
                    -Y * 0.158,
                    -Y * LEG,
                    0.041,
                    0.048,
                    if hunter { INK } else { WOOD },
                    7,
                );
            }
            Joint::End => {
                if hunter {
                    b.oval(Z * 0.037, v(0.077, 0.067, 0.114), INK, 8);
                } else {
                    // A split toe and a flat contact patch.
                    for s in SIDES {
                        let q = X * (s * 0.029);
                        b.spar(
                            q - Y * 0.05 + Z * 0.026,
                            q + Y * 0.043,
                            0.04,
                            0.027,
                            DARK,
                            6,
                        );
                    }
                }
            }
        },
        _ => unreachable!(),
    }
}

fn head(b: &mut Paint, hunter: bool) {
    let mask = if hunter { SLATE } else { FLEECE };
    let jaw = if hunter { 0xb7bfaf } else { 0xf8d69b };
    let nose = if hunter {
        v(0., -0.047, 0.313)
    } else {
        v(0., -0.095, 0.267)
    };
    carve(
        b,
        Vec3::ZERO,
        Z,
        &[
            (-0.148, 0., 0.095, 0.112, mask),
            (-0.026, 0.012, 0.171, 0.185, mask),
            (0.111, -0.005, 0.147, 0.154, mask),
            (0.166, -0.036, 0.109, 0.114, jaw),
            (nose.z, nose.y - 0.025, 0.078, 0.066, jaw),
        ],
    );
    b.oval(nose, v(0.083, 0.048, 0.05), INK, 9);
    for s in SIDES {
        let brow = v(0.112 * s, 0.027, 0.115);
        if hunter {
            b.spar(
                v(s * 0.107, -0.039, 0.033),
                v(s * 0.244, -0.14, -0.113),
                0.109,
                0.007,
                SMOKE,
                6,
            );
            b.oval(brow - Z * 0.036, v(0.054, 0.067, 0.067), INK, 8);
            let eye = brow + v(s * 0.008, 0., 0.019);
            b.oval(eye, v(0.035, 0.023, 0.02), 0xffce62, 8);
            b.oval(eye + Z * 0.018, v(0.011, 0.017, 0.007), DARK, 6);
            b.spar(
                brow + v(-s * 0.055, 0.006, 0.041),
                brow + v(s * 0.042, 0.076, -0.035),
                0.014,
                0.03,
                INK,
                5,
            );
        } else {
            b.oval(
                v(s * 0.104, 0.023, 0.061),
                v(0.076, 0.133, 0.108),
                CHESTNUT,
                9,
            );
            b.oval(brow + X * s * 0.009, v(0.047, 0.044, 0.048), DARK, 8);
            b.oval(
                brow + v(s * 0.022, 0., 0.022),
                Vec3::splat(0.032),
                0xffbd55,
                8,
            );
            b.oval(
                brow + v(s * 0.034, 0., 0.046),
                v(0.024, 0.015, 0.012),
                INK,
                7,
            );
            b.oval(
                brow + v(s * 0.044, 0.013, 0.045),
                Vec3::splat(0.009),
                0xfff8dc,
                5,
            );
            let base = v(s * 0.088, 0.132, -0.022);
            let crown = v(s * 0.124, 0.258, -0.088);
            let bend = v(s * 0.154, 0.342, -0.21);
            b.spar(base, crown, 0.072, 0.057, DARK, 8);
            b.spar(
                base.lerp(crown, 0.53),
                base.lerp(crown, 0.69),
                0.07,
                0.067,
                GOLD,
                8,
            );
            b.spar(crown - Y * 0.017, bend, 0.06, 0.037, WOOD, 8);
            b.spar(
                bend + Z * 0.016,
                v(s * 0.174, 0.365, -0.36),
                0.04,
                0.003,
                0xeab477,
                7,
            );
        }
        b.beam(
            nose + v(s * 0.075, -0.055, -0.049),
            nose + v(s * 0.055, -0.061, 0.005),
            0.012,
            DARK,
        );
        b.beam(
            nose + v(s * 0.055, -0.061, 0.005),
            nose + v(0., -0.066, 0.006),
            0.009,
            DARK,
        );
    }
    if !hunter {
        b.spar(
            v(0., -0.133, 0.17),
            v(0., -0.288, 0.145),
            0.067,
            0.005,
            0xeac084,
            7,
        );
        petal(
            b,
            v(0., 0.137, 0.119),
            v(0., -0.044, 0.245),
            X * 0.04,
            Z * 0.026,
            FLEECE,
        );
    }
}

pub(super) fn pose(
    part: Part,
    view: &wire::View,
    hunter: bool,
    time: f32,
    root: &Transform,
    seed: u64,
) -> Transform {
    let moving = if hunter {
        view.hunter.moving
    } else {
        view.goat.moving
    };
    let feeding = !hunter && view.feeding;
    let alert = if hunter {
        view.clock >= wire::NIGHT
    } else {
        view.scared
    };
    let gait = if hunter {
        2.02
    } else if alert {
        2.53
    } else {
        1.65
    };
    let phase = time * gait;
    let beat = phase * TAU;
    let idle = if hunter { time * 0.78 + 1.83 } else { time };
    let breath = (idle * 2.17).sin();
    let rock = if moving {
        beat.sin()
    } else {
        0.55 * (idle * 1.29).sin()
    };
    let bob = if moving {
        -0.019 * (beat * 2.).cos()
    } else {
        0.007 * breath
    };
    let lean = if feeding {
        -0.145
    } else if hunter && alert {
        -0.084
    } else {
        0.
    };
    let body = Transform::from_xyz(rock * 0.022, 0.595 + bob, 0.)
        .with_rotation(Quat::from_rotation_x(lean) * Quat::from_rotation_z(rock * 0.033));
    match part {
        Part::Body => return body,
        Part::Tail => {
            let wag = if hunter {
                (time * 2.1).sin() * 0.27
            } else {
                (time * 4.3).sin() * 0.42
            };
            return Transform::from_translation(body.transform_point(F * -0.38 + Y * 0.097))
                .with_rotation(Quat::from_rotation_y(wag) * Quat::from_rotation_x(0.09 * rock));
        }
        Part::Leg { side, fore, joint } => {
            let hip = body.transform_point(X * (side * 0.128) + F * (fore * 0.258));
            let (travel, lift) = if moving {
                let reach = if hunter {
                    0.26
                } else if alert {
                    0.269
                } else {
                    0.258
                };
                step(phase + if side == fore { 0. } else { 0.5 }, reach, 0.122)
            } else {
                (side * 0.041 + fore * if feeding { 0.062 } else { 0. }, 0.)
            };
            let pad = if hunter { 0.065 } else { 0.05 };
            let stance = if !moving {
                0.278
            } else if hunter {
                0.356
            } else {
                0.325
            };
            let foot = X * (side * 0.14) + F * (fore * stance + travel) + Y * (pad + lift);
            return leg(
                root,
                joint,
                hip,
                foot,
                -F * fore + X * side * 0.24,
                LEG,
                seed,
            );
        }
        _ => {}
    }

    let search = if alert || moving || feeding {
        0.
    } else {
        0.43 * (idle * 0.95 + breath * 0.48).sin()
    };
    let tilt = if feeding {
        -0.67 + 0.038 * (time * 4.8).sin()
    } else if hunter {
        if alert { 0.12 } else { 0.43 }
    } else if alert {
        1.2
    } else {
        0.93
    } + 0.035 * breath;
    let neck = Transform::from_translation(body.transform_point(F * 0.215 + Y * 0.056))
        .with_rotation(Quat::from_rotation_y(search * 0.45) * Quat::from_rotation_x(tilt));
    let nod = if feeding {
        -0.68 + 0.05 * (time * 5.).cos()
    } else if moving {
        0.051 * (beat * 2. - 0.6).sin()
    } else {
        0.047 * breath
    };
    let head = Transform::from_translation(neck.transform_point(F * 0.38)).with_rotation(
        Quat::from_rotation_y(search)
            * Quat::from_rotation_x(nod)
            * Quat::from_rotation_z(-0.16 * search),
    );
    match part {
        Part::Neck => neck,
        Part::Head => head,
        Part::Ear(side) => {
            let twitch = (idle * 2.8 + side * 0.62).sin().max(0.).powi(12);
            let socket = X * (side * 0.125) + Y * if hunter { 0.101 } else { 0.077 } - F * 0.023;
            let fold = if alert && !hunter {
                -0.79
            } else {
                -0.31 * twitch
            };
            Transform::from_translation(head.transform_point(socket)).with_rotation(
                head.rotation
                    * Quat::from_rotation_y(side * fold)
                    * Quat::from_rotation_z(side * (0.08 * breath - 0.21 * twitch)),
            )
        }
        Part::Bell => {
            let swing = if moving {
                0.35 * (beat - 0.54).sin()
            } else {
                0.066 * breath
            };
            Transform::from_translation(neck.transform_point(F * 0.215 - Y * 0.148))
                .with_rotation(Quat::from_rotation_z(swing) * Quat::from_rotation_x(rock * 0.19))
        }
        _ => unreachable!(),
    }
}
