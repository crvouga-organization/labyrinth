//! A palette of absolute transforms, evaluated once per resident. The
//! static surface and all blend weights remain on the GPU.
use super::*;
mod grip;
use grip::pair;

#[derive(Clone, Copy)]
pub(super) struct Frame {
    pub root: Transform,
    pub velocity: Vec3,
    pub turn: f32,
    pub phase: Option<f32>,
    pub dt: f32,
    pub reset: bool,
}

#[derive(Default)]
pub(super) struct ActorMotion {
    pub root: Transform,
    active: bool,
    velocity: Vec3,
    acceleration: Vec3,
    turn: f32,
    lead: f32,
    height: Option<f32>,
    gait: Option<f32>,
    job: Job,
    gesture: f32,
    pub(super) work: f32,
    wave: f32,
    shock: f32,
    rest: f32,
    wind: Vec3,
    load: f32,
    sling: f32,
    pub(super) feet: feet::Feet,
    glance: attention::Glance,
}

fn unwrap_phase(a: f32, b: f32, rate: f32) -> f32 {
    let gap = (b - a + 0.5).rem_euclid(1.) - 0.5;
    (a + rate * gap).rem_euclid(1.)
}

impl ActorMotion {
    pub fn sample(&mut self, r: &Resident, scale: f32, kg: f32, dt: f32) -> Frame {
        let pos = at(r.body.pos, r.body.y);
        let reset = !self.active || self.root.translation.distance_squared(pos) > 1.44;
        if reset {
            *self = Self::default();
        }
        let blend = |speed: f32| if reset { 1. } else { 1. - (-dt * speed).exp() };
        let d = dt.max(0.0001);
        let mut root = self.root;
        let facing = Quat::from_rotation_y(-r.body.yaw);
        root.translation = self.root.translation.lerp(pos, blend(21.));
        root.rotation = self.root.rotation.slerp(facing, blend(11.));
        root.scale = Vec3::splat(scale);
        self.lead = (root.rotation.inverse() * facing).to_scaled_axis().y;
        if !reset {
            let twist = (self.root.rotation.inverse() * root.rotation)
                .to_scaled_axis()
                .y
                / d;
            self.turn += (twist.clamp(-4., 4.) - self.turn) * blend(10.);
            let speed = (root.translation - self.root.translation).with_y(0.) / d;
            let last = self.velocity;
            self.velocity = last.lerp(speed.clamp_length_max(3.8), blend(12.));
            self.acceleration = self
                .acceleration
                .lerp(((self.velocity - last) / d).clamp_length_max(4.), blend(5.));
        }
        self.root = root;
        self.active = true;
        self.gait = if r.job == Job::Walk && r.body.moving {
            Some(unwrap_phase(
                self.gait.unwrap_or(r.phase),
                r.phase,
                blend(31.),
            ))
        } else {
            None
        };
        self.gesture = if r.job != self.job {
            r.phase
        } else {
            unwrap_phase(self.gesture, r.phase, blend(21.))
        };
        self.job = r.job;
        let rise = (self.gesture * PI).sin().max(0.);
        let u = rise * rise;
        self.work += (f32::from(r.job == Job::Tend) * u - self.work) * blend(12.);
        self.wave += (f32::from(r.job == Job::Greet) * (3.1 * u).min(1.) - self.wave) * blend(14.);
        self.shock +=
            (f32::from(r.job == Job::Startled) * rise.sqrt() * (1. - 0.78 * self.gesture)
                - self.shock)
                * blend(20.);
        self.rest += (f32::from(r.job == Job::Rest) - self.rest) * blend(4.);
        self.load += (kg - self.load) * blend(5.);
        // Workers bring the basket back up to receive provisions. An
        // interruption reverses this movement from the current hand pose.
        let empty = kg == 0. && r.job != Job::Tend;
        self.sling += (f32::from(empty) - self.sling) * blend(6.);
        Frame {
            root,
            velocity: self.velocity,
            turn: self.turn,
            phase: self.gait,
            dt,
            reset,
        }
    }

    pub fn observe(&mut self, r: &Resident, game: &Game, dt: f32) {
        self.glance
            .update(r, &self.root, &game.birds, &game.map, &game.view, dt);
        let gust = wire::gust(r.body.pos, game.view.tick as f32 / HZ as f32);
        let breeze =
            self.root.rotation.inverse() * (X * (0.43 + gust * 0.64) - self.velocity * 0.67);
        self.wind = self.wind.lerp(breeze, 1. - (-6. * dt).exp());
    }

    pub fn solve(
        &mut self,
        frame: Frame,
        rig: &Rig,
        seed: u64,
        time: f32,
        cargo: Option<Vec3>,
    ) -> [Transform; JOINTS] {
        let mut bones = [Transform::IDENTITY; JOINTS];
        let bind = |j: Joint| rig.pivots[j as usize];
        let feet = self.feet.advance(&frame, bind(ThighR).x, seed);
        let step = self.feet.support;
        let grade = self.feet.grade;
        let movement = (self.velocity.length() * 0.87).min(1.);
        let strain = (self.load / rig.mass_kg).clamp(0., 0.42);
        let ratio = (strain * 4.1).min(1.);
        let acceleration = self.root.rotation.inverse() * self.acceleration;
        let id = rig.index as f32;
        let idle = time * (1.19 + 18. / rig.mass_kg) + id * 2.398;
        let breathing = idle.sin() * (1. - 0.86 * movement);
        let turn = self.turn;
        let hip_yaw = 0.27 * (feet[0].translation.z - feet[1].translation.z);
        let hips = Quat::from_rotation_y(hip_yaw) * Quat::from_rotation_z(0.037 * step);
        // Move the hips behind the load so the combined centre of mass
        // stays over the stance foot. Heavy cargo deepens knee flexion.
        let mut pelvis = bind(Hip)
            + v(
                0.036 * step + 0.01 * breathing - 0.009 * acceleration.x + 0.009 * self.rest,
                -0.034 + 0.175 * self.feet.lift
                    - 0.038 * ratio
                    - 0.038 * self.work
                    - 0.031 * self.rest,
                0.28 * strain - 0.008 * acceleration.z + 0.048 * self.shock,
            );
        // A lower ankle shortens available vertical reach on an incline.
        // Keep a little knee flex even on the long, trailing side.
        for (i, [thigh, shin, boot]) in LEGS.into_iter().enumerate() {
            let reach = bind(thigh).distance(bind(shin)) + bind(shin).distance(bind(boot)) - 0.003;
            let socket = hips * (bind(thigh) - bind(Hip));
            let d = (pelvis + socket - feet[i].translation).with_y(0.);
            let rise = (reach * reach - d.length_squared()).max(0.).sqrt();
            pelvis.y = pelvis.y.min(feet[i].translation.y + rise - socket.y);
        }
        // An authority step can change ground level in a single tick.
        // Let the knees extend over the push-off, preserving reach.
        let mut height = frame.root.transform_point(pelvis).y;
        if let Some(last) = self.height {
            height = height.min(last + frame.dt * 1.21);
            pelvis.y = (height - frame.root.translation.y) / frame.root.scale.y;
        }
        self.height = Some(height);
        let hip = Transform::from_translation(pelvis).with_rotation(hips);
        bones[Hip as usize] = hip;
        for (i, leg) in LEGS.into_iter().enumerate() {
            let socket = hip.transform_point(bind(leg[0]) - bind(Hip));
            pair(
                &mut bones,
                rig,
                leg,
                socket,
                feet[i],
                v(SIDES[i] * 0.205, 0., -1.),
            );
        }
        // A heavier upper body shifts the resting balance forwards.
        let posture = -0.11 * (rig.mass_kg / (65. * rig.scale.powi(2)) - 1.);
        let lean = posture - 0.05 * movement - 0.37 * grade - 0.097 * ratio + 0.21 * self.shock
            - 0.286 * self.work
            - 0.084 * self.rest
            + 0.012 * acceleration.z;
        let yaw = 0.29 * self.lead - 0.45 * hip_yaw + 0.135 * self.work + 0.13 * self.glance.chin.x;
        let chest = Transform::from_translation(
            hip.transform_point(bind(Chest) - bind(Hip)) + Y * (0.004 * breathing),
        )
        .with_rotation(
            Quat::from_rotation_y(yaw)
                * Quat::from_rotation_x(lean)
                * Quat::from_rotation_z(-0.041 * step + 0.021 * turn * movement),
        );
        bones[Chest as usize] = chest;
        self.face(&mut bones, rig, chest, idle, breathing);
        self.neckerchief(&mut bones, rig, chest, step);
        self.carry(&mut bones, rig, chest, step, ratio, acceleration, cargo);
        bones
    }

    fn neckerchief(&self, bones: &mut [Transform; JOINTS], rig: &Rig, chest: Transform, step: f32) {
        let at = |j: Joint| rig.pivots[j as usize];
        let gust = self.wind.x;
        let drag = self.wind.z;
        let root = chest.transform_point(at(Scarf) - at(Chest));
        let twist = Quat::from_rotation_z(0.28 * gust - 0.046 * self.turn)
            * Quat::from_rotation_x(-0.13 * drag + 0.071 * step);
        bones[Scarf as usize] =
            Transform::from_translation(root).with_rotation(chest.rotation * twist);
        let tip = bones[Scarf as usize].transform_point(at(Tip) - at(Scarf));
        bones[Tip as usize] =
            Transform::from_translation(tip).with_rotation(chest.rotation * twist * twist);
    }

    fn face(
        &self,
        bones: &mut [Transform; JOINTS],
        rig: &Rig,
        chest: Transform,
        idle: f32,
        breath: f32,
    ) {
        let bind = |j: Joint| rig.pivots[j as usize];
        let head = chest.transform_point(bind(Head) - bind(Chest));
        let nod = (self.gesture * TAU * 2.).sin();
        let occupied = if rig.can_sling() { 1. - self.sling } else { 1. };
        let work = self.work * (1. - self.glance.weight);
        let glance =
            0.087 * (idle * 0.53 + 0.38 * (idle * 0.39).sin()).sin() * (1. - self.glance.weight);
        let pitch =
            0.031 * breath + 0.24 * self.shock + self.wave * (0.082 * nod - 0.143 * occupied)
                - 0.331 * work
                - 0.153 * self.rest
                + self.glance.chin.y;
        let yaw = (self.lead * 1.4 + self.glance.chin.x + glance + work * 0.18).clamp(-0.93, 0.93);
        let tilt = 0.037 * (2.47 * rig.index as f32).sin() + 0.096 * self.wave - 0.027 * self.turn;
        let face = Transform::from_translation(head).with_rotation(
            Quat::from_rotation_y(yaw) * Quat::from_rotation_x(pitch) * Quat::from_rotation_z(tilt),
        );
        bones[Head as usize] = face;
        let local = |joint: Joint| face * Transform::from_translation(bind(joint) - bind(Head));
        let blink = ((idle * 0.91 + 0.63 * (idle * 0.49).sin()).rem_euclid(TAU) - PI).abs() * 6.3;
        let open = ((blink.min(1.) * (1. - self.rest * 0.92))
            * (1. + self.shock * 0.28 - self.wave * 0.16))
            .max(0.018);
        bones[Blink as usize] = local(Blink).with_scale(v(1., open, 1.));
        for (i, side) in SIDES.into_iter().enumerate() {
            let brow = [BrowL, BrowR][i];
            let iris = [IrisL, IrisR][i];
            let look = self.glance.eyes - self.glance.chin;
            let x = (-0.017 * (look.x + self.lead) - 0.003 * glance).clamp(-0.007, 0.007);
            let y = (0.011 * look.y - 0.002 * work).clamp(-0.0035, 0.0035);
            bones[iris as usize] = local(iris)
                * Transform::from_xyz(x, y * open, -0.003 * (1. - open) + 0.46 * side * x)
                    .with_scale(v(1., open, 1.));
            let h =
                0.016 * self.shock + 0.006 * self.wave - 0.005 * work + 0.005 * self.glance.weight;
            bones[brow as usize] = local(brow)
                * Transform::from_xyz(0., h, 0.).with_rotation(Quat::from_rotation_z(
                    side * (0.09 * work - 0.173 * self.shock) + 0.046 * self.wave,
                ));
        }
        bones[Mouth as usize] = local(Mouth).with_scale(v(
            0.93 + 0.25 * self.wave - 0.22 * self.shock,
            0.75 + 0.97 * self.wave + 1.29 * self.shock,
            1.,
        ));
    }
}
