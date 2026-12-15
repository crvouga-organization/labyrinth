use super::*;

const LEG: f32 = 0.398;
const ARM: f32 = 0.305;

pub(super) fn paint(b: &mut Paint, i: usize, part: Part) {
    let (cloth, scarf, skin, hair) = [
        (JADE, GOLD, 0xa85839, 0x382136),
        (0xcc4932, CREAM, 0xe49561, DARK),
        (0xd89432, BLUE, 0x84402c, INK),
        (0x405582, 0xf27b45, 0xfbb681, 0x944531),
    ][i];
    let shade = tint(cloth, 0.68);
    let zero = Vec3::ZERO;
    match part {
        Part::Body => {
            carve(
                b,
                zero,
                Y,
                &[
                    (-0.139, 0., 0.24, 0.18, GOLD),
                    (-0.116, 0., 0.242, 0.183, shade),
                    (0.087, 0., 0.184, 0.139, cloth),
                    (0.363, 0.008, 0.245, 0.164, cloth),
                    (0.456, 0.003, 0.195, 0.149, shade),
                    (0.515, 0., 0.092, 0.086, shade),
                ],
            );
            // Wide belt, off-centre purse and brass clasp.
            carve(
                b,
                zero,
                Y,
                &[
                    (0.038, 0., 0.211, 0.166, DARK),
                    (0.108, 0., 0.204, 0.16, DARK),
                ],
            );
            b.block(v(0., 0.074, 0.159), v(0.085, 0.056, 0.023), GOLD);
            b.oval(v(-0.167, 0.022, 0.109), v(0.1, 0.103, 0.068), WOOD, 7);
            b.beam(v(0.149, 0.442, 0.105), v(-0.146, 0.093, 0.132), 0.057, WOOD);
            // A rolled blanket lashed across the pack.
            let pack = -Z * 0.203;
            carve(
                b,
                pack,
                Y,
                &[
                    (-0.015, 0., 0.151, 0.084, DARK),
                    (0.038, 0., 0.193, 0.108, WOOD),
                    (0.253, 0., 0.193, 0.111, COPPER),
                    (0.317, 0., 0.154, 0.098, COPPER),
                ],
            );
            let roll = pack + Y * 0.384 - Z * 0.033;
            b.spar(roll - X * 0.282, roll + X * 0.282, 0.099, 0.099, scarf, 10);
            for s in SIDES {
                let strap = roll + X * s * 0.129;
                b.spar(strap - X * 0.02, strap + X * 0.02, 0.106, 0.106, DARK, 9);
                b.beam(
                    strap - Z * 0.083,
                    strap - Z * 0.065 - Y * 0.376,
                    0.039,
                    DARK,
                );
                b.block(strap - Z * 0.091 - Y * 0.218, v(0.052, 0.055, 0.023), GOLD);
                b.spar(
                    roll + X * s * 0.28,
                    roll + X * s * 0.287,
                    0.054,
                    0.052,
                    tint(scarf, 0.65),
                    9,
                );
            }
            // Turned scarf and broken-sun fastener.
            carve(
                b,
                zero,
                Y,
                &[
                    (0.352, 0.016, 0.279, 0.191, tint(scarf, 0.76)),
                    (0.396, 0.012, 0.262, 0.195, scarf),
                    (0.505, 0., 0.164, 0.158, scarf),
                    (0.545, 0., 0.14, 0.139, scarf),
                ],
            );
            let pin = v(0., 0.358, 0.212);
            b.spar(pin - Z * 0.031, pin, 0.077, 0.071, BLUE, 10);
            b.band(pin + Z * 0.003, X, Y, 0.035, 0.049, -1., PI + 1., GOLD);
            b.oval(pin, Vec3::splat(0.024), GOLD, 6);
        }
        Part::Head => {
            carve(
                b,
                zero,
                Y,
                &[
                    (-0.159, 0.041, 0.093, 0.086, skin),
                    (-0.071, 0.016, 0.154, 0.147, skin),
                    (0.068, 0., 0.168, 0.165, skin),
                    (0.143, 0., 0.129, 0.115, skin),
                ],
            );
            b.oval(-Z * 0.072, v(0.177, 0.169, 0.132), hair, 9);
            for s in SIDES {
                b.oval(v(s * 0.151, -0.035, 0.006), v(0.044, 0.053, 0.041), skin, 7);
                b.oval(v(s * 0.129, 0.062, 0.064), v(0.046, 0.09, 0.066), hair, 7);
                let eye = v(s * 0.065, -0.012, 0.151);
                b.oval(eye, v(0.02, 0.029, 0.016), INK, 7);
                b.oval(eye + v(-0.004, 0.009, 0.013), Vec3::splat(0.007), CREAM, 5);
                b.beam(
                    eye + v(s * 0.024, 0.062, -0.013),
                    eye + v(-s * 0.022, 0.052, 0.008),
                    0.016,
                    hair,
                );
                b.beam(
                    v(0., -0.105, 0.149),
                    v(s * 0.035, -0.097, 0.149),
                    0.009,
                    DARK,
                );
            }
            b.oval(
                v(0., -0.053, 0.16),
                v(0.027, 0.026, 0.029),
                tint(skin, 0.86),
                6,
            );
            carve(
                b,
                zero,
                Y,
                &[
                    (0.091, 0.01, 0.208, 0.221, shade),
                    (0.122, 0.006, 0.216, 0.225, cloth),
                    (0.156, -0.005, 0.184, 0.186, cloth),
                    (0.212, -0.047, 0.163, 0.166, cloth),
                    (0.259, -0.092, 0.084, 0.092, cloth),
                ],
            );
            let side = SIDES[i % 2];
            let sprig = v(side * 0.164, 0.111, 0.066);
            b.oval(sprig, Vec3::splat(0.041), GOLD, 6);
            petal(
                b,
                sprig,
                sprig + v(side * 0.128, 0.219, -0.143),
                v(0.056, -side * 0.026, 0.),
                Z * 0.034,
                scarf,
            );
        }
        Part::Leg { joint, .. } => match joint {
            Joint::Upper => {
                b.spar(zero, -Y * LEG, 0.117, 0.091, BLUE, 8);
                b.oval(-Y * LEG, Vec3::splat(0.094), BLUE, 8);
            }
            Joint::Lower => {
                b.spar(zero, -Y * 0.158, 0.088, 0.078, BLUE, 8);
                b.spar(-Y * 0.11, -Y * LEG, 0.094, 0.066, DARK, 8);
                b.spar(-Y * 0.097, -Y * 0.157, 0.102, 0.098, WOOD, 8);
            }
            Joint::End => {
                carve(
                    b,
                    zero,
                    Y,
                    &[
                        (-0.083, 0.054, 0.108, 0.167, INK),
                        (-0.047, 0.054, 0.108, 0.167, WOOD),
                        (0.014, 0.041, 0.104, 0.149, DARK),
                        (0.076, -0.005, 0.068, 0.073, DARK),
                    ],
                );
            }
        },
        Part::Arm(side, joint) => match joint {
            Joint::Upper => {
                b.oval(zero, Vec3::splat(0.112), cloth, 8);
                b.spar(zero, -Y * ARM, 0.116, 0.073, cloth, 8);
                b.oval(-Y * ARM, Vec3::splat(0.079), shade, 7);
            }
            Joint::Lower => {
                b.spar(zero, -Y * 0.136, 0.078, 0.091, CREAM, 8);
                b.spar(-Y * 0.103, -Y * ARM, 0.085, 0.052, DARK, 8);
                b.spar(-Y * 0.213, -Y * 0.241, 0.075, 0.071, GOLD, 8);
            }
            Joint::End => {
                b.oval(zero, v(0.069, 0.082, 0.085), WOOD, 7);
                b.oval(
                    v(-side * 0.051, 0.025, 0.036),
                    v(0.036, 0.048, 0.041),
                    COPPER,
                    6,
                );
            }
        },
        Part::Fruit => {
            b.oval(zero, v(0.113, 0.108, 0.108), ROSE, 9);
            b.spar(Y * 0.084, Y * 0.147 + X * 0.018, 0.012, 0.009, DARK, 5);
            petal(
                b,
                Y * 0.121,
                v(-0.102, 0.159, 0.),
                Z * 0.043,
                Y * 0.018,
                LEAF,
            );
        }
        Part::Strap(_) => b.spar(zero, -Y, 0.018, 0.018, 0xda9642, 6),
        _ => unreachable!(),
    }
}

pub(super) fn pose(
    part: Part,
    view: &wire::View,
    i: usize,
    time: f32,
    root: &Transform,
    seed: u64,
) -> Option<Transform> {
    let player = view.players[i];
    let resting = player.life != Life::Awake;
    let pulling = !resting && view.holder == Some(i as u8);
    let carrying = !resting && !pulling && player.slots[player.selected as usize];
    let moving = player.body.moving && !resting;
    let phase = time * if pulling { 1.5 } else { 2.1 } + i as f32 * 0.31;
    let beat = phase * TAU;
    let idle = time * (1.62 + i as f32 * 0.112) + i as f32 * 2.41;
    let shift = if moving {
        beat.sin() * 0.035
    } else {
        0.022 * (idle * 0.66).sin()
    };
    let bob = if moving {
        -(beat * 2.).cos() * 0.028
    } else {
        0.009 * idle.sin()
    };
    let lean = if resting {
        -0.62
    } else if pulling {
        -0.28
    } else if moving {
        -0.16
    } else {
        -0.023
    };
    let height = if resting { 0.219 } else { 0.858 };
    let twist = if moving && !pulling {
        beat.cos() * 0.14
    } else {
        0.
    };
    let body = Transform::from_xyz(shift, height + bob, 0.).with_rotation(
        Quat::from_rotation_x(lean)
            * Quat::from_rotation_y(twist)
            * Quat::from_rotation_z(-shift * 1.8),
    );
    let shoulder = |side| body.transform_point(X * (side * 0.236) + Y * 0.38);
    let grip = |side: f32| {
        let barrel = at(view.barrel.pos, view.barrel.y + 0.86);
        let center = root.rotation.inverse() * (barrel - root.translation);
        let toward = (center * v(1., 0., 1.)).normalize_or_zero();
        center - toward * 0.288 + toward.cross(Y) * (side * 0.204)
    };
    let hand = |side: f32| {
        let at_side = X * (side * 0.308);
        if resting {
            at_side + F * 0.38 + Y * 0.097
        } else if pulling {
            let start = shoulder(side);
            start + (grip(side) - start).clamp_length_max(0.59)
        } else if carrying && side > 0. {
            at_side + F * 0.422 + Y * (1.074 + bob)
        } else {
            let swing = if moving { side * beat.cos() * 0.32 } else { 0. };
            at_side + F * (0.11 - swing) + Y * (0.698 + bob + swing.abs() * 0.4)
        }
    };
    Some(match part {
        Part::Body => body,
        Part::Head => {
            let pitch = if resting {
                -0.85
            } else {
                player.pitch.clamp(-0.76, 0.71)
            };
            let roll = if player.life == Life::Asleep {
                0.43
            } else {
                shift * 1.3
            };
            Transform::from_translation(body.transform_point(Y * 0.72 + F * 0.021))
                .with_rotation(Quat::from_rotation_x(pitch) * Quat::from_rotation_z(roll))
        }
        Part::Arm(side, joint) => limb(
            joint,
            shoulder(side),
            hand(side),
            X * side * 0.36 - F - Y,
            ARM,
        ),
        Part::Strap(side) => {
            if !pulling || hand(side).distance(grip(side)) < 0.045 {
                return None;
            }
            segment(hand(side), grip(side), 1.)
        }
        Part::Fruit if carrying => Transform::from_translation(hand(1.) + Y * 0.128),
        Part::Fruit => return None,
        Part::Leg { side, joint, .. } => {
            let hip = body.transform_point(X * (side * 0.113));
            let (travel, lift) = if moving {
                step(
                    phase + if side > 0. { 0. } else { 0.5 },
                    if pulling { 0.39 } else { 0.475 },
                    0.18,
                )
            } else if resting {
                (0.615 + side * 0.086, 0.)
            } else {
                (0.055 * side, 0.)
            };
            let foot = X * (side * 0.131) + F * travel + Y * (0.083 + lift);
            leg(root, joint, hip, foot, F + X * (side * 0.11), LEG, seed)
        }
        _ => unreachable!(),
    })
}
