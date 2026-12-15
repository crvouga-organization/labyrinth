//! One support in world space even through a stop, a pivot or an interruption.
//! The same replicated phase crossing that triggers a step in the mix gives
//! the heel its deadline. During flight we refine the destination from the
//! actual velocity. A planted foot never follows an interpolated torso.
//! https://runevision.com/thesis/ · https://theorangeduck.com/page/inverse-kinematics-foot-locking
use super::*;
use wire::lanes::Dwelling;

/// Keep this ground contact fixed as pressure travels to the front of the boot.
pub(super) const TOE: Vec3 = Vec3::new(0., -0.078, -0.161);
const HEEL: Vec3 = Vec3::new(0., TOE.y, 0.077);
pub(super) const SOLE_CENTER: Vec3 = Vec3::new(0., 0., (TOE.z + HEEL.z) * 0.5);
pub(super) const SOLE_RADIUS: f32 = (HEEL.z - TOE.z) * 0.5;
const INSTEP: Vec3 = Vec3::new(0., TOE.y, 0.);
/// Allow about half a footfall to step down the full 28 cm permitted
/// by the walking model. Apply this speed to the pelvis and landing foot.
pub(super) const STEP_SPEED: f32 = 1.55;

#[derive(Clone, Copy)]
struct Flight {
    foot: usize,
    start: Transform,
    t: f32,
    landing: Vec3,
}

/// Angles in radians and times in seconds. The two sole transforms stay in
/// absolute world metres until both ankles are brought into the pelvis frame.
#[derive(Default)]
pub(super) struct Feet {
    world: [Transform; 2],
    rolled: [Transform; 2],
    swing: Option<Flight>,
    cadence: f32,
    signal: f32,
    moving: bool,
    pub support: f32,
    pub lift: f32,
    pub grade: f32,
    /// Signed metres from the loaded sole to the next landing. Available
    /// before contact, even when both boots are still on a flat step.
    pub rise: f32,
}

/// Only the owner's narrow walk crosses the sill. Sampling an unbounded
/// half-plane here would put passing pedestrians on a neighbouring floor.
fn private_floor(seed: u64, home: &Dwelling, q: P) -> f32 {
    let side = home.across(q).abs();
    let depth = home.depth(q);
    if depth < -Dwelling::TREAD
        || (depth < Dwelling::INNER_EDGE && side > Dwelling::HALF_OPENING)
        || (depth >= Dwelling::INNER_EDGE && !home.at_home(q))
    {
        return port::floor(seed, q);
    }
    let floor = home.height(seed, q);
    if (depth - home.depth(home.bed)).abs() <= 0.5 * Dwelling::BED_WIDTH
        && side <= 0.5 * Dwelling::BED_LENGTH
    {
        // The owner walks down the centre of the rug before turning in.
        floor + Dwelling::BED_TOP
    } else {
        floor
    }
}

#[cfg(test)]
#[test]
fn both_directions_support_the_rotated_sole_across_a_private_sill() {
    let mut sloped = 0;
    for &seed in worlds::installed() {
        for i in 0..RESIDENTS {
            let h = lanes::dwelling(seed, i);
            let floor = |q: Vec3| private_floor(seed, &h, p(q.x, -q.z));
            let jamb = h.door + p(h.outward.z, -h.outward.x) * (Dwelling::HALF_OPENING + 0.09);
            assert_eq!(private_floor(seed, &h, jamb), port::floor(seed, jamb));
            for sign in SIDES {
                let facing = Quat::from_rotation_y(-(h.outward * sign).yaw());
                for depth in [-0.39, -Dwelling::TREAD, 0., Dwelling::INNER_EDGE, 0.52] {
                    let q = h.door - h.outward * depth;
                    assert_eq!(private_floor(seed, &h, q), h.height(seed, q));
                    let boot = sole(floor, at(q, 0.), facing, 1.);
                    sloped += usize::from((boot.rotation * Y).dot(Y) < 0.998);
                    let gap = [TOE, INSTEP, HEEL]
                        .into_iter()
                        .map(|v| {
                            let contact = boot.transform_point(v);
                            contact.y - floor(contact)
                        })
                        .fold(f32::INFINITY, f32::min);
                    assert!(gap.abs() < 0.001, "{seed} {i} {depth} {gap}");
                }
            }
        }
    }
    assert!(sloped > 0);
}

/// Solve the height at the *rotated* toe, heel and instep. A boot can
/// straddle the edge of a step, where a single plane is insufficient.
fn clearance(floor: impl Fn(Vec3) -> f32, at: Vec3, rotation: Quat, scale: f32) -> f32 {
    [TOE, INSTEP, HEEL]
        .into_iter()
        .map(|foot| {
            let offset = rotation * foot * scale;
            floor(at + offset) - offset.y
        })
        .fold(f32::NEG_INFINITY, f32::max)
}

fn sole(floor: impl Fn(Vec3) -> f32, mut at: Vec3, heading: Quat, scale: f32) -> Transform {
    let axis = heading * Vec3::NEG_Z;
    let side = heading * X;
    let h = |dx: f32, dz: f32| floor(at + scale * (side * dx + axis * dz));
    // Average the slope over one boot and keep both the toe and heel
    // clear when a paving lip crosses a single terrain triangle.
    let heel = h(0., -HEEL.z);
    let toe = h(0., -TOE.z);
    let dz = (toe - heel) / ((HEEL.z - TOE.z) * scale);
    let dx = (h(0.065, 0.) - h(-0.065, 0.)) / (0.13 * scale);
    let up = v(-dx.clamp(-0.6, 0.6), 1., dz.clamp(-0.68, 0.68)).normalize();
    let rotation = heading * Quat::from_rotation_arc(Y, up);
    at.y = clearance(floor, at, rotation, scale);
    Transform::from_translation(at).with_rotation(rotation)
}

impl Feet {
    pub fn advance(
        &mut self,
        frame: &Frame,
        hip_width: f32,
        seed: u64,
        home: Option<&Dwelling>,
    ) -> [Transform; 2] {
        if let Some(home) = home {
            self.advance_on(frame, hip_width, |q| {
                private_floor(seed, home, p(q.x, -q.z))
            })
        } else {
            self.advance_on(frame, hip_width, |q| port::floor(seed, p(q.x, -q.z)))
        }
    }

    fn advance_on(
        &mut self,
        frame: &Frame,
        hip_width: f32,
        floor: impl Fn(Vec3) -> f32 + Copy,
    ) -> [Transform; 2] {
        let Frame {
            root,
            velocity,
            turn,
            dt,
            phase,
            reset,
            ..
        } = *frame;
        let scale = root.scale.y;
        let speed = velocity.length();
        // The toe can clear a lip quickly. The ankle and body then lower
        // together, even when the authority crosses that lip in one tick.
        let descend = |y: f32| y.min(root.translation.y + 0.095 * scale) - dt * STEP_SPEED;
        let spread = hip_width + 0.019 - (speed * 0.012).min(0.019);
        let target = |i: usize| root.transform_point(v(SIDES[i] * spread, 0., -SIDES[i] * 0.037));
        let heading = |i: usize, lead: f32| {
            root.rotation
                * Quat::from_rotation_y((turn * lead).clamp(-0.36, 0.36) - SIDES[i] * 0.066)
        };
        if reset {
            self.world = std::array::from_fn(|i| sole(floor, target(i), heading(i, 0.), scale));
            self.rolled = self.world;
            self.swing = None;
            self.cadence = 0.354;
        }
        let mut flight = self.swing;
        let mut t = 0.;
        if let Some(cycle) = phase {
            // Phase 0 and 0.5 are the two contacts. Estimate time to the
            // next one from the cadence that the authority actually used.
            let mut foot = usize::from(cycle >= 0.5);
            if let Some(f) = flight {
                // A walker may move again before an in-place adjustment
                // is complete. Continue it instead of restarting mid-air.
                let advance = if self.moving {
                    2. * (cycle - self.signal).rem_euclid(1.)
                } else {
                    dt / self.cadence
                };
                let advance = advance.min(dt / 0.17);
                if advance > 0. {
                    let observed = (dt / advance).clamp(0.225, 0.66);
                    self.cadence += (observed - self.cadence) * (1. - (-7. * dt).exp());
                }
                let normal = f.t + advance;
                let error = (cycle * 2. - normal + 0.5).rem_euclid(1.) - 0.5;
                // Walking out of a pivot can take the hips beyond a
                // planted foot before the usual half-stride is complete.
                // Shorten that step, then ease back to the audible cadence.
                let support = 1 - f.foot;
                let sole = self.world[support];
                let d = root.rotation.inverse() * (sole.translation - target(support)) / scale;
                let twist = (sole.rotation * Z - heading(support, 0.) * Z)
                    .with_y(0.)
                    .length();
                let trail =
                    d.z.max(0.) + 0.55 * d.x.abs() + 0.76 * (0.078 - d.y).max(0.) + 0.128 * twist;
                let early = ((trail - 0.07) / 0.347).clamp(0., 1.);
                t = (normal + error * advance * 1.3).max(early.min(f.t + dt / 0.134));
                foot = if t >= 1. { support } else { f.foot };
            }
            self.signal = cycle;
            if let Some(f) = flight
                && f.foot != foot
            {
                let landing = sole(floor, f.landing, heading(f.foot, 0.), scale);
                let support = self.world[foot].translation;
                let trail = (support - target(foot)).with_y(0.).length();
                if trail < 0.375 * scale
                    && landing.translation.y < descend(self.world[f.foot].translation.y)
                {
                    // Keep weight on the trailing leg until the heel finds
                    // the lower ground, within that leg's useful reach.
                    foot = f.foot;
                    t = 1.;
                } else {
                    self.world[f.foot] = landing;
                }
            }
            if flight.is_none_or(|f| f.foot != foot) {
                // Give the arriving heel a frame of double support before
                // lifting the other foot, even after a late snapshot.
                t = 0.;
                flight = Some(Flight {
                    foot,
                    start: self.rolled[foot],
                    t,
                    landing: target(foot),
                });
            }
        } else {
            if flight.is_none() {
                let error = |i: usize| {
                    let drift = (self.world[i].translation - target(i)).with_y(0.).length();
                    let dir = self.world[i].rotation * Z;
                    let to = heading(i, 0.) * Z;
                    drift + 0.135 * (to - dir).with_y(0.).length()
                };
                let foot = usize::from(error(1) > error(0));
                if error(foot) > 0.112 * scale {
                    flight = Some(Flight {
                        foot,
                        start: self.rolled[foot],
                        t: 0.,
                        landing: target(foot),
                    });
                }
            }
            if let Some(f) = flight {
                t = (f.t + dt / 0.192).min(1.);
            }
        }
        self.moving = phase.is_some();
        self.swing = None;
        self.support = 0.;
        self.lift = 0.;
        let mut rise = 0.;
        if let Some(mut f) = flight {
            let i = f.foot;
            let side = SIDES[i];
            let arc = (PI * t).sin().max(0.);
            let mut aim = target(i);
            let lead = if self.moving {
                (1.5 - t) * self.cadence
            } else {
                0.
            };
            let travel = velocity * lead;
            aim += travel.clamp_length_max(scale * (0.285 + 0.43 * (1. - t)));
            // A long reach across a sudden drop would put the next boot
            // below the leg's reach. Take a shorter downhill step.
            let drop = (root.translation.y - floor(aim)) / scale;
            aim = aim.lerp(root.translation, ((drop - 0.053) / 0.15).clamp(0., 0.91));
            // Freeze the goal for the last few centimetres. A moving target
            // at touchdown can look exactly like a sliding planted foot.
            let weight = ((1. - t) * 6.).clamp(0., 1.);
            if t < 0.86 || !self.moving {
                f.landing = aim;
            } else {
                f.landing = f.landing.lerp(aim, weight * 0.24);
            }
            let u = t * t * (3. - 2. * t);
            let from = f.start.translation;
            let plant = sole(floor, f.landing, heading(i, lead), scale);
            let ahead = (plant.translation.y - self.world[1 - i].translation.y) / scale;
            rise = ahead.clamp(-0.18, 0.18) * arc;
            let q = from.lerp(plant.translation, u);
            let climb = (plant.translation.y - from.y).clamp(0., 0.23);
            let lift = arc * scale * (0.048 + 0.24 * climb + 0.017 * speed.min(1.));
            let pitch = -0.31 * (TAU * t).sin() * arc * speed.min(1.);
            let rotation = f.start.rotation.slerp(plant.rotation, u) * Quat::from_rotation_x(pitch);
            // The rolling heel already lifts the ankle. Add only the missing
            // clearance at the lowest point, including the approach to a lip.
            let low = clearance(floor, q, rotation, scale);
            let y =
                q.y.max(low + lift)
                    .max(descend(self.world[i].translation.y));
            if t > 0. {
                self.world[i] = Transform::from_translation(q.with_y(y)).with_rotation(rotation);
            } else {
                self.world[i] = f.start;
            }
            self.support = -side * arc;
            self.lift = lift / scale;
            f.t = t;
            if t < 1. || y > low + 0.001 {
                self.swing = Some(f);
            }
        }
        self.rise += (rise - self.rise) * (1. - (-14. * dt).exp());
        let inv = root.rotation.inverse();
        let support = flight.map_or(0, |f| 1 - f.foot);
        let normal = inv * (self.world[support].rotation * Y);
        let rise = (normal.z / normal.y).clamp(-0.48, 0.48);
        self.grade += (rise - self.grade) * (1. - (-4.5 * dt).exp());
        self.rolled = std::array::from_fn(|i| {
            let mut w = self.world[i];
            if flight.is_none_or(|f| f.foot != i) {
                // The ankle cannot stay flat a full stride behind the pelvis.
                // Rock around a locked toe before releasing the trailing leg.
                let a = inv * (w.translation - root.translation) / scale;
                let u = ((a.z - 0.11 + (-TOE.y - a.y) * 0.9) / 0.38).clamp(0., 1.);
                let toe = w.translation + w.rotation * (TOE * scale);
                if u > 0. && toe.y - floor(toe) > 0.012 {
                    // There is no purchase for a toe overhanging a ledge.
                    return w;
                }
                let roll = Quat::from_rotation_x(-1.15 * u * u * (3. - 2. * u));
                w.translation += w.rotation * (TOE - roll * TOE) * scale;
                w.rotation *= roll;
            }
            w
        });
        self.rolled.map(|w| {
            Transform::from_translation(inv * (w.translation - root.translation) / scale)
                .with_rotation(inv * w.rotation)
        })
    }
}
