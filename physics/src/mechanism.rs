//! A guided gate with a 1:1 counterweight. A taut, massless line lets us
//! eliminate the second body: the masses add for inertia and subtract for
//! gravity. The fixed scale is an ideal force transducer. It has no simulated
//! stroke, rope slack or feedback from the gate to the supported bodies.
use super::World;
use rapier3d::prelude::*;
use wire::{GATE, HZ, height};

pub(super) const GRAVITY: f32 = 9.81;
pub(super) const GATE_KG: f32 = 90.;
pub(super) const COUNTERWEIGHT_KG: f32 = 18.;
pub(super) const INERTIA_KG: f32 = GATE_KG + COUNTERWEIGHT_KG;
pub(super) const IMBALANCE_KG: f32 = GATE_KG - COUNTERWEIGHT_KG;
const HALF_HEIGHT: f32 = 1.8;
const TRAVEL: f32 = 3.5;

fn closed_gate(seed: u64) -> Vector<f32> {
    vector![0., height(seed, GATE) + HALF_HEIGHT, GATE]
}

pub(super) fn install(
    seed: u64,
    bodies: &mut RigidBodySet,
    shapes: &mut ColliderSet,
    joints: &mut ImpulseJointSet,
) -> RigidBodyHandle {
    hang(
        bodies,
        shapes,
        joints,
        Shutter {
            seat: closed_gate(seed),
            // Leave 1 cm of clearance at each jamb of the 3.6 m opening.
            half: vector![1.79, HALF_HEIGHT, 0.19],
            travel: TRAVEL,
            counterweight_kg: COUNTERWEIGHT_KG,
            tag: 0,
            can_sleep: false,
        },
    )
}

pub(super) struct Shutter {
    pub seat: Vector<f32>,
    pub half: Vector<f32>,
    pub travel: f32,
    pub counterweight_kg: f32,
    pub tag: u128,
    pub can_sleep: bool,
}

pub(super) fn hang(
    bodies: &mut RigidBodySet,
    shapes: &mut ColliderSet,
    joints: &mut ImpulseJointSet,
    shutter: Shutter,
) -> RigidBodyHandle {
    let frame = bodies.insert(RigidBodyBuilder::fixed().translation(shutter.seat));
    let inertia = GATE_KG + shutter.counterweight_kg;
    let imbalance = GATE_KG - shutter.counterweight_kg;
    let gate = bodies.insert(
        RigidBodyBuilder::dynamic()
            .translation(shutter.seat)
            .gravity_scale(imbalance / inertia)
            // Refine stop impacts and stacked contacts locally at the 30 Hz tick.
            .additional_solver_iterations(12)
            .user_data(shutter.tag)
            .can_sleep(shutter.can_sleep),
    );
    let half = shutter.half;
    shapes.insert_with_parent(
        ColliderBuilder::cuboid(half.x, half.y, half.z).mass(inertia),
        gate,
        bodies,
    );
    let mut guide = PrismaticJointBuilder::new(Vector::y_axis())
        .limits([0., shutter.travel])
        .build();
    guide.data.user_data = shutter.tag;
    joints.insert(frame, gate, guide, true);
    gate
}

impl World {
    /// Quasi-static load in kg. Count a body's weight once for a supporting
    /// contact on the plate's upper face, excluding side brushes and impacts
    /// with no upward impulse. Each movable body has one collider.
    pub(super) fn supported_kg(&self, plate: ColliderHandle) -> f32 {
        self.narrow
            .contact_pairs_with(plate)
            .filter_map(|pair| {
                let (other, sign) = if pair.collider1 == plate {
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

    pub(super) fn plate_load(&self) -> f32 {
        self.supported_kg(self.plate)
    }

    pub(super) fn counterweight(&mut self, id: RigidBodyHandle, effort_kg: f32, balance_kg: f32) {
        // The previous solve supplies the reaction for this step. The arm
        // ratio balances gravity at the pack's rated load, with no switch.
        let leverage = IMBALANCE_KG / balance_kg;
        let force = effort_kg * GRAVITY * leverage;
        let gate = &mut self.bodies[id];
        if gate.is_sleeping() && gate.user_force().y == force {
            return;
        }
        gate.reset_forces(true);
        gate.add_force(vector![0., force, 0.], true);
    }

    pub(super) fn drive_gate(&mut self, balance_kg: f32, travel_ticks: u16) {
        self.counterweight(self.gate, self.plate_load(), balance_kg);
        // Rate the viscous brake at 2 m/s² of drag at nominal speed.
        let nominal_speed = TRAVEL * HZ as f32 / travel_ticks as f32;
        self.bodies[self.gate].set_linear_damping(2. / nominal_speed);
    }

    /// View.gate is bottom clearance / 3.5 m. Render and sound can follow
    /// the actual displacement, including reversals and stalls at obstacles.
    pub(super) fn opening(&self) -> f32 {
        let seat = closed_gate(self.land.seed).y;
        let y = self.bodies[self.gate].translation().y;
        // Compare in the body's coordinates first. At some elevations
        // (seat + TRAVEL) - seat rounds just short of the upper stop.
        if y >= seat + TRAVEL {
            1.
        } else {
            ((y - seat) / TRAVEL).clamp(0., 1.)
        }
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
        let center = closed_gate(self.land.seed) + Vector::y() * lift;
        self.bodies[self.gate].set_translation(center, true);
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
        self.ratchet(self.gate, self.opening() * TRAVEL, 0.125);
    }

    pub(super) fn ratchet(&mut self, gate: RigidBodyHandle, height: f32, pitch: f32) -> bool {
        // The pawl has a 5 mm bevel. A passive guide can stop just shy
        // of the nominal final tooth at the upper limit.
        const BEVEL: f32 = 0.005;
        let lift = ((height + BEVEL) / pitch).floor() * pitch;
        if lift <= 0. {
            return false;
        }
        let mut engaged = false;
        self.joints.map_attached_joints_mut(gate, |_, _, _, joint| {
            if let Some(guide) = joint.data.as_prismatic_mut() {
                let stops = guide.limits().expect("guided shutter");
                if lift > stops.min {
                    guide.set_limits([lift.min(stops.max), stops.max]);
                    engaged = true;
                }
            }
        });
        engaged
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use wire::{Layout, RAMP_END, RAMP_START, p, region, terrain};

    #[test]
    fn walker_and_barrel_cross_both_ramp_joints_in_each_direction() {
        let map = Layout {
            plate: p(0., 34.),
            half_plate: 1.18,
            barrel: p(4., 32.),
            den: p(8., 37.),
            prize: p(1., 48.),
            ..Layout::default()
        };
        let low = terrain::NORTH - 1.;
        let high = RAMP_END + 2.;
        let grade =
            (height(map.seed, RAMP_END) - height(map.seed, RAMP_START)) / (RAMP_END - RAMP_START);
        for id in [0, crate::WEIGHT] {
            let mut world = World::new(&map, 0., 58.);
            world.place(id, p(0., low), true);
            for (speed, end) in [(4., high), (-4., low)] {
                let mut crossed = false;
                for _ in 0..8 * HZ {
                    world.drive(id, p(0., speed));
                    world.step(36., 46);
                    let a = world.read(id, 0.);
                    let floor = region::height(map.seed, a.pos.x, a.pos.z);
                    // An upright barrel bears on the higher rim of its
                    // circular base. Its centreline is clear of the ramp.
                    let rim = if id == crate::WEIGHT {
                        0.38 * grade
                    } else {
                        0.
                    };
                    assert!(
                        (-0.02..=0.06 + rim).contains(&(a.y - floor)),
                        "body {id} detached from ramp at {a:?}, floor {floor}"
                    );
                    if (a.pos.z - end) * speed >= 0. {
                        crossed = true;
                        break;
                    }
                }
                assert!(crossed, "body {id} blocked moving toward z={end}");
            }
        }
    }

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
        let top = world.shapes[world.plate].compute_aabb().maxs.y;
        assert!((top - height(map.seed, map.plate.z) - 0.012).abs() < 0.0001);
        let mut partial = 0.;
        for tick in 1..=4 * HZ {
            let (load, opening) = world.step(36., 46);
            let pos = world.bodies[world.gate].translation();
            let rise = pos.y - (height(map.seed, GATE) + HALF_HEIGHT);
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
