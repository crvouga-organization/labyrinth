//! Load and both wrists are solved from the same handles. The Tideglass
//! follows the authoritative body even if the nearby hand is still reaching.
use super::*;

/// Bring the wicker floor over a raised knee. Feather the response on
/// approach so a sideways step can graze a corner without a sudden pop.
fn clear_knees(load: Transform, bones: &[Transform; JOINTS]) -> Vec3 {
    let [width, floor, depth] = BASKET_BASE;
    let clearance = KNEE_RADIUS + 0.008;
    let inv = load.rotation.inverse();
    let mut raise = 0_f32;
    for leg in [ShinL, ShinR] {
        let knee = inv * (bones[leg as usize].translation - load.translation);
        let x = (knee.x.abs() - width).max(0.);
        let z = (knee.z.abs() - depth).max(0.);
        let gap = (x * x + z * z).sqrt();
        let ease = ((2.5 * clearance - gap) / (1.5 * clearance)).clamp(0., 1.);
        raise = raise.max((knee.y - floor + clearance) * ease);
    }
    load.rotation * (Y * raise.min(0.19))
}

impl ActorMotion {
    pub(super) fn carry(
        &self,
        bones: &mut [Transform; JOINTS],
        rig: &Rig,
        chest: Transform,
        heaviness: f32,
        inertia: Vec3,
        cargo: Option<(Vec3, Quat)>,
    ) {
        let bind = |j: Joint| rig.pivots[j as usize];
        let step = self.feet.support;
        let phase = self.gesture * TAU;
        // A pot, tray or open chart still needs both hands when empty.
        // Acknowledging someone with a small lift costs less than taking a
        // hand away. That lift fades as the load grows heavy.
        let lift = 0.036 * self.wave * (1. - heaviness);
        let juggling = (0.032 + 0.021 * step) * self.shock;
        let grip = bind(Load) - bind(Chest);
        let pivot = chest.transform_point(grip)
            + v(
                -0.014 * inertia.x + 0.021 * step,
                -0.066 * heaviness + juggling + lift + 0.043 * self.work,
                0.043 * heaviness + 0.009 * inertia.z - 0.053 * self.work,
            );
        let angle = Quat::from_rotation_y(-0.071 * self.turn + 0.24 * phase.sin() * self.work)
            * Quat::from_rotation_x(0.11 * self.work + 0.021 * inertia.z + 0.041 * step)
            * Quat::from_rotation_z(-0.05 * step - 0.027 * inertia.x);
        // A high loop can suspend an empty basket from one hand. Gravity
        // draws the mass below that loop. The other arm balances the gait.
        let handle = rig.handles[1];
        let swing = if cargo.is_none() && rig.can_sling() {
            self.sling * self.sling * (3. - 2. * self.sling)
        } else {
            0.
        };
        let stride = (bones[BootR as usize].translation.z - bones[BootL as usize].translation.z)
            .clamp(-0.48, 0.48);
        let arc = 4. * swing * (1. - swing);
        let hanging = Quat::from_rotation_x(0.25 * stride + 0.065 * inertia.z)
            * Quat::from_rotation_z(handle.x.atan2(handle.y) - 0.046 * inertia.x);
        let shoulder = chest.transform_point(bind(ArmR) - bind(Chest));
        let drop = shoulder + v(0.175, -0.55, -0.043 - 0.19 * stride) - hanging * handle;
        let mut load =
            Transform::from_translation(pivot.lerp(drop, swing) + v(0.032, 0.067, -0.142) * arc)
                .with_rotation(angle.slerp(hanging, swing));
        // The shoulder blades come forward under load and recoil at a
        // surprise. Slide the sockets within the overlap of sleeve and coat.
        let shoulders = ARMS.map(|arm| {
            let local = bind(arm[0]) - bind(Chest);
            let side = local.x.signum();
            let slide = v(
                -side * 0.011 * heaviness,
                0.021 * self.shock - 0.012 * heaviness,
                -0.025 * heaviness - 0.018 * step * side,
            );
            chest.transform_point(local + slide)
        });
        let lengths =
            ARMS.map(|[a, b, c]| bind(a).distance(bind(b)) + bind(b).distance(bind(c)) - 0.002);
        if cargo.is_none() && rig.can_sling() && swing < 0.45 {
            load.translation += clear_knees(load, bones) * (1. - swing / 0.45);
        }
        let hands = [0, 1]
            .map(|i| load.rotation * rig.handles[i] + angle * (Y * 0.048 + X * SIDES[i] * 0.02));
        // During an abrupt turn, bring a work load in to the common reach
        // of the two arms. The actual relic can only be moved by physics.
        if cargo.is_none() {
            for i in 0..2 {
                if i == 0 && swing > 0.02 {
                    continue;
                }
                let offset = load.translation + hands[i] - shoulders[i];
                load.translation += offset.clamp_length_max(lengths[i] - 0.011) - offset;
            }
        }
        let contents = ((self.load / 6.).sqrt().min(1.) * self.engagement(rig)).max(0.004);
        // Leave the empty container in a worker's hands between deliveries.
        let packed = if cargo.is_some() { 0.001 } else { 1. };
        bones[Load as usize] = load.with_scale(Vec3::splat(packed));
        bones[Goods as usize] = load.with_scale(Vec3::splat(packed * contents));
        let free = swing * swing;
        let wave = free * self.wave;
        let shock = free * self.shock;
        let fullness = ((rig.mass_kg / rig.scale - 50.) / 35.).clamp(0., 1.);
        for (i, arm) in ARMS.into_iter().enumerate() {
            let s = SIDES[i];
            let shoulder = shoulders[i];
            let mut hand = load.translation + hands[i];
            let mut wrist = angle * Quat::from_rotation_x(-0.142);
            if let Some((center, axis)) = cargo {
                // Touch the rear shoulders of the vessel's measured rim.
                let width = harbor::RADIUS * 0.67;
                let depth = (harbor::RADIUS.powi(2) - width * width).sqrt();
                hand = center + axis * v(s * width, 0.059, depth + 0.014) / rig.scale;
                wrist = axis * Quat::from_rotation_y(0.49 * s);
            } else if i == 0 {
                hand = hand.lerp(
                    shoulder
                        + v(
                            -0.098,
                            -0.511 + stride.abs() * 0.049,
                            -0.069 + 0.44 * stride,
                        ),
                    swing,
                ) + v(-0.213, 0., -0.039) * arc;
                wrist = wrist.slerp(Quat::from_rotation_x(-0.18 * stride), swing);
                // A high loop frees the balancing arm. A broader shoulder
                // needs less lateral travel to clear the head and hat.
                let flick = (phase * 2. - fullness * 0.58).sin();
                let raised = shoulder
                    + v(
                        -0.122 + 0.041 * fullness + 0.055 * flick,
                        0.219 + 0.058 * phase.sin() - 0.087 * fullness,
                        -0.253 - 0.052 * fullness,
                    );
                hand = hand.lerp(raised, wave) + v(-0.092, 0., -0.067) * (4. * wave * (1. - wave));
                hand = hand.lerp(shoulder + v(-0.167, 0.136, -0.306), shock);
                let turn = Quat::from_rotation_z(0.21 - 0.39 * flick)
                    * Quat::from_rotation_y(PI * 0.5)
                    * Quat::from_rotation_x(-2.93);
                wrist = wrist.slerp(turn, (wave + shock).min(1.));
            }
            let wrist_tip = shoulder + (hand - shoulder).clamp_length_max(lengths[i]);
            let palm = Transform::from_translation(wrist_tip).with_rotation(wrist);
            pair(
                bones,
                rig,
                arm,
                shoulder,
                palm,
                chest.rotation * v(s * 0.435, -1., 0.71),
            );
        }
        // Ease the fingers out of the handle's curve as the hand releases.
        // Extend them further to greet someone. Keep the loaded grip shut.
        let relax = 0.43 * free + 0.83 * wave + 0.61 * shock;
        bones[FingersL as usize] = bones[HandL as usize]
            * Transform::from_translation(bind(FingersL) - bind(HandL))
                .with_rotation(Quat::from_rotation_z(-relax));
    }
}

/// Two non-identical segments. Preserve both lengths and bend in a plane
/// selected by the intended action. A bent elbow never detaches its sleeve.
pub(super) fn pair(
    bones: &mut [Transform; JOINTS],
    rig: &Rig,
    [a, b, c]: [Joint; 3],
    socket: Vec3,
    end: Transform,
    pole: Vec3,
) {
    let bind = |j: Joint| rig.pivots[j as usize];
    let first = bind(a).distance(bind(b));
    let last = bind(b).distance(bind(c));
    let line = end.translation - socket;
    let length = line.length().max(0.001);
    let forward = line / length;
    let side = (pole - forward * pole.dot(forward)).normalize_or_zero();
    let along = 0.5 * (length + (first * first - last * last) / length);
    let bend = (first * first - along * along).max(0.).sqrt();
    let elbow = socket + forward * along + side * bend;
    for (j, from, to) in [(a, socket, elbow), (b, elbow, end.translation)] {
        let direction = (to - from).normalize_or(-Y);
        bones[j as usize] =
            Transform::from_translation(from).with_rotation(Quat::from_rotation_arc(-Y, direction));
    }
    bones[c as usize] = end;
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_knee_under_a_tilted_basket_raises_the_load_only_as_needed() {
        let basket = Transform::from_xyz(-0.03, 0.87, -0.37)
            .with_rotation(Quat::from_rotation_z(0.19) * Quat::from_rotation_x(0.13));
        let mut bones = [Transform::IDENTITY; JOINTS];
        assert_eq!(clear_knees(basket, &bones), Vec3::ZERO);
        let [width, bottom, depth] = BASKET_BASE;
        for knee in [ShinL, ShinR] {
            bones[knee as usize].translation =
                basket.transform_point(v(0.73 * width, bottom, 0.45 * depth));
            let lift = clear_knees(basket, &bones);
            let vertical = basket.rotation * Y;
            assert!(lift.dot(vertical) >= KNEE_RADIUS);
            assert!(lift.length() < KNEE_RADIUS + 0.01);
            bones[knee as usize].translation += X * 0.45;
            assert_eq!(clear_knees(basket, &bones), Vec3::ZERO);
        }
    }
}
