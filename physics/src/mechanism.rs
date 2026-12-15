//! A guided gate with a 1:1 counterweight. A taut, massless line lets us
//! eliminate the second body: the masses add for inertia and subtract for
//! gravity. The fixed scale is an ideal force transducer. It has no simulated
//! stroke, rope slack or feedback from the gate to the supported bodies.
use super::World;
use rapier3d::prelude::*;
use wire::{GATE, HZ, height};

pub(super) const GRAVITY: f32 = 9.81;
const GATE_KG: f32 = 90.;
const COUNTERWEIGHT_KG: f32 = 18.;
const INERTIA_KG: f32 = GATE_KG + COUNTERWEIGHT_KG;
const IMBALANCE_KG: f32 = GATE_KG - COUNTERWEIGHT_KG;
const HALF_HEIGHT: f32 = 1.8;
const TRAVEL: f32 = 3.5;

pub(super) fn install(
    bodies: &mut RigidBodySet,
    shapes: &mut ColliderSet,
    joints: &mut ImpulseJointSet,
) -> RigidBodyHandle {
    let closed = vector![0., height(GATE) + HALF_HEIGHT, GATE];
    let frame = bodies.insert(RigidBodyBuilder::fixed().translation(closed));
    let gate = bodies.insert(
        RigidBodyBuilder::dynamic()
            .translation(closed)
            .gravity_scale(IMBALANCE_KG / INERTIA_KG)
            // Refine stop impacts and stacked contacts locally at the 30 Hz tick.
            .additional_solver_iterations(12)
            .can_sleep(false),
    );
    // Leave 1 cm of clearance at each jamb of the 3.6 m opening.
    shapes.insert_with_parent(
        ColliderBuilder::cuboid(1.79, HALF_HEIGHT, 0.19).mass(INERTIA_KG),
        gate,
        bodies,
    );
    joints.insert(
        frame,
        gate,
        PrismaticJointBuilder::new(Vector::y_axis()).limits([0., TRAVEL]),
        true,
    );
    gate
}

impl World {
    /// Quasi-static load in kg. Count a body's weight once for a supporting
    /// contact on the plate's upper face, excluding side brushes and impacts
    /// with no upward impulse. Each movable body has one collider.
    pub(super) fn plate_load(&self) -> f32 {
        self.narrow
            .contact_pairs_with(self.plate)
            .filter_map(|pair| {
                let (other, sign) = if pair.collider1 == self.plate {
                    (pair.collider2, 1.)
                } else {
                    (pair.collider1, -1.)
                };
                let body = &self.bodies[self.shapes[other].parent()?];
                (body.is_enabled()
                    && pair.has_any_active_contact
                    && pair.manifolds.iter().any(|m| {
                        m.data.normal.y * sign > 0.85
                            && m.points.iter().any(|p| p.data.impulse > 0.)
                    }))
                .then(|| body.mass())
            })
            .sum()
    }

    pub(super) fn drive_gate(&mut self, balance_kg: f32, travel_ticks: u16) {
        // The previous solve supplies the reaction for this step. The arm
        // ratio balances gravity at the pack's rated load, with no switch.
        let leverage = IMBALANCE_KG / balance_kg;
        let tension = self.plate_load() * GRAVITY * leverage;
        let gate = &mut self.bodies[self.gate];
        gate.reset_forces(false);
        gate.add_force(vector![0., tension, 0.], true);
        // Rate the viscous brake at 2 m/s² of drag at nominal speed.
        let nominal_speed = TRAVEL * HZ as f32 / travel_ticks as f32;
        gate.set_linear_damping(2. / nominal_speed);
    }

    /// View.gate is bottom clearance / 3.5 m. Render and sound can follow
    /// the actual displacement, including reversals and stalls at obstacles.
    pub(super) fn opening(&self) -> f32 {
        let y = self.bodies[self.gate].translation().y - (height(GATE) + HALF_HEIGHT);
        (y / TRAVEL).clamp(0., 1.)
    }

    pub fn legacy_gate(&self) -> bool {
        self.bodies[self.gate].is_kinematic()
    }

    /// Versions 1–3 carried only normalized clearance and a latch flag.
    /// Seed the new body and guide once when rebuilding those old sites.
    pub fn migrate_gate(&mut self, fraction: f32, latched: bool) {
        let lift = if latched {
            TRAVEL
        } else {
            TRAVEL * fraction.clamp(0., 1.)
        };
        self.bodies[self.gate]
            .set_translation(vector![0., height(GATE) + HALF_HEIGHT + lift, GATE], true);
        if latched {
            self.catch_pawl();
        }
    }

    /// A stroke of the far lever transfers a finite impulse to the cable.
    /// The brake and gravity determine the rise. Repeated inputs cannot
    /// stack extra speed or advance a blocked guide.
    pub fn pump(&mut self) {
        let gate = &mut self.bodies[self.gate];
        let velocity = gate.linvel().y;
        let impulse = ((3.35 - velocity) * INERTIA_KG).clamp(0., 365.);
        gate.apply_impulse(vector![0., impulse, 0.], true);
    }

    /// A pawl on the guide can catch only teeth already passed. The lower
    /// limit persists with the other physical constraints in the checkpoint.
    pub fn catch_pawl(&mut self) {
        // The pawl has a 5 mm bevel. A passive guide can stop just shy
        // of the nominal final tooth at the upper limit.
        const PITCH: f32 = 0.125;
        const BEVEL: f32 = 0.005;
        let lift = ((self.opening() * TRAVEL + BEVEL) / PITCH).floor() * PITCH;
        self.joints.map_attached_joints_mut(self.gate, |_, _, _, joint| {
            if let Some(guide) = joint.data.as_prismatic_mut() {
                let min = guide.limits().map_or(0., |range| range.min);
                if lift > min {
                    guide.set_limits([lift, TRAVEL]);
                }
            }
        });
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use wire::{Layout, p};

    // Use a level, empty test yard. Only the contact patches and masses vary.
    fn opening_after_one_second(left_kg: f32, right_kg: f32) -> f32 {
        let map = Layout {
            plate: p(0., 34.),
            half_plate: 1.18,
            pen: p(-0.5, 34.),
            barrel: p(0.5, 34.),
            den: p(8., 37.),
            ..Layout::default()
        };
        let mut world = World::new(&map, left_kg, right_kg);
        let mut partial = 0.;
        for tick in 1..=4 * HZ {
            let (load, opening) = world.step(36., 46);
            let pos = world.bodies[world.gate].translation();
            let rise = pos.y - (height(GATE) + HALF_HEIGHT);
            assert!(pos.x.abs() < 0.001 && (pos.z - GATE).abs() < 0.001);
            assert!((-0.001..=TRAVEL + 0.001).contains(&rise));
            assert!((opening * TRAVEL - rise).abs() < 0.001);
            if tick == HZ {
                assert_eq!(load, left_kg + right_kg);
                partial = opening;
            }
        }
        let expected_stop = if left_kg + right_kg > 36. { 1. } else { 0. };
        assert_eq!(world.opening(), expected_stop);
        partial
    }

    #[test]
    fn two_light_loads_combine_and_more_weight_accelerates_the_same_gate() {
        assert_eq!(opening_after_one_second(20., 0.), 0.);
        assert_eq!(opening_after_one_second(0., 24.), 0.);
        assert_eq!(opening_after_one_second(0., 36.), 0.);
        let combined = opening_after_one_second(20., 24.);
        let heavier = opening_after_one_second(0., 58.);
        assert!(0. < combined && combined < heavier && heavier < 1.);
    }
}
