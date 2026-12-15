//! Counterbalanced slabs with force-limited drives. The paired weights cancel
//! gravity, leaving their combined inertia on the guide. See Rapier's motors
//! and travel limits at <https://rapier.rs/docs/user_guides/rust/joints/>.
use super::World;
use rapier3d::prelude::*;
use wire::valley::{DRIVES, LIFT, Lifts, gates, rises_in_daylight};

const HALF_HEIGHT: f32 = (LIFT + 1.) * 0.5;
const INERTIA_KG: f32 = 240.;
const DRIVE_N: f32 = 360.;
const SPEED_MPS: f32 = 0.72;
const RESPONSE_PER_S: f32 = 8.;

// The checkpoint already preserves the joint, its body handles and its motor.
// Identify the passage independently of Rapier's traversal order.
const TAG: u128 = 0x52494d00;
fn passage(joint: &ImpulseJoint) -> Option<usize> {
    let i = joint.data.user_data.checked_sub(TAG)?;
    (i < DRIVES as u128).then_some(i as usize)
}

pub(super) fn install(
    seed: u64,
    bodies: &mut RigidBodySet,
    shapes: &mut ColliderSet,
    joints: &mut ImpulseJointSet,
) {
    for (i, p) in gates(seed).iter().enumerate() {
        let open = rises_in_daylight(i);
        let lift = if open { LIFT } else { 0. };
        let seat = vector![p.center.x, p.base + HALF_HEIGHT, p.center.z];
        let frame = bodies.insert(RigidBodyBuilder::fixed().translation(seat));
        let door = bodies.insert(
            RigidBodyBuilder::dynamic()
                .translation(seat + Vector::y() * lift)
                .gravity_scale(0.)
                .additional_solver_iterations(8),
        );
        // Leave a centimetre at either jamb. The opposing stops hold the
        // slab even when a distant doorway has no streamed ground tile.
        let w = p.half_width - 0.01;
        let (x, z) = if p.outward.x == 0. {
            (w, 0.8)
        } else {
            (0.8, w)
        };
        shapes.insert_with_parent(
            ColliderBuilder::cuboid(x, HALF_HEIGHT, z).mass(INERTIA_KG),
            door,
            bodies,
        );
        let mut guide = PrismaticJointBuilder::new(Vector::y_axis())
            .limits([0., LIFT])
            .motor_velocity(if open { SPEED_MPS } else { -SPEED_MPS }, RESPONSE_PER_S)
            .motor_max_force(DRIVE_N)
            .build();
        guide.data.user_data = TAG + i as u128;
        joints.insert(frame, door, guide, true);
    }
}

impl World {
    /// Daylight reverses a motor. Contact and the guide determine slab motion.
    pub fn sun_doors(&mut self, daylight: bool) {
        for (_, joint) in self.joints.iter_mut() {
            if let Some(i) = passage(joint) {
                let open = daylight == rises_in_daylight(i);
                let speed = if open { SPEED_MPS } else { -SPEED_MPS };
                let guide = joint.data.as_prismatic_mut().expect("perimeter guide");
                let changed = guide.motor().expect("perimeter drive").target_vel != speed;
                if changed {
                    guide.set_motor_velocity(speed, RESPONSE_PER_S);
                }
                // Sleeping is valid only at a travel stop. A stalled slab
                // must keep its load when the supporting body slips out.
                let seat = self.bodies[joint.body1].translation().y;
                let slab = &mut self.bodies[joint.body2];
                let lift = slab.translation().y - seat;
                if changed || (if open { LIFT - lift } else { lift }) > 0.002 {
                    slab.wake_up(true);
                }
            }
        }
    }

    /// Clear height above each sill in metres, including a stalled slab.
    pub fn door_lifts(&self) -> Lifts {
        let mut lifts = [0.; DRIVES];
        for (_, joint) in self.joints.iter() {
            if let Some(i) = passage(joint) {
                let y = self.bodies[joint.body2].translation().y;
                lifts[i] = (y - self.bodies[joint.body1].translation().y).clamp(0., LIFT);
            }
        }
        lifts
    }

    /// Initialize an empty clock fixture at a stop. Never called during travel.
    pub fn set_daylight(&mut self, daylight: bool) {
        self.sun_doors(daylight);
        for (_, joint) in self.joints.iter() {
            if let Some(i) = passage(joint) {
                let lift = if daylight == rises_in_daylight(i) {
                    LIFT
                } else {
                    0.
                };
                let seat = *self.bodies[joint.body1].translation();
                let slab = &mut self.bodies[joint.body2];
                slab.set_translation(seat + Vector::y() * lift, true);
                slab.set_linvel(Vector::zeros(), true);
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use wire::{HZ, Layout, P, p, valley::PORTALS};

    fn world(seed: u64) -> World {
        let map = Layout {
            seed,
            plate: p(0., 34.),
            half_plate: 1.18,
            den: p(8., 37.),
            ..Layout::default()
        };
        World::new(&map, 0., 0.)
    }

    fn run(world: &mut World, seconds: u32, daylight: bool) {
        for _ in 0..seconds * HZ {
            world.sun_doors(daylight);
            world.step(36., 46);
        }
    }

    #[test]
    fn a_traveller_supports_one_slab_until_they_walk_out() {
        for (seed, i, daylight) in [(7, 0, true), (11, 4, true), (29, 5, false)] {
            let mut w = world(seed);
            let portal = gates(seed)[i];
            w.set_daylight(daylight);
            w.place(0, portal.center, true);
            run(&mut w, 3, daylight);
            run(&mut w, 2, !daylight);
            assert!((2. ..LIFT).contains(&w.door_lifts()[i]));
            run(&mut w, 8, !daylight);
            let lifts = w.door_lifts();
            assert!((1.70..1.80).contains(&lifts[i]), "door {i}, {lifts:?}");
            for (j, &lift) in lifts.iter().enumerate() {
                if i != j {
                    let target = if rises_in_daylight(j) == daylight {
                        0.
                    } else {
                        LIFT
                    };
                    assert!((lift - target).abs() < 0.01, "door {j}, {lifts:?}");
                }
            }
            assert!((w.read(0, 0.).y - portal.base).abs() < 0.04);
            for _ in 0..HZ {
                w.sun_doors(!daylight);
                w.drive(0, portal.outward * -2.5);
                w.step(36., 46);
            }
            w.drive(0, P::default());
            run(&mut w, 4, !daylight);
            assert!((w.read(0, 0.).pos - portal.center).dot(portal.outward) < -1.2);
            assert!(
                w.door_lifts()[i] < 0.01,
                "door {i}, {:?}, traveller {:?}",
                w.door_lifts(),
                w.read(0, 0.)
            );
        }
    }

    #[test]
    fn outer_passages_trade_places_at_night_and_dawn() {
        let seed = 17;
        let mut w = world(seed);
        let doors = gates(seed);
        let exterior = &doors[PORTALS.len()..];
        // Check installation before any fixture or drive updates.
        assert_eq!(&w.door_lifts()[PORTALS.len()..], &[LIFT, 0.]);
        for (daylight, direction) in [(true, 1.), (false, 1.), (false, -1.), (true, -1.)] {
            run(&mut w, 9, daylight);
            for (slot, portal) in exterior.iter().enumerate() {
                w.place(
                    slot,
                    portal.center - portal.outward * (2.2 * direction),
                    true,
                );
            }
            for _ in 0..2 * HZ {
                for (slot, portal) in exterior.iter().enumerate() {
                    w.drive(slot, portal.outward * (2. * direction));
                }
                w.step(36., 46);
            }
            for (slot, portal) in exterior.iter().enumerate() {
                let travel = direction * portal.offset(w.read(slot, 0.).pos).0;
                let open = daylight == (slot == 0);
                assert!(
                    if open { travel > 1. } else { travel < -1. },
                    "outer door {slot}, travel {travel}, daylight {daylight}, direction {direction}"
                );
                w.place(slot, portal.center, false);
            }
        }
    }

    #[test]
    fn a_closed_door_blocks_both_directions_and_dawn_restores_passage() {
        let mut w = world(7);
        for direction in [1., -1.] {
            w.set_daylight(false);
            for (i, portal) in PORTALS.iter().enumerate() {
                w.place(i, portal.center - portal.outward * (direction * 2.2), true);
            }
            for open in [false, true] {
                run(&mut w, if open { 9 } else { 1 }, open);
                for _ in 0..2 * HZ {
                    for (i, portal) in PORTALS.iter().enumerate() {
                        w.drive(i, portal.outward * (direction * 2.));
                    }
                    w.step(36., 46);
                }
                for (i, portal) in PORTALS.iter().enumerate() {
                    w.drive(i, P::default());
                    let delta = w.read(i, 0.).pos - portal.center;
                    let travel = direction * delta.dot(portal.outward);
                    assert!(
                        if open { travel > 1. } else { travel < -1. },
                        "portal {i}, travel {travel}, open {open}"
                    );
                }
            }
            for (i, portal) in PORTALS.iter().enumerate() {
                w.place(i, portal.center, false);
            }
        }
    }
}
