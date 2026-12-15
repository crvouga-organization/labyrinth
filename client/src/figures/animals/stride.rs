//! World-space footplants following Kovar, Schreiner & Gleicher (2002).
//! A stance is a contact constraint. Only a swinging toe chases a prediction.
//! https://research.cs.wisc.edu/graphics/Papers/Gleicher/Mocap/cleanup.pdf
use super::*;

#[derive(Default)]
pub(super) struct Stride {
    feet: [Foot; 4],
    phase: f32,
    walking: f32,
}

#[derive(Default, Clone, Copy)]
struct Foot {
    contact: Transform,
    swing: Option<(f32, f32)>, // elapsed and duration in seconds
    pose: Transform,
}

pub(super) struct Support {
    pub pitch: f32,
    pub roll: f32,
    pub bob: f32,
    pub sway: f32,
}

fn rest(side: f32, fore: f32) -> Vec3 {
    X * (side * 0.14) + F * (0.29 * fore + 0.021 * side)
}

fn place(root: Transform, point: Vec3, pad: f32, seed: u64) -> Transform {
    let foot = root.rotation.inverse() * (point - root.translation) / root.scale;
    root * plant(&root, foot.with_y(pad), seed)
}

impl Stride {
    pub(super) fn advance(&mut self, motion: &Movement, seed: u64, pad: f32) -> Support {
        let Movement {
            root,
            velocity,
            turn,
            dt,
            reset,
        } = *motion;
        let speed = motion.speed();
        // Dogs go from a lateral sequence at a walk to diagonal pairs at a trot.
        // https://pmc.ncbi.nlm.nih.gov/articles/PMC4517757/
        // Goat contacts occupy about 60% and 40% of each cycle respectively.
        // https://pmc.ncbi.nlm.nih.gov/articles/PMC2702455/
        let trot = ((speed - 1.0) / 1.15).clamp(0., 1.);
        let duty = 0.62 - 0.21 * trot;
        // When setting out, all four feet start underneath the animal.
        // Shorter opening steps establish the stagger between legs.
        let start = (1. - self.walking / 0.36).max(0.);
        let hz = (speed / (0.49 + 0.28 * speed) + start * 1.45).clamp(0.91, 2.85);
        let step = if speed > 0.06 { hz * dt } else { 0. };
        if step > 0. && self.walking == 0. {
            self.phase = 1. - step * 0.5;
        }
        self.walking = if step > 0. { self.walking + dt } else { 0. };
        self.phase = (self.phase + step).fract();
        // Even when a sudden acceleration puts several feet behind the
        // body at once, a walker cannot take off on all four feet.
        let mut airborne = self.feet.iter().filter(|foot| foot.swing.is_some()).count();
        let mut pitch = 0.;
        let mut roll = 0.;
        let mut sway = 0.;
        for (i, toe) in self.feet.iter_mut().enumerate() {
            let side = SIDES[i % 2];
            let fore = SIDES[i / 2];
            let neutral = rest(side, fore);
            let home = root.transform_point(neutral);
            if reset {
                toe.contact = place(root, home, pad, seed);
                toe.pose = toe.contact;
            }
            let offset =
                if fore < 0. { 0. } else { 0.25 + 0.25 * trot } + if side < 0. { 0. } else { 0.5 };
            let due = (self.phase - offset).rem_euclid(1.) < step;
            let gap = (home - toe.contact.translation).with_y(0.).length() / root.scale.x;
            // Start a short catch-up step if a turn takes a stationary foot
            // out of reach. Finish a lifted step even when motion stops.
            if toe.swing.is_none()
                && (speed > 1. || airborne < 2)
                && ((due && (speed > 0.12 || gap > 0.04)) || gap > 0.25)
            {
                airborne += 1;
                let duration = ((1. - duty) / hz).min(0.38);
                toe.swing = Some((
                    0.,
                    if gap > 0.25 {
                        duration * 0.65
                    } else {
                        duration
                    },
                ));
            }
            let mut rise = 0.;
            if let Some((age, duration)) = toe.swing {
                let age = (age + dt).min(duration);
                let t = age / duration;
                let ahead = duration - age + 0.5 * duty / hz;
                let target = root.translation
                    + (velocity * ahead).clamp_length_max(0.41 * root.scale.x)
                    + root.rotation * Quat::from_rotation_y(turn * ahead) * (neutral * root.scale);
                let point = toe.contact.translation.lerp(target, t * t * (3. - 2. * t));
                let mut foot = place(root, point, pad, seed);
                rise = (PI * t).sin().powi(2);
                foot.translation.y += rise * (0.046 + 0.053 * speed.min(1.65)) * root.scale.y;
                foot.rotation = toe.contact.rotation.slerp(foot.rotation, t)
                    * Quat::from_rotation_x(-0.20 * rise * (1. - t));
                toe.pose = foot;
                if age == duration {
                    airborne -= 1;
                    toe.contact = foot;
                    toe.swing = None;
                } else {
                    toe.swing = Some((age, duration));
                }
            }
            let local = (toe.pose.translation.y - root.translation.y) / root.scale.y
                - pad
                - rise * (0.046 + 0.053 * speed.min(1.65));
            pitch += local * fore;
            roll += local * side;
            sway -= rise * side;
        }
        let weight = (speed / 0.9).min(1.);
        Support {
            pitch: (pitch / 1.16).clamp(-0.44, 0.44),
            roll: (roll / 0.56).clamp(-0.26, 0.26),
            // The center rises in flight at a trot. A walk shifts the
            // ribcage sideways toward the feet still carrying weight.
            bob: -weight * (0.009 + 0.018 * trot) * (self.phase * 2. * TAU).cos(),
            sway: sway * 0.022,
        }
    }

    pub(super) fn leg(&self, body: Transform, joint: Joint, side: f32, fore: f32) -> Transform {
        let i = usize::from(fore > 0.) * 2 + usize::from(side > 0.);
        let foot = self.feet[i].pose;
        if matches!(joint, Joint::End) {
            return foot;
        }
        let socket = body.transform_point(X * (side * 0.128) + F * (fore * 0.258));
        // Scapula travel and movement at the pelvis absorb the last few
        // centimetres of reach. Keep this within the volume of the coat.
        let line = foot.translation - socket;
        let glide = (line.length() / foot.scale.y - (2. * LEG - 0.03))
            .clamp(0., if fore > 0. { 0.084 } else { 0.062 });
        let hip = socket + line.normalize_or_zero() * (glide * foot.scale.y);
        let pole = body.rotation * (-F * fore + X * side * 0.24);
        let mut pose = limb(joint, hip, foot.translation, pole, LEG * foot.scale.y);
        pose.scale *= foot.scale;
        pose
    }
}
