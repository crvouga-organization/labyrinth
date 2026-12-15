use super::*;

mod stance;

const FRONT: Vec3 = Vec3::NEG_Z;

/// Keep the two feet and the last gesture per resident, never per mesh.
/// Leaving a job relaxes the old pose while the new one gathers weight.
#[derive(Default)]
pub(crate) struct Performance {
    pub(super) root: Transform,
    alive: bool,
    job: Job,
    gait: f32,
    walking: f32,
    stance: stance::Stance,
    crouch: f32,
    lead: f32,
    work: f32,
    wave: f32,
    shock: f32,
    rest: f32,
    gesture: f32,
    boots: [Boot; 2],
    glance: attention::Glance,
    wind: Vec3,
    field: f32,
    grain: f32,
}

impl Performance {
    pub(super) fn observe(&mut self, index: usize, game: &Game, dt: f32) {
        if !self.alive {
            return;
        }
        let r = &game.residents[index];
        // Use the measured cut, including mid-harvest joins. A folded empty
        // sack settles over the shoulder as the patch is gathered.
        let farm = wire::haven::site(game.map.seed).farm;
        self.field = ((3. - r.body.pos.dist(farm)) * 0.5).clamp(0., 1.);
        let trip = (r.body.pos.x.abs() / 16.).clamp(0., 1.);
        self.grain = 1. - (trip * game.view.crop as f32 / DAY as f32);
        self.glance
            .update(r, &self.root, &game.birds, &game.map, &game.view, dt);
        // Project the same travelling gust as the meadow into the coat's
        // frame. Cloth trails a turn and relaxes between gusts.
        let gust = wire::gust(r.body.pos, game.view.tick as f32 / HZ as f32);
        let breeze = self.root.rotation.inverse() * X * (0.42 + 0.58 * gust);
        self.wind = self.wind.lerp(breeze, 1. - (-8. * dt).exp());
    }

    pub(super) fn update(&mut self, index: usize, resident: &Resident, dt: f32, seed: u64) {
        use Job::*;
        let a = resident.body;
        if !a.alive || index != resident.id as usize {
            *self = Self::default();
            return;
        }
        let pos = at(a.pos, a.y);
        let reset = !self.alive || pos.distance_squared(self.root.translation) > 1.;
        if reset {
            *self = Self::default();
        }
        let blend = |rate: f32| if reset { 1. } else { 1. - (-rate * dt).exp() };
        let follow = blend(22.);
        let facing = Quat::from_rotation_y(-a.yaw);
        let prior = self.root.rotation;
        self.root.translation = self.root.translation.lerp(pos, follow);
        self.root.rotation = prior.slerp(facing, blend(10.));
        self.root.scale = Vec3::splat([0.946, 1.012, 0.919, 1.082][index]);
        // The eyes find the speaker before the shoulders finish turning.
        self.lead = (self.root.rotation.inverse() * facing).to_scaled_axis().y;
        let walk = resident.job == Walk && a.moving;
        if walk {
            let delta = (resident.phase - self.gait + 0.5).rem_euclid(1.) - 0.5;
            self.gait = if reset || self.walking < 0.1 {
                resident.phase
            } else {
                (self.gait + delta * follow).rem_euclid(1.)
            };
        }
        self.walking += (f32::from(walk) - self.walking) * blend(12.);
        if walk {
            for (boot, side) in self.boots.iter_mut().zip(SIDES) {
                let last = boot.pose;
                boot.step(index, &self.root, side, self.gait, self.walking, seed);
                // Unwind the last stance into the first stride. A recovery
                // step can still be airborne when we start walking again.
                if self.walking < 0.85 {
                    boot.pose.translation =
                        last.translation.lerp(boot.pose.translation, self.walking);
                    boot.pose.rotation = last.rotation.slerp(boot.pose.rotation, self.walking);
                }
            }
            self.stance.remember(&self.root, &self.boots);
        } else {
            self.stance
                .settle(&self.root, &mut self.boots, dt, reset, seed);
        }
        // Let the pelvis follow the lower ankle on a bank. Leave room for
        // the natural dip at heel strike and damp changes over paving edges.
        let mut drop = 0_f32;
        for boot in &self.boots {
            let q = boot.pose.translation;
            let reach = ((2. * LEG).powi(2) - q.z * q.z).max(0.).sqrt();
            drop = drop.max(0.829 - q.y - reach);
        }
        self.crouch += (drop.min(0.115) - self.crouch) * blend(20.);

        let phase = resident.phase;
        if !matches!(resident.job, Walk | Rest) {
            self.gesture = if reset || self.job != resident.job {
                phase
            } else {
                let delta = (phase - self.gesture + 0.5).rem_euclid(1.) - 0.5;
                (self.gesture + delta * follow).rem_euclid(1.)
            };
        }
        let cycle = 0.5 - 0.5 * (phase * TAU).cos();
        let shock = (phase * PI).sin().max(0.).sqrt() * (1. - phase * 0.72);
        let ease = blend(13.);
        self.work += (f32::from(resident.job == Tend) * cycle - self.work) * ease;
        self.wave += (f32::from(resident.job == Greet) * (cycle * 3.2).min(1.) - self.wave) * ease;
        self.shock += (f32::from(resident.job == Startled) * shock - self.shock) * blend(22.);
        self.rest += (f32::from(resident.job == Rest) - self.rest) * blend(5.);
        self.job = resident.job;
        self.alive = true;
    }
}

pub(super) fn pose(f: &Local, actor: &Performance, time: f32) -> Option<Transform> {
    if !actor.alive {
        return None;
    }
    let trade = f.trade;
    let beat = actor.gesture * TAU;
    let sine = beat.sin();
    let idle = time * (1.64 + f.index as f32 * 0.147) + f.index as f32 * 2.29;
    let walking = actor.walking;
    let stride = actor.gait * TAU;
    let swing = stride.cos() * walking;
    let sway = (idle * 0.63).sin() * 0.015 * (1. - walking)
        + stride.sin() * 0.031 * walking
        + 0.032 * actor.stance.support;
    let bounce = idle.sin() * 0.008 * (1. - walking)
        - (2. * stride).cos() * 0.023 * walking
        - 0.018 * actor.stance.support.abs();
    let (work, wave, shock, rest) = (actor.work, actor.wave, actor.shock, actor.rest);
    let (stoop, bend, set) = match trade {
        Gardener => (0.036, 0.302, 0.009),
        Courier => (0.072, 0.149, 0.044),
        Potter => (0.184, 0.078, -0.03),
        Miller => (
            0.042 + actor.grain * 0.049,
            0.194 + 0.13 * actor.field,
            -0.04 - 0.065 * actor.grain,
        ),
    };
    let shift = sway - 0.035 * work + 0.032 * rest;
    let bob = bounce - 0.029 * work + 0.032 * shock - 0.032 * rest - actor.crouch;
    let attention = &actor.glance;
    let yaw =
        0.144 * swing + 0.195 * work - 0.084 * wave + actor.lead * 0.43 + 0.15 * attention.chin.x;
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
                body.rotation
                    * Quat::from_rotation_x(0.153 + swing.abs() * 0.141 - lean)
                    * Quat::from_rotation_z(0.075 * actor.wind.x),
            ));
        }
        Part::Hem => {
            let flare = if matches!(trade, Miller) { 0. } else { walking };
            let pitch =
                0.055 + (0.144 + 0.041 * stride.sin().abs()) * flare + 0.063 * work + 0.072 * rest;
            let belt = Y * 0.058;
            let rotation = Quat::from_rotation_x(pitch - 0.049 * actor.wind.z)
                * Quat::from_rotation_z(-sway + 0.059 * actor.wind.x);
            return Some(
                Transform::from_translation(body.transform_point(belt) - rotation * belt)
                    .with_rotation(rotation)
                    .with_scale(v(1., 1., 1. + 0.135 * flare)),
            );
        }
        Part::Leg(s, j) => {
            return Some(limb(
                j,
                body.transform_point(X * s * 0.112),
                actor.boots[usize::from(s > 0.)].pose,
                FRONT + X * s * 0.144,
                LEG,
            ));
        }
        Part::Scarf => {
            let flutter = 0.094 * stride.sin() * walking - 0.22 * actor.wind.z;
            return Some(
                body * Transform::from_xyz(0.036, 0.43, 0.129).with_rotation(
                    Quat::from_rotation_x(-0.12 + flutter - 0.41 * walking)
                        * Quat::from_rotation_y(-0.27 * swing - 0.48 * actor.lead)
                        * Quat::from_rotation_z(0.43 * actor.wind.x),
                ),
            );
        }
        Part::Head | Part::Eyes | Part::Iris(_) | Part::Lids | Part::Brows | Part::Mouth => {
            let tilt = [-0.056, 0.095, -0.086, 0.031][f.index];
            let nod = 0.035 * idle.sin() + 0.086 * wave * (2. * beat).sin();
            let glance = (idle * 0.72 + 0.43 * (idle * 0.31).sin()).sin();
            // Look along the whole flower bed as the can tips. The chin
            // stays clear of the high collar even at the bottom of the pour.
            let (look, dip) = match trade {
                Gardener => (0.61 + 0.14 * (idle * 0.63).sin(), 0.182),
                Miller => (-0.19, 0.36 + 0.21 * actor.field),
                _ => (-0.19, 0.36),
            };
            let task = 1. - attention.weight;
            let gaze = 1.65 * actor.lead
                + (0.13 * glance * (1. - wave) + look * work) * task
                + attention.chin.x;
            let face = Transform::from_translation(body.transform_point(v(0., 0.694, -0.022)))
                .with_rotation(
                    Quat::from_rotation_y(gaze.clamp(-0.79, 0.79))
                        * Quat::from_rotation_x(
                            nod + shock * 0.264 + wave * 0.073 - work * dip * task - rest * 0.266
                                + attention.chin.y,
                        )
                        * Quat::from_rotation_z(tilt + sway + 0.12 * wave - 0.101 * shock),
                );
            let open = 1. + shock * 0.31 - wave * 0.16 + 0.13 * attention.weight;
            let blink =
                ((idle * 0.87 + 0.42 * (idle * 0.43).sin()).rem_euclid(TAU) - PI).abs() * 7.4;
            let closed = rest > 0.55 || blink < 0.26;
            return Some(match f.part {
                Part::Lids if !closed => return None,
                Part::Eyes | Part::Iris(_) if closed => return None,
                Part::Eyes => face.with_scale(v(1., open * blink.min(1.), 1.)),
                Part::Iris(side) => {
                    let delta = attention.eyes - attention.chin;
                    let x = (-0.033 * (delta.x + actor.lead)).clamp(-0.009, 0.009);
                    let y = (0.014 * delta.y - 0.0035 * work * task).clamp(-0.003, 0.003);
                    face.with_scale(v(1., open * blink.min(1.), 1.))
                        * Transform::from_xyz(x, y, side * x * 0.54)
                }
                Part::Brows => {
                    face * Transform::from_xyz(
                        0.,
                        0.052 + 0.026 * shock + 0.009 * wave - 0.012 * rest
                            + 0.011 * attention.weight,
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
                0.391 - 0.204 * work + 0.018 * swing,
                0.128 + 0.092 * work + 0.024 * swing.abs(),
                -0.201 - 0.229 * work + 0.084 * swing,
            ),
            swing * 0.11 + 0.05 * walking * stride.sin(),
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
        if matches!(trade, Miller) {
            let fill = actor.grain;
            return Some(load.with_scale(v(
                0.42 + 0.58 * fill,
                0.32 + 0.68 * fill,
                0.76 + 0.24 * fill,
            )));
        }
        return Some(load);
    };
    let shoulder = body.transform_point(v(s * trade.shoulder(), 0.374, 0.));
    let palm = if s > 0. {
        load
    } else {
        let idle_hand = v(-0.319, -0.097 + 0.09 * swing.abs(), -0.097 - swing * 0.241);
        let hand = match trade {
            Gardener => body.transform_point(idle_hand.lerp(v(-0.476, 0.117, 0.118), work)),
            Courier => {
                let free = v(-0.293, -0.041 + 0.09 * swing.abs(), -0.161 - swing * 0.168);
                body.transform_point(free.lerp(v(0.024, 0.232, -0.42), work))
            }
            Potter => load.transform_point(v(-0.294, 0.032 + 0.08 * work, -0.06 - 0.043 * work)),
            Miller => {
                let reach = v(-0.12, 0.593, -0.27).lerp(v(-0.164, 0.19, -0.43), actor.field);
                body.transform_point(idle_hand.lerp(reach, work))
            }
        };
        let hello = (beat * 2.).sin();
        let raised = body.transform_point(match trade {
            Gardener => v(-0.472 + 0.087 * hello, 0.662 + 0.05 * hello, -0.162),
            Courier => v(-0.361 + 0.076 * hello, 0.653 + 0.028 * hello, -0.216),
            Potter => v(-0.31 + 0.03 * hello, 0.464 + 0.043 * sine, -0.29),
            Miller => v(-0.535 + 0.043 * sine, 0.59 + 0.069 * hello, -0.196),
        });
        let recoil = body.transform_point(v(-0.415, 0.517, -0.326));
        let mut hand = hand.lerp(raised, wave);
        if matches!(trade, Courier) {
            // Travel in a shallow arc around the jacket, wrist leading.
            hand += body.rotation * v(-0.085, 0., -0.12) * (4. * wave * (1. - wave));
        }
        let hand = hand.lerp(recoil, shock);
        let angle = match trade {
            Potter => 1.388,
            Courier => 2.64 - work * 1.04 - 0.25 * swing,
            Miller => 2.921 - work * 2.75,
            Gardener => 2.921,
        };
        Transform::from_translation(hand).with_rotation(
            Quat::from_rotation_z(wave * (0.24 - hello * 0.53) + shock * 0.546)
                * Quat::from_rotation_x(-angle * (1. - wave) * (1. - shock)),
        )
    };
    let pole = match (trade, s < 0.) {
        (Courier, true) => body.rotation * v(-0.51 - 0.51 * wave, -0.96, 0.72 - 0.87 * wave),
        (Courier, false) => body.rotation * v(0.28, -0.95, 0.61),
        (_, true) => v(-0.7 + 0.39 * wave, -0.91 - 1.14 * wave, 0.82 - 0.79 * wave),
        (_, false) => v(0.76, -0.98, 0.62),
    };
    Some(limb(j, shoulder, palm, pole, ARM))
}

#[derive(Default)]
struct Boot {
    anchor: Option<Vec3>,
    pose: Transform,
    lift: f32,
}

impl Boot {
    fn step(&mut self, index: usize, root: &Transform, side: f32, gait: f32, walk: f32, seed: u64) {
        // Half the cycle is planted. Pin that contact in world space through
        // bends and let it go smoothly as the heel lifts into the next step.
        let pace = [1.10, 1.30, 0.96, 1.15][index] / root.scale.y;
        let t = (gait + if side > 0. { 0. } else { 0.5 }).fract() * 2.;
        let u = (t - 1.).max(0.);
        let stride = if t <= 1. {
            0.25 - 0.5 * t
        } else {
            u * u * (1.5 - u) - 0.25
        };
        let travel = 0.062 * side * (1. - walk) + pace * stride * walk;
        let pitch = -0.32 * (u * TAU).sin() * walk;
        let lift = 0.073 * walk * (u * PI).sin().powi(2)
            + 0.201 * (-pitch).max(0.)
            + 0.114 * pitch.max(0.);
        let mut foot = v(side * 0.127, 0.081 + lift, -travel);
        if t <= 1.3 && walk > 0.8 {
            let pin = self
                .anchor
                .get_or_insert_with(|| root.transform_point(foot));
            let local = root.rotation.inverse() * (*pin - root.translation) / root.scale;
            let lock = ((walk - 0.8) * 5.).min(1.) * (1. - u / 0.3);
            // A sudden change of direction can put the last contact beyond
            // the leg's reach. Release it before the knee overextends.
            foot += (local.with_y(foot.y) - foot).clamp_length_max(0.085) * lock;
        } else {
            self.anchor = None;
        }
        self.lift = lift;
        self.pose = crate::figures::plant(root, foot, seed);
        self.pose.rotation *= Quat::from_rotation_x(pitch) * Quat::from_rotation_y(-side * 0.073);
    }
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
