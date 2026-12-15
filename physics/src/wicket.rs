//! Two independent timber leaves. A hinge stop resists pressure from
//! the low side. No spring resets the passage when travellers move away.
//! <https://rapier.rs/docs/user_guides/rust/joints/#revolute-joint>
use super::World;
use rapier3d::prelude::*;
use std::f32::consts::FRAC_PI_2;
use wire::valley::wicket::{Angles, CLEAR, COUNT, HEIGHT, THICK, sites};

// About 3 cm of solid timber and the iron straps, per square metre.
const KG_PER_M2: f32 = 20.;
// Keep the handle lookup in the saved joint graph, just as for the shutters.
const TAG: u128 = 0x57494300;

#[cfg(test)]
mod tests;

impl World {
    pub(super) fn install_wickets(&mut self) {
        for (site, &w) in sites(self.land.seed).iter().enumerate() {
            let n = w.outward;
            for i in 0..2 {
                let pin = w.hinge(i);
                let arm = (w.tip(i, 0.) - pin) * 0.5;
                let seat = vector![pin.x, w.base + HEIGHT * 0.5, pin.z];
                let offset = vector![arm.x, 0., arm.z];
                let jamb = self
                    .bodies
                    .insert(RigidBodyBuilder::fixed().translation(seat));
                let leaf = self.bodies.insert(
                    RigidBodyBuilder::dynamic()
                        .translation(seat + offset)
                        .angular_damping(2.4)
                        .additional_solver_iterations(4)
                        .sleeping(true),
                );
                let h = THICK * 0.5;
                self.shapes.insert_with_parent(
                    ColliderBuilder::cuboid(
                        arm.x.abs() + h * n.x.abs(),
                        HEIGHT * 0.5,
                        arm.z.abs() + h * n.z.abs(),
                    )
                    .mass(arm.len() * 2. * HEIGHT * KG_PER_M2)
                    .friction(0.36),
                    leaf,
                    &mut self.bodies,
                );
                // Choose the pin direction so positive rotation carries the
                // leading edge downstream on either side of any cardinal seam.
                let axis = if arm.z * n.x - arm.x * n.z > 0. {
                    Vector::y_axis()
                } else {
                    -Vector::y_axis()
                };
                // Reserve one jamb clearance at the leading edge as well
                // as the pin. The stop can flex under a shove without
                // swinging past the frame or clipping the stone.
                let stop = FRAC_PI_2 - ((CLEAR - h) / (arm.len() * 2.)).asin();
                let mut hinge = RevoluteJointBuilder::new(axis)
                    .local_anchor2(Point::from(-offset))
                    .limits([0., stop])
                    .build();
                hinge.data.user_data = TAG + (site * 2 + i) as u128;
                self.joints.insert(jamb, leaf, hinge, false);
            }
        }
    }

    /// Rotation in radians measured from the closed position at each pin.
    pub fn wicket_angles(&self) -> Angles {
        let mut angles = [[0.; 2]; COUNT];
        for (_, joint) in self.joints.iter() {
            let Some(slot) = joint.data.user_data.checked_sub(TAG) else {
                continue;
            };
            if slot < (COUNT * 2) as u128 {
                let i = slot as usize;
                let hinge = joint.data.as_revolute().expect("wicket hinge");
                angles[i / 2][i % 2] = hinge
                    .angle(
                        self.bodies[joint.body1].rotation(),
                        self.bodies[joint.body2].rotation(),
                    )
                    .clamp(0., FRAC_PI_2);
            }
        }
        angles
    }
}
