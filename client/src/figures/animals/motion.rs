//! Contact, attention and breathing share one history per replicated actor.
//! The authority owns what was sensed. A turn leads with the ears and muzzle,
//! while the shoulders turn under the planted feet. See goat orienting
//! responses in https://pmc.ncbi.nlm.nih.gov/articles/PMC6347058/ .
use super::*;

#[derive(Default)]
pub(in crate::figures) struct Motion {
    previous: Option<(u64, u32, f32)>,
    movement: Movement,
    stride: stride::Stride,
    body: Transform,
    head: Transform,
    neck: Transform,
    tail: Transform,
    bell: Transform,
    ears: [Transform; 2],
    jaw: Transform,
    alert: f32,
    feeding: f32,
    effort: f32,
    breathing: f32,
    chewing: f32,
    scan: f32,
    following_ground: f32,
}

#[derive(Default, Clone, Copy)]
pub(super) struct Movement {
    pub root: Transform,
    pub velocity: Vec3,
    pub turn: f32,
    pub dt: f32,
    pub reset: bool,
}

impl Movement {
    pub(super) fn speed(&self) -> f32 {
        (self.velocity.length() / self.root.scale.x).max(self.turn.abs() * 0.32)
    }

    fn sample(&mut self, actor: wire::Actor, hunter: bool, dt: f32, reset: bool) -> f32 {
        let target = at(actor.pos, actor.y);
        let facing = Quat::from_rotation_y(-actor.yaw);
        let old = self.root;
        self.reset = reset;
        self.dt = dt;
        if reset {
            self.root = Transform::from_translation(target)
                .with_rotation(facing)
                .with_scale(Vec3::splat(if hunter { 1.24 } else { 1. }));
            return 0.;
        }
        self.root.translation = old.translation.lerp(target, 1. - (-27. * dt).exp());
        self.root.rotation = old.rotation.slerp(facing, 1. - (-9. * dt).exp());
        let blend = 1. - (-16. * dt).exp();
        let speed = (self.root.translation - old.translation).with_y(0.) / dt;
        self.velocity = self.velocity.lerp(speed.clamp_length_max(3.6), blend);
        // The replicated heading can wrap at any time. Compare the two
        // facing axes so opposite quaternion signs describe the same turn.
        let yaw_delta = |from: Quat, to: Quat| {
            let axis = from.inverse() * (to * Z);
            axis.x.atan2(axis.z)
        };
        let rotation = yaw_delta(old.rotation, self.root.rotation);
        self.turn += ((rotation / dt).clamp(-4., 4.) - self.turn) * blend;
        yaw_delta(self.root.rotation, facing).clamp(-0.9, 0.9)
    }
}

impl Motion {
    pub(in crate::figures) fn update(
        &mut self,
        v: &wire::View,
        hunter: bool,
        time: f32,
        seed: u64,
    ) {
        let actor = if hunter { v.hunter } else { v.goat };
        if !actor.alive {
            self.previous = None;
            return;
        }
        let (last_seed, run, last) = self.previous.unwrap_or_default();
        let reset = self.previous.is_none()
            || last_seed != seed
            || run != v.run
            || !(0.0..0.25).contains(&(time - last))
            || self
                .movement
                .root
                .translation
                .distance_squared(at(actor.pos, actor.y))
                > 1.44;
        if !reset && time == last {
            return;
        }
        let dt = if reset { 0. } else { (time - last).max(0.0001) };
        if reset {
            *self = Self::default();
        }
        self.previous = Some((seed, v.run, time));
        let lead = self.movement.sample(actor, hunter, dt, reset);
        let root = self.movement.root;
        let speed = self.movement.speed();
        let blend = |rate: f32| if reset { 1. } else { 1. - (-rate * dt).exp() };
        let urgent = if hunter {
            v.clock >= wire::DUSK
        } else {
            v.scared
        };
        let eating = !hunter && v.feeding && v.apple.is_some() && !v.scared;
        let exertion = (speed / 2.45).min(1.);
        self.alert +=
            (u8::from(urgent) as f32 - self.alert) * blend(if urgent { 17. } else { 2.7 });
        self.feeding +=
            (u8::from(eating) as f32 - self.feeding) * blend(if eating { 6.4 } else { 12. });
        self.effort +=
            (exertion - self.effort) * blend(if exertion > self.effort { 3. } else { 0.7 });
        let alert = self.alert;
        let graze = self.feeding;
        let effort = self.effort;
        self.breathing = (self.breathing + dt * (2.06 + 3.7 * effort + 0.95 * alert)) % TAU;
        self.chewing = (self.chewing + dt * (8.7 + self.breathing.cos()) * graze) % TAU;
        let breath = (self.breathing + if hunter { 2.7 } else { 0. }).sin();
        let bite = graze * (0.5 - 0.5 * self.chewing.cos());
        // While ambling, investigate the ground with the nose. A turn in
        // place or a sudden change of attention lifts the head to orient.
        let pace = self.movement.velocity.length() / root.scale.x;
        let interest = (pace / 0.34).min(1.)
            * ((1.16 - pace) / 0.51).clamp(0., 1.)
            * (1. - lead.abs())
            * (1. - alert);
        self.following_ground += (interest - self.following_ground) * blend(4.);
        // Head motion follows the actor's actual attention vector rather than
        // inspecting remote players, hidden calls or client camera direction.
        self.scan += (lead - self.scan) * blend(23.);
        let search = self.scan + (1. - exertion) * (1. - graze) * 0.064 * breath;
        let stride = self
            .stride
            .advance(&self.movement, seed, if hunter { 0.065 } else { 0.05 });
        let slope = stride.pitch;
        let lean = slope - 0.12 * graze - if hunter { alert * 0.071 } else { 0. };
        let weight = stride.sway - self.movement.turn * 0.007;
        let level = 0.592 + stride.bob + 0.005 * breath - 0.047 * graze;
        let roll = stride.roll + weight * 0.85;
        let body = Transform::from_xyz(weight, level, 0.)
            .with_rotation(Quat::from_rotation_x(lean) * Quat::from_rotation_z(roll));
        self.body = root * body.with_scale(Vec3::new(1. + 0.015 * breath, 1. + 0.008 * breath, 1.));

        let anchor = body.transform_point(F * 0.215 + Y * 0.056);
        let mut tilt = if hunter {
            0.36 - alert * 0.34
        } else {
            0.84 + 0.37 * alert
        };
        tilt += slope * 0.72 + breath * 0.032 + stride.bob * 1.2;
        let inspect = self.following_ground * (0.91 + 0.09 * breath);
        tilt -= inspect * if hunter { 0.61 } else { 1.02 };
        let mut nod = 0.46 * slope + 0.035 * breath - stride.bob * 1.28 - 0.5 * inspect;
        if graze > 0.001 {
            let q = v.apple.unwrap_or(actor.pos);
            // The fruit rests 12 cm above the soil. Keep the lip on its
            // upper half so the chin and the swinging bell clear the ground.
            let rise = wire::region::height(seed, q.x, q.z) + 0.12 + 0.04 - root.translation.y;
            let d = (at(q, 0.) - root.translation)
                .with_y(0.)
                .length()
                .clamp(0.33, 0.62);
            let (neck, skull) = grazing(d + anchor.z, rise - anchor.y + 0.012 * bite);
            tilt += (neck - tilt) * graze;
            nod += (skull - nod) * graze;
        }
        let neck = Transform::from_translation(anchor)
            .with_rotation(Quat::from_rotation_y(0.47 * search) * Quat::from_rotation_x(tilt));
        self.neck = root * neck;
        let head = Transform::from_translation(neck.transform_point(F * 0.38)).with_rotation(
            Quat::from_rotation_y(search)
                * Quat::from_rotation_x(nod)
                * Quat::from_rotation_z(-0.13 * search + 0.023 * bite),
        );
        self.head = root * head;
        let gape = if hunter {
            effort * (0.11 + 0.06 * breath)
        } else {
            0.14 * bite
        };
        self.jaw = self.head
            * Transform::from_translation(HINGE.with_z(-HINGE.z)).with_rotation(
                Quat::from_rotation_x(-gape)
                    * Quat::from_rotation_y(0.066 * graze * self.chewing.sin()),
            );
        self.ears = SIDES.map(|side| {
            let socket = X * (side * 0.125) + Y * if hunter { 0.101 } else { 0.077 } - F * 0.023;
            let t = time * (1.82 + side * 0.27) + 0.72 * breath + side * 0.51;
            let flick = t.sin().max(0.).powi(26) * (1. - 0.75 * alert);
            let fold = if hunter { 0.14 * alert } else { -0.74 * alert };
            let turn = 0.54 * (lead - 0.55 * self.scan) + side * (fold - 0.48 * flick);
            self.head
                * Transform::from_translation(socket).with_rotation(
                    Quat::from_rotation_y(turn)
                        * Quat::from_rotation_z(
                            side * (0.042 * breath - 0.26 * flick - 0.11 * graze),
                        ),
                )
        });
        let tail_yaw =
            (-self.movement.turn * 0.17 - stride.sway * 3.8 + breath * 0.061).clamp(-0.62, 0.62);
        let drop = if hunter {
            0.27 * (1. - alert)
        } else {
            0.66 * alert + 0.11 * graze
        };
        self.tail = root
            * Transform::from_translation(body.transform_point(F * -0.38 + Y * 0.097))
                .with_rotation(
                    Quat::from_rotation_y(tail_yaw) * Quat::from_rotation_x(slope + drop),
                );
        self.bell = root
            * Transform::from_translation(neck.transform_point(F * 0.215 - Y * 0.148))
                .with_rotation(
                    Quat::from_rotation_z(-8. * weight + 0.043 * breath)
                        * Quat::from_rotation_x(stride.bob * 8.),
                );
    }

    pub(in crate::figures) fn pose(&self, part: Part) -> Option<Transform> {
        self.previous?;
        Some(match part {
            Part::Body => self.body,
            Part::Head => self.head,
            Part::Jaw => self.jaw,
            Part::Neck => self.neck,
            Part::Ear(side) => self.ears[usize::from(side > 0.)],
            Part::Tail => self.tail,
            Part::Bell => self.bell,
            Part::Leg { side, fore, joint } => self.stride.leg(self.body, joint, side, fore),
            _ => unreachable!(),
        })
    }
}

// Two-link solution from the shoulder to the fruit. The lip sits below
// the muzzle, so the skull needs a different angle from the second link.
fn grazing(forward: f32, rise: f32) -> (f32, f32) {
    let neck: f32 = 0.38;
    let nose = muzzle(false);
    let lip = (nose.y - 0.057).abs();
    let skull = nose.z.hypot(lip);
    let reach = rise.hypot(forward).max(0.01);
    let angle = ((neck * neck + reach * reach - skull * skull) / (2. * neck * reach))
        .clamp(-1., 1.)
        .acos();
    let tilt = (rise.atan2(forward) + angle).clamp(-1.12, 0.5);
    let nod = (rise - neck * tilt.sin()).atan2(forward - neck * tilt.cos()) + lip.atan2(nose.z);
    (tilt, nod.clamp(-1.76, 0.))
}
