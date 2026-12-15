//! High district counterweight. The sled moves on a horizontal rail with
//! real vertical play: the pan, not the rail, supports the load. The spring
//! and the guide's single tooth give the lift physical memory.
//! <https://rapier.rs/docs/user_guides/rust/joints/>
use super::{World, mechanism};
use rapier3d::prelude::*;
use wire::valley::Portal;
use wire::valley::lock::{
    DEPTH, HEIGHT, LIFT, MASS, PAN, PAN_TOP, PRELOAD_KG, RATE, ROLL, RUN, STOP, State, site,
};
use wire::{Actor, p};

#[cfg(test)]
mod tests;

const SHUTTER: u128 = 0x4849474801;
pub(super) const PLATE: u128 = 0x4849474802;
const STONE: u128 = 0x4849474803;
pub(super) const RAIL: u128 = 0x4849474804;
const SHORTCUT: u128 = 0x4849474805;

pub(super) fn has_catch(tag: u128) -> bool {
    matches!(tag, SHUTTER | SHORTCUT)
}

#[derive(Clone, Copy)]
pub(super) struct Rig {
    gate: RigidBodyHandle,
    shortcut: RigidBodyHandle,
    pan: ColliderHandle,
    stone: RigidBodyHandle,
}

impl World {
    fn shutter(
        &mut self,
        portal: Portal,
        travel: f32,
        counterweight_kg: f32,
        tag: u128,
    ) -> RigidBodyHandle {
        let half = HEIGHT * 0.5;
        let width = portal.half_width - 0.01;
        let size = if portal.outward.x == 0. {
            vector![width, half, DEPTH * 0.5]
        } else {
            vector![DEPTH * 0.5, half, width]
        };
        mechanism::hang(
            &mut self.bodies,
            &mut self.shapes,
            &mut self.joints,
            mechanism::Shutter {
                seat: vector![portal.center.x, portal.base + half, portal.center.z],
                half: size,
                travel,
                counterweight_kg,
                tag,
                can_sleep: true,
            },
        )
    }

    pub(super) fn install_lock(&mut self) {
        let s = site(self.land.seed);
        let gate = self.shutter(s.gate, LIFT, mechanism::COUNTERWEIGHT_KG, SHUTTER);
        let rate_n_per_m = RATE * mechanism::GRAVITY * mechanism::IMBALANCE_KG / PRELOAD_KG;
        // Critical damping prevents bouncing through a tooth at partial load.
        self.bodies[gate].set_linear_damping(2. * (rate_n_per_m / mechanism::INERTIA_KG).sqrt());

        // A second weight, twice the shutter's mass, hangs behind the
        // shortcut. Its opposing pin holds the stroke at zero until the
        // pressure gate's catch pulls it free.
        let shortcut = self.shutter(s.shortcut, 0., 2. * mechanism::GATE_KG, SHORTCUT);
        self.bodies[shortcut].set_linear_damping(1.2);
        // The flat stone foot seats in a groove below the uneven apron.
        // Exclude only survey triangles. People and cargo still bear on it.
        let slab = self.bodies[shortcut].colliders()[0];
        self.shapes[slab]
            .set_collision_groups(InteractionGroups::new(Group::ALL, !super::land::GROUND));

        let top = s.gate.base + PAN_TOP;
        let z0 = s.ballast.z - ROLL;
        let z1 = s.plate.z - PAN;
        // Keep both bearing surfaces loaded even after the surrounding
        // ground tile streams out. Their top faces meet without overlap.
        self.shapes.insert(
            ColliderBuilder::cuboid(ROLL + 0.06, 0.08, (z1 - z0) * 0.5)
                .translation(vector![s.plate.x, top - 0.08, (z0 + z1) * 0.5])
                .user_data(RAIL),
        );
        let pan = self.shapes.insert(
            ColliderBuilder::cuboid(PAN, 0.08, PAN)
                .translation(vector![s.plate.x, top - 0.08, s.plate.z])
                .user_data(PLATE),
        );

        let rail = self
            .bodies
            .insert(RigidBodyBuilder::fixed().translation(vector![
                s.plate.x,
                top + ROLL,
                s.plate.z
            ]));
        let stone = self.bodies.insert(
            RigidBodyBuilder::dynamic()
                .translation(vector![s.ballast.x, top + ROLL, s.ballast.z])
                .additional_solver_iterations(4)
                .user_data(STONE),
        );
        let bevel = 0.04;
        let core = ROLL - bevel;
        self.shapes.insert_with_parent(
            ColliderBuilder::round_cuboid(core, core, core, bevel)
                .mass(MASS)
                .friction(0.36),
            stone,
            &mut self.bodies,
        );
        // The buffers are end stops on the carriage. No collider blocks
        // access to the back face, so the stone can be pushed back too.
        let mut track = GenericJointBuilder::new(JointAxesMask::ANG_AXES | JointAxesMask::LIN_X)
            .limits(JointAxis::LinZ, [-RUN, STOP])
            .build();
        track.user_data = RAIL;
        self.joints.insert(rail, stone, track, true);
        self.lock = Some(Rig {
            gate,
            shortcut,
            pan,
            stone,
        });
    }

    pub(super) fn restored_lock(&self) -> Option<Rig> {
        // Old ports are rebound to a new survey during migration. The
        // checkpoint already owns every pose, contact and joint limit.
        let body = |tag| {
            self.bodies
                .iter()
                .find(|(_, b)| b.user_data == tag)
                .map(|(h, _)| h)
        };
        Some(Rig {
            gate: body(SHUTTER)?,
            shortcut: body(SHORTCUT)?,
            stone: body(STONE)?,
            pan: self.shapes.iter().find(|(_, c)| c.user_data == PLATE)?.0,
        })
    }

    fn clearance(&self, gate: RigidBodyHandle, portal: Portal) -> f32 {
        let seat = portal.base + HEIGHT * 0.5;
        (self.bodies[gate].translation().y - seat).clamp(0., LIFT)
    }

    pub(super) fn drive_lock(&mut self) {
        if let Some(r) = self.lock {
            let spring = self.clearance(r.gate, site(self.land.seed).gate) * RATE;
            self.counterweight(r.gate, self.supported_kg(r.pan) - spring, PRELOAD_KG);
        }
    }

    pub(super) fn catch_lock(&mut self) {
        let Some(r) = self.lock else { return };
        let raised = self.clearance(r.gate, site(self.land.seed).gate);
        if self.ratchet(r.gate, raised, LIFT) {
            self.joints
                .map_attached_joints_mut(r.shortcut, |_, _, _, j| {
                    j.data
                        .as_prismatic_mut()
                        .expect("shortcut guide")
                        .set_limits([0., LIFT]);
                });
            self.bodies[r.shortcut].wake_up(true);
        }
    }

    pub fn lock_state(&self) -> State {
        let Some(r) = self.lock else {
            return State::default();
        };
        let stone = &self.bodies[r.stone];
        let q = stone.translation();
        let s = site(self.land.seed);
        let caught = self.joints.attached_joints(r.gate).any(|(_, _, _, j)| {
            j.data
                .as_prismatic()
                .and_then(|g| g.limits())
                .is_some_and(|limit| limit.min > 0.)
        });
        State {
            lift: self.clearance(r.gate, s.gate),
            shortcut_lift: self.clearance(r.shortcut, s.shortcut),
            load: self.supported_kg(r.pan),
            caught,
            ballast: Actor {
                pos: p(q.x, q.z),
                y: q.y - ROLL,
                alive: stone.is_enabled(),
                moving: stone.linvel().norm() > 0.08,
                ..Actor::default()
            },
        }
    }
}
