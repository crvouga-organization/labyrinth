//! A greeting can interrupt a step, and a startled villager can move
//! backwards. Those phases belong to the hands and face. Derive the feet
//! from the actual change of stance, keeping one support in world space.
//! https://theorangeduck.com/page/inverse-kinematics-foot-locking
use super::*;

#[derive(Default)]
pub(super) struct Stance {
    pins: [Vec3; 2],
    heading: [Quat; 2],
    moving: Option<usize>,
    progress: f32,
    duration: f32,
    pub(super) support: f32,
}

impl Stance {
    pub(super) fn remember(&mut self, root: &Transform, boots: &[Boot; 2]) {
        self.pins = std::array::from_fn(|i| root.transform_point(boots[i].pose.translation));
        self.heading = [root.rotation; 2];
        self.moving = None;
        self.support = 0.;
    }

    pub(super) fn settle(
        &mut self,
        root: &Transform,
        boots: &mut [Boot; 2],
        dt: f32,
        reset: bool,
        seed: u64,
    ) {
        let targets = SIDES.map(|s| root.transform_point(v(s * 0.127, 0., -0.062 * s)));
        if reset {
            self.pins = targets;
            self.heading = [root.rotation; 2];
        }
        // Complete an interrupted swing first. Otherwise recover the more
        // displaced boot, leaving small asymmetries in a relaxed stance.
        if self.moving.is_none() {
            let error = |i: usize| {
                (self.pins[i] - targets[i]).with_y(0.).length()
                    + 0.11 * self.heading[i].angle_between(root.rotation)
            };
            let i = if boots[0].lift > 0.001 || boots[1].lift > 0.001 {
                usize::from(boots[1].lift > boots[0].lift)
            } else {
                usize::from(error(1) > error(0))
            };
            if error(i) > 0.086 || boots[i].lift > 0.001 {
                self.moving = Some(i);
                self.progress = 0.;
                let minimum = if boots[i].lift > 0.001 { 0.106 } else { 0.163 };
                // When coasting to a halt on the trailing foot, catch the
                // weight on the front foot before the back knee straightens.
                let support = root.rotation.inverse() * (self.pins[1 - i] - root.translation);
                let maximum = (0.30 - support.z).clamp(minimum, 0.23);
                self.duration = (0.48 * error(i)).clamp(minimum, maximum);
            }
        }
        self.support = 0.;
        for (i, boot) in boots.iter_mut().enumerate() {
            boot.anchor = None;
            let swinging = self.moving == Some(i);
            let t = if swinging {
                self.progress = (self.progress + dt / self.duration).min(1.);
                self.progress
            } else {
                0.
            };
            let u = t * t * (3. - 2. * t);
            let pin = self.pins[i].lerp(targets[i], u);
            let heading = self.heading[i].slerp(root.rotation, u);
            let arc = (PI * t).sin().max(0.);
            let lift = boot.lift * (1. - u) + 0.065 * arc;
            let local = root.rotation.inverse() * (pin - root.translation) / root.scale;
            boot.pose = crate::figures::plant(root, local.with_y(0.081 + lift), seed);
            boot.pose.rotation *=
                root.rotation.inverse() * heading * Quat::from_rotation_y(-SIDES[i] * 0.073);
            if swinging {
                self.support = -SIDES[i] * arc;
                if t >= 1. {
                    self.pins[i] = pin;
                    self.heading[i] = root.rotation;
                    boot.lift = 0.;
                    self.moving = None;
                }
            }
        }
    }
}

#[test]
fn backstep_and_turn_keep_one_boot_on_the_bank() {
    for hz in [30, 60, 120] {
        let mut actor = Performance::default();
        let mut r = Resident {
            job: Job::Startled,
            ..default()
        };
        r.body.alive = true;
        let mut last = [Vec3::ZERO; 2];
        let mut lifted = [false; 2];
        let mut farthest = 0_f32;
        for frame in 0..2 * hz {
            let t = frame as f32 / hz as f32;
            r.phase = t.min(1.);
            r.body.yaw = (3.2 * t).min(2.9);
            r.body.pos = village(-1., -12. - 0.17 * (1. - (TAU * t.min(0.5)).cos()));
            r.body.y = ground(r.body.pos.x, r.body.pos.z);
            actor.update(0, &r, 1. / hz as f32, 7);
            let mut planted = false;
            for (i, boot) in actor.boots.iter().enumerate() {
                let p = actor.root.transform_point(boot.pose.translation);
                let clearance = p.y - ground(p.x, -p.z);
                planted |= p.distance(last[i]) < 0.001 && clearance < 0.09;
                lifted[i] |= clearance > 0.115;
                last[i] = p;
                farthest = farthest.max(boot.pose.translation.with_y(0.).length());
            }
            assert!(frame == 0 || planted, "frame {frame} at {hz} Hz");
        }
        assert_eq!(lifted, [true, true]);
        assert!(farthest < 0.42, "reach {farthest}");
        assert!(actor.stance.moving.is_none());
    }
}
