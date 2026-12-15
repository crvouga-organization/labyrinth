//! Support on the resident's woven mat. Measure the rigid parts of the
//! fitted clothing once, in bind metres, including the back of the hat.
use super::*;
use wire::lanes::Dwelling;

#[cfg(test)]
mod tests;

pub(in crate::locals) struct BedFit {
    neck: f32,
    back: f32,
    coat: f32,
    heel: f32,
    bag_floor: f32,
    bag_depth: f32,
}

impl BedFit {
    pub(in crate::locals) fn measure(skin: &Skin) -> Self {
        let height = |j: Joint| skin.bind[j as usize][1];
        let head = height(Head);
        let pillow = Dwelling::BED_LENGTH * 0.5 - Dwelling::PILLOW_INSET;
        let mut fit = Self {
            neck: pillow - (height(Blink) - head) * skin.scale,
            back: 0.,
            coat: 0.,
            heel: 0.,
            bag_floor: 0.,
            bag_depth: 0.,
        };
        for (&[_, y, z], joints) in skin.mesh.points.iter().zip(&skin.joints) {
            let j = joints[0] as usize;
            if j == Head as usize {
                // Align the eyes with the pillow unless that puts a tall
                // headdress over the end. Bring the whole body down the mat.
                let limit = Dwelling::BED_LENGTH * 0.5 - (y - head) * skin.scale;
                fit.neck = fit.neck.min(limit);
                fit.back = fit.back.max(z);
            } else if j == Hip as usize && y >= height(Hip) - 0.065 {
                fit.coat = fit.coat.max(z);
            } else if j == BootL as usize || j == BootR as usize {
                fit.heel = fit.heel.max(z);
            } else if j == Load as usize {
                fit.bag_floor = fit.bag_floor.max(height(Load) - y);
                fit.bag_depth = fit.bag_depth.max((z - skin.bind[j][2]).abs());
            }
        }
        fit
    }
}

fn ease(t: f32) -> f32 {
    let u = t.clamp(0., 1.);
    u * u * (3. - 2. * u)
}

#[derive(Default)]
pub(super) struct Rest {
    address: Option<(u64, Dwelling)>,
    progress: f32,
}

impl Rest {
    pub fn active(&self) -> bool {
        self.progress > 0.
    }

    pub fn settled(&self) -> bool {
        self.progress == 1.
    }

    pub fn support(
        &mut self,
        frame: &Frame,
        rig: &Rig,
        seed: u64,
        asleep: bool,
    ) -> Option<Dwelling> {
        // A performer owns one fitted resident for this whole island.
        // Street steps incur no address lookup and no extra floor samples.
        if self.address.is_none_or(|(world, _)| world != seed) {
            self.address = Some((seed, lanes::dwelling(seed, rig.index)));
        }
        let (_, home) = self.address?;
        let q = p(frame.root.translation.x, -frame.root.translation.z);
        let delta = q - home.door;
        if delta.dot(delta) > 3.3 * 3.3 {
            self.progress = 0.;
            return None;
        }
        let down = asleep && home.at_home(q) && home.bed.dist(q) < 0.5 * Dwelling::BED_WIDTH;
        // Sleeping on the first observation is already settled. A live
        // interruption, even halfway down, reverses from the current pose.
        self.progress = if frame.reset {
            f32::from(down)
        } else if down {
            (self.progress + frame.dt / 1.42).min(1.)
        } else {
            (self.progress - frame.dt / 0.86).max(0.)
        };
        Some(home)
    }

    pub fn lower(&self, bones: &mut [Transform; JOINTS], rig: &Rig, root: Transform, time: f32) {
        let (_, home) = self.address.expect("a sleeping place has an address");
        let fit = &rig.sleep;
        let bind = |j: Joint| rig.pivots[j as usize];
        let t = self.progress;
        let sit = ease(t / 0.72);
        let lean = ease((t - 0.38) / 0.62);
        let release = ease((t - 0.27) / 0.53);
        let across = p(home.outward.z, -home.outward.x);
        let inv = root.rotation.inverse();
        let bed = inv * (at(home.bed, home.floor) - root.translation) / rig.scale;
        let along = inv * at(across, 0.);
        let outward = inv * at(home.outward, 0.);
        // Face the foot of the bed via the open side. Preserve the same
        // turning sense when the heading passes through +/- pi.
        let yaw = along.x.atan2(along.z).rem_euclid(TAU);
        let turn = Quat::from_rotation_y(yaw * ease(t / 0.64));
        let flat = Quat::from_rotation_x(PI * 0.5);
        let mat = Dwelling::BED_TOP / rig.scale;
        let back = mat + fit.coat;
        let head = Dwelling::PILLOW_TOP / rig.scale + fit.back;
        let spine = bind(Head).y - bind(Hip).y;
        let rise = (head - back).clamp(-spine, spine);
        let run = (spine * spine - rise * rise).max(0.).sqrt();
        let pelvis = fit.neck / rig.scale - run;
        let end = bed + along * pelvis + Y * back;
        let pitch = Quat::from_rotation_x(lean * run.atan2(rise));
        let trunk = turn * pitch;
        let hip = &mut bones[Hip as usize];
        hip.translation = hip.translation.lerp(end, sit);
        hip.rotation = trunk * hip.rotation.slerp(Quat::IDENTITY, sit);
        let hip = *hip;
        let chest = &mut bones[Chest as usize];
        chest.translation = hip.transform_point(bind(Chest) - bind(Hip));
        chest.rotation = trunk * chest.rotation.slerp(Quat::IDENTITY, sit);
        // The chest expands while the back of the head stays on the pillow.
        let breath = (time * (1.19 + 18. / rig.mass_kg) + rig.index as f32 * 2.398).sin();
        chest.scale.z = 1. + 0.021 * breath * lean;
        let chest = *chest;
        let head = Transform::from_translation(chest.transform_point(bind(Head) - bind(Chest)))
            .with_rotation(
                turn * Quat::IDENTITY.slerp(flat, lean)
                    * bones[Head as usize].rotation.slerp(Quat::IDENTITY, sit),
            );
        sleep_face(bones, rig, head, release);
        bones[Scarf as usize] = chest * Transform::from_translation(bind(Scarf) - bind(Chest));
        bones[Tip as usize] = chest * Transform::from_translation(bind(Tip) - bind(Chest));

        for (i, leg) in LEGS.into_iter().enumerate() {
            let [thigh, shin, boot] = leg;
            let length = bind(thigh).distance(bind(shin)) + bind(shin).distance(bind(boot));
            let socket = hip.transform_point(bind(thigh) - bind(Hip));
            let bent = if i == rig.index % 2 { 0.085 } else { 0.027 };
            // A tall resident draws the heels closer and flexes the knees
            // before either sole can overhang the end of the mat.
            let limit = -0.5 * Dwelling::BED_LENGTH / rig.scale + bind(boot).y;
            let heel = (pelvis - length + bent).max(limit);
            let target = bed
                + along * heel
                + Y * (mat + fit.heel)
                + outward * (bind(thigh).x + SIDES[i] * 0.014);
            let lift = ease((t - i as f32 * 0.08) / 0.92);
            let mut ankle = bones[boot as usize];
            ankle.translation =
                ankle.translation.lerp(target, lift) + Y * (0.26 * lift * (1. - lift));
            ankle.rotation = turn * ankle.rotation.slerp(flat, lift);
            let pole = v(SIDES[i] * 0.18, lift, lift - 1.);
            bend(bones, rig, leg, turn, socket, ankle, pole);
        }

        // The basket or tray belongs to this person. Leave it upright on
        // the boards beside the foot of the mat, even on an overnight join.
        let set = ease(t / 0.56);
        let mut bag = bones[Load as usize];
        let park = bed - along * (0.47 / rig.scale)
            + outward * (0.5 * Dwelling::BED_WIDTH / rig.scale + fit.bag_depth + 0.018)
            + Y * fit.bag_floor;
        bag.translation = bag.translation.lerp(park, set);
        bag.rotation = bag
            .rotation
            .slerp(Quat::from_rotation_y(yaw + PI * 0.5), set);
        bones[Load as usize] = bag;
        let fullness = bones[Goods as usize].scale;
        bones[Goods as usize] = bag.with_scale(fullness.lerp(Vec3::splat(0.004), set));
        for (i, arm) in ARMS.into_iter().enumerate() {
            let side = SIDES[i];
            let shoulder = chest.transform_point(bind(arm[0]) - bind(Chest));
            let mut hand = bones[arm[2] as usize];
            let handle = bag.transform_point(rig.handles[i]) + Y * 0.048;
            let folded = hip.transform_point(v(side * 0.060, 0.14 - i as f32 * 0.087, -0.212));
            hand.translation = hand.translation.lerp(handle, set).lerp(folded, release);
            hand.rotation = hand.rotation.slerp(trunk, release);
            let pole = v(side * 0.435, -1., 0.71 - 1.16 * release);
            bend(bones, rig, arm, turn, shoulder, hand, pole);
        }
        bones[FingersL as usize] = bones[HandL as usize]
            * Transform::from_translation(bind(FingersL) - bind(HandL))
                .with_rotation(Quat::from_rotation_z(-0.37 * release));
    }
}

// Work in the turning body frame so knees and elbows keep their twist.
// The ordinary two-link solver then preserves both measured bone lengths.
fn bend(
    bones: &mut [Transform; JOINTS],
    rig: &Rig,
    chain: [Joint; 3],
    turn: Quat,
    socket: Vec3,
    mut tip: Transform,
    pole: Vec3,
) {
    let [a, b, c] = chain.map(|j| rig.pivots[j as usize]);
    let reach = a.distance(b) + b.distance(c) - 0.002;
    let inv = turn.inverse();
    tip.translation = inv * (socket + (tip.translation - socket).clamp_length_max(reach));
    tip.rotation = inv * tip.rotation;
    pair(bones, rig, chain, inv * socket, tip, pole);
    for joint in chain {
        let bone = &mut bones[joint as usize];
        bone.translation = turn * bone.translation;
        bone.rotation = turn * bone.rotation;
    }
}

fn sleep_face(bones: &mut [Transform; JOINTS], rig: &Rig, head: Transform, weight: f32) {
    let old = bones[Head as usize];
    let inv = old.rotation.inverse();
    let at = |j: Joint| rig.pivots[j as usize] - rig.pivots[Head as usize];
    for j in [BrowL, BrowR, Blink, IrisL, IrisR, Mouth] {
        let bone = &mut bones[j as usize];
        let mut rest = at(j);
        let mut scale = Vec3::ONE;
        if matches!(j, IrisL | IrisR | Blink) {
            scale.y = 0.018;
            if j != Blink {
                rest.y = at(Blink).y;
                rest.z += 0.008;
            }
        } else if j == Mouth {
            scale.y = 0.56;
        }
        let start = inv * (bone.translation - old.translation);
        bone.translation = head.transform_point(start.lerp(rest, weight));
        bone.rotation = head.rotation * (inv * bone.rotation).slerp(Quat::IDENTITY, weight);
        bone.scale = bone.scale.lerp(scale, weight);
    }
    bones[Head as usize] = head;
}
