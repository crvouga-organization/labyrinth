use super::*;

const FRONT: Vec3 = Vec3::NEG_Z;

pub(super) fn pose(
    f: &Local,
    resident: &wire::Resident,
    time: f32,
    root: &Transform,
) -> Option<Transform> {
    use wire::Job::*;
    let trade = f.trade;
    let phase = resident.phase;
    let beat = phase * TAU;
    let (sine, cosine) = beat.sin_cos();
    let idle = time * (1.64 + f.index as f32 * 0.147) + f.index as f32 * 2.29;
    let walking = matches!(resident.job, Walk);
    let (swing, sway, bounce) = if walking {
        (cosine, sine * 0.031, -0.023 * (2. * beat).cos())
    } else {
        (0., (idle * 0.63).sin() * 0.015, idle.sin() * 0.008)
    };
    let cycle = 0.5 - 0.5 * cosine;
    let (work, wave, shock, rest) = match resident.job {
        Walk => (0., 0., 0., 0.),
        Tend => (cycle, 0., 0., 0.),
        Greet => (0., (cycle * 3.2).min(1.), 0., 0.),
        Startled => (
            0.,
            0.,
            (phase * PI).sin().max(0.).sqrt() * (1. - phase * 0.72),
            0.,
        ),
        Rest => (0., 0., 0., 1.),
    };
    let (stoop, bend, set) = match trade {
        Gardener => (0.036, 0.302, 0.009),
        Courier => (0.072, 0.149, 0.044),
        Potter => (0.184, 0.078, -0.03),
        Miller => (0.091, 0.194, -0.105),
    };
    let shift = sway - 0.035 * work + 0.032 * rest;
    let bob = bounce - 0.029 * work + 0.032 * shock - 0.032 * rest;
    let yaw = 0.144 * swing + 0.195 * work - 0.084 * wave;
    let lean = 0.28 * shock - stoop - bend * work - 0.064 * swing.abs() - 0.065 * rest;
    let body = Transform::from_xyz(shift, 0.85 + bob, shock * 0.071).with_rotation(
        Quat::from_rotation_x(lean)
            * Quat::from_rotation_y(yaw)
            * Quat::from_rotation_z(set - sway * 1.75 + work * 0.05),
    );

    match f.part {
        Part::Body => return Some(body),
        Part::Apron => {
            let seam = body.transform_point(v(0., 0.09, -0.225));
            return Some(Transform::from_translation(seam).with_rotation(
                body.rotation * Quat::from_rotation_x(0.153 + swing.abs() * 0.141 - lean),
            ));
        }
        Part::Hem => {
            let flare = walking && !matches!(trade, Miller);
            let pitch = if flare {
                0.199 + 0.041 * sine.abs()
            } else {
                0.055 + 0.063 * work + 0.072 * rest
            };
            let belt = Y * 0.058;
            let rotation = Quat::from_rotation_x(pitch) * Quat::from_rotation_z(-sway);
            return Some(
                Transform::from_translation(body.transform_point(belt) - rotation * belt)
                    .with_rotation(rotation)
                    .with_scale(v(1., 1., if flare { 1.135 } else { 1. })),
            );
        }
        Part::Leg(s, j) => return Some(step(f, phase, walking, root, body, s, j)),
        Part::Scarf => {
            let flutter = (idle * 2.1).sin() * 0.12 + 0.22 * swing;
            return Some(
                body * Transform::from_xyz(0.036, 0.43, 0.129).with_rotation(
                    Quat::from_rotation_x(0.09 + flutter + 0.28 * swing.abs())
                        * Quat::from_rotation_y(0.15 * (idle * 1.7).cos()),
                ),
            );
        }
        Part::Head | Part::Eyes | Part::Lids | Part::Brows | Part::Mouth => {
            let tilt = [-0.056, 0.095, -0.086, 0.031][f.index];
            let nod = 0.035 * idle.sin() + 0.086 * wave * (2. * beat).sin();
            let face = Transform::from_translation(body.transform_point(v(0., 0.694, -0.022)))
                .with_rotation(
                    Quat::from_rotation_y(0.113 * (idle * 0.72).sin() - 0.19 * work)
                        * Quat::from_rotation_x(
                            nod + shock * 0.264 + wave * 0.073 - work * 0.36 - rest * 0.266,
                        )
                        * Quat::from_rotation_z(tilt + sway + 0.12 * wave - 0.101 * shock),
                );
            let open = 1. + shock * 0.31 - wave * 0.16;
            let blink = ((idle * 0.87).rem_euclid(TAU) - PI).abs() * 7.4;
            let closed = rest > 0. || blink < 0.26;
            return Some(match f.part {
                Part::Lids if !closed => return None,
                Part::Eyes if closed => return None,
                Part::Eyes => face.with_scale(v(1., open * blink.min(1.), 1.)),
                Part::Brows => {
                    face * Transform::from_xyz(
                        0.,
                        0.057 + 0.026 * shock + 0.009 * wave - 0.012 * rest,
                        0.,
                    )
                }
                Part::Mouth => {
                    let (y, z) = if matches!(trade, Miller) {
                        (-0.128, -0.171)
                    } else {
                        (-0.098, -0.164)
                    };
                    face * Transform::from_xyz(0., y, z).with_scale(v(
                        0.85 + 0.25 * wave - shock * 0.51,
                        0.53 + 0.67 * wave + shock * 1.28 - rest * 0.32,
                        1.,
                    ))
                }
                _ => face,
            });
        }
        _ => {}
    }

    // Carrying hand, relative to the hip. The gardener tips the can, the courier
    // lifts the basket, the potter turns the glaze into the light and the miller
    // hefts a sack from the crook of the arm back onto the shoulder.
    let (palm, pitch, turn) = match trade {
        Gardener => (
            v(
                0.401 - 0.079 * work,
                0.062 + 0.063 * work,
                -0.234 - 0.219 * work + 0.093 * swing,
            ),
            -0.936 * work + 0.125 * swing,
            -0.087,
        ),
        Courier => (
            v(
                0.422 - 0.241 * work,
                0.1 + 0.117 * work,
                -0.157 - 0.294 * work + 0.124 * swing,
            ),
            swing * 0.19,
            0.108 * swing,
        ),
        Potter => (
            v(
                0.212 + 0.077 * wave,
                0.063 + 0.085 * work,
                -0.378 - 0.056 * work,
            ),
            -0.054 + 0.138 * work,
            sine * work * 0.51,
        ),
        Miller => (
            v(0.375, 0.444 + 0.095 * work, -0.168 - work * 0.039),
            0.081 - work * 0.22,
            0.,
        ),
    };
    let grip = body.transform_point(palm + v(0.057, 0.139, 0.066) * shock - Y * rest * 0.045);
    let load = Transform::from_translation(grip).with_rotation(
        Quat::from_rotation_y(yaw + turn)
            * Quat::from_rotation_x(pitch)
            * Quat::from_rotation_z(0.041 * swing + 0.178 * shock),
    );
    if let Part::Drop(i) = f.part {
        if work <= 0.64 {
            return None;
        }
        let nozzle = load.transform_point(v(1., 1., -1.) * goods::SPOUT);
        let t = (time * 2.43 + i as f32 / 6.).fract();
        let u = (work * 5. - 3.2).clamp(0., 1.);
        let fall = v(
            0.031 * (i as f32 - 2.5),
            -nozzle.y * t,
            -0.235 - 0.018 * i as f32,
        ) * t;
        return Some(
            Transform::from_translation(nozzle + fall)
                .with_scale(Vec3::splat(u * (1. - t * t).max(0.01))),
        );
    }
    let Part::Arm(s, j) = f.part else {
        return Some(load);
    };
    let shoulder = body.transform_point(v(s * trade.shoulder(), 0.374, 0.));
    let palm = if s > 0. {
        load
    } else {
        let idle_hand = v(-0.319, -0.097 + 0.09 * swing.abs(), -0.097 - swing * 0.241);
        let hand = match trade {
            Gardener => body.transform_point(idle_hand.lerp(v(-0.476, 0.117, 0.118), work)),
            Courier => body.transform_point(idle_hand.lerp(v(0.033, 0.241, -0.436), work)),
            Potter => load.transform_point(v(-0.294, 0.032 + 0.08 * work, -0.06 - 0.043 * work)),
            Miller => body.transform_point(idle_hand.lerp(v(-0.12, 0.593, -0.27), work)),
        };
        let hello = (beat * 2.).sin();
        let raised = body.transform_point(match trade {
            Gardener => v(-0.472 + 0.087 * hello, 0.662 + 0.05 * hello, -0.162),
            Courier => v(-0.419 + 0.132 * hello, 0.771 + 0.041 * hello, -0.086),
            Potter => v(-0.31 + 0.03 * hello, 0.464 + 0.043 * sine, -0.29),
            Miller => v(-0.535 + 0.043 * sine, 0.59 + 0.069 * hello, -0.196),
        });
        let recoil = body.transform_point(v(-0.415, 0.517, -0.326));
        let hand = hand.lerp(raised, wave).lerp(recoil, shock);
        let angle = match trade {
            Potter => 1.388,
            Courier => 2.921 - work * 1.16,
            Miller => 2.921 - work * 2.75,
            Gardener => 2.921,
        };
        Transform::from_translation(hand).with_rotation(
            Quat::from_rotation_z(wave * (0.24 - hello * 0.53) + shock * 0.546)
                * Quat::from_rotation_x(-angle * (1. - wave) * (1. - shock)),
        )
    };
    let pole = if s < 0. {
        v(-0.7 + 0.39 * wave, -0.91 - 1.14 * wave, 0.82 - 0.79 * wave)
    } else {
        v(0.76, -0.98, 0.62)
    };
    Some(limb(j, shoulder, palm, pole, ARM))
}

fn step(
    f: &Local,
    phase: f32,
    walking: bool,
    root: &Transform,
    body: Transform,
    s: f32,
    j: Joint,
) -> Transform {
    // Each village pace is metres per complete left/right cycle. Half the
    // cycle is planted, moving backward under the pelvis at walking speed.
    let pace = [1.10, 1.30, 0.96, 1.15][f.index] / root.scale.y;
    let t = (phase + if s > 0. { 0. } else { 0.5 }).fract() * 2.;
    let (travel, lift, pitch) = if !walking {
        (0.062 * s, 0., 0.)
    } else if t <= 1. {
        (pace * (0.25 - 0.5 * t), 0., 0.)
    } else {
        let u = t - 1.;
        let arc = (u * PI).sin();
        let pitch = -0.32 * (u * TAU).sin();
        (
            pace * (u * u * (1.5 - u) - 0.25),
            0.073 * arc * arc + 0.201 * (-pitch).max(0.) + 0.114 * pitch.max(0.),
            pitch,
        )
    };
    let mut foot = v(s * 0.127, 0.081 + lift, -travel);
    let z = -root.translation.z;
    let at_foot = z - (root.rotation * foot).z * root.scale.z;
    foot.y += (wire::height(at_foot) - wire::height(z)) / root.scale.y;
    let slope = (wire::height(at_foot + 0.1) - wire::height(at_foot - 0.1)) / 0.2;
    let boot = Transform::from_translation(foot).with_rotation(
        root.rotation.inverse()
            * Quat::from_rotation_x(slope.atan())
            * root.rotation
            * Quat::from_rotation_x(pitch)
            * Quat::from_rotation_y(-s * 0.073),
    );
    limb(
        j,
        body.transform_point(X * s * 0.112),
        boot,
        FRONT + X * s * 0.144,
        LEG,
    )
}

// Solve both links about the same pole and keep the wrist or ankle fixed.
// The mesh's long axis runs down from the proximal joint.
fn limb(j: Joint, start: Vec3, end: Transform, pole: Vec3, length: f32) -> Transform {
    if matches!(j, Joint::End) {
        return end;
    }
    let line = end.translation - start;
    let dir = line.normalize_or_zero();
    let bend = (pole - dir * pole.dot(dir)).normalize_or_zero();
    let middle = start
        + line * 0.5
        + bend
            * (length * length - line.length_squared() * 0.25)
                .max(0.)
                .sqrt();
    let (a, b) = if matches!(j, Joint::Upper) {
        (start, middle)
    } else {
        (middle, end.translation)
    };
    Transform::from_translation(a)
        .with_rotation(Quat::from_rotation_arc(-Y, (b - a).normalize()))
        .with_scale(v(1., a.distance(b) / length, 1.))
}
