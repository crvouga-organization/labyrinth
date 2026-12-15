//! All lengths in metres, masses in kg. The last three stable body slots are props/inhabitants.
mod land;
mod lock;
mod mechanism;
mod perimeter;
mod regrowth;
mod transplant;
mod voyage;
mod wicket;
use rapier3d::{
    parry::shape::{HeightField, HeightFieldCellStatus, HeightFieldFlags},
    prelude::*,
};
use serde::{Deserialize, Serialize};
use wire::{Actor, HZ, Layout, P, height, p};
use wire::{region, terrain};
pub const WEIGHT: usize = 4;
pub const GRAZER: usize = 5;
pub const STALKER: usize = 6;
#[derive(Serialize, Deserialize)]
pub struct World {
    #[serde(skip)]
    land: land::Land,
    #[serde(skip)]
    voyage: voyage::Voyage,
    #[serde(skip)]
    lock: Option<lock::Rig>,
    #[serde(skip)]
    pipe: PhysicsPipeline,
    islands: IslandManager,
    broad: DefaultBroadPhase,
    narrow: NarrowPhase,
    bodies: RigidBodySet,
    shapes: ColliderSet,
    joints: ImpulseJointSet,
    multi: MultibodyJointSet,
    ccd: CCDSolver,
    plate: ColliderHandle,
    gate: RigidBodyHandle,
    ids: [RigidBodyHandle; 7],
}
impl World {
    pub fn new(m: &Layout, grazer_kg: f32, weight_kg: f32) -> Self {
        let mut bodies = RigidBodySet::new();
        let mut shapes = ColliderSet::new();
        let mut block = |x: f32, y: f32, z: f32, a: f32, b: f32, c: f32| {
            shapes.insert(
                ColliderBuilder::cuboid(a, b, c)
                    .translation(vector![x, y, z])
                    .friction(0.75)
                    .build(),
            )
        };
        let shaft = wire::port::shaft(m.seed);
        for r in &m.blocks {
            // Navigation reserves the span. Voyage installs its true round
            // cross section, with space below for water and drifting cargo.
            if r.center == shaft.center && r.half == shaft.half {
                continue;
            }
            block(
                r.center.x,
                (r.top - 64.) / 2.,
                r.center.z,
                r.half.x,
                (r.top + 64.) / 2.,
                r.half.z,
            );
        }
        // The approach, incline and plate meet at the same heights used by
        // the survey. Keep the top faces aligned even as the works rise.
        let toe = wire::RAMP_START;
        let apron = (toe - terrain::NORTH) * 0.5;
        block(0., height(m.seed, toe) - 1., toe - apron, 14., 1., apron);
        let (x, z, h) = (m.plate.x, m.plate.z, m.half_plate);
        let floor = height(m.seed, z);
        let mut slab = |a: f32, b: f32, c: f32, d: f32, dy: f32| {
            block(
                (a + b) * 0.5,
                floor - 0.5 + dy,
                (c + d) * 0.5,
                (b - a) * 0.5,
                0.5,
                (d - c) * 0.5,
            )
        };
        slab(-14., 14., land::LANDING_END, z - h, 0.);
        slab(-14., 14., z + h, 56., 0.);
        slab(-14., x - h, z - h, z + h, 0.);
        slab(x + h, 14., z - h, z + h, 0.);
        let plate = slab(x - h, x + h, z - h, z + h, 0.012);
        land::fine(m.seed, &mut shapes);
        let mut joints = ImpulseJointSet::new();
        let gate = mechanism::install(m.seed, &mut bodies, &mut shapes, &mut joints);
        let ids = std::array::from_fn(|i| {
            let (q, r, y, kg) = match i {
                WEIGHT => (m.barrel, 0.38, 0.51, weight_kg),
                GRAZER => (m.pen, 0.31, 0.45, grazer_kg),
                STALKER => (m.den, 0.38, 0.68, 85.),
                _ => (p(0., 0.), 0.31, 0.88, 72.),
            };
            let body = bodies.insert(
                RigidBodyBuilder::dynamic()
                    .lock_rotations()
                    // As the upright cask comes off its leading rim the base
                    // can fall four centimetres in one step. Predict contact
                    // before the rim penetrates the next face.
                    .soft_ccd_prediction(if i == WEIGHT { 0.04 } else { 0. })
                    .can_sleep(false)
                    .enabled(i >= WEIGHT && kg > 0.)
                    .translation(vector![
                        q.x,
                        region::height(m.seed, q.x, q.z) + y + 0.02,
                        q.z
                    ])
                    .build(),
            );
            let shape = if i == WEIGHT {
                // Match the 33 cm foot of the cask in client/src/craft.rs.
                // Its taper lets the rim ride over the 12 mm scale lip
                // while keeping the full side radius and standing height.
                const FOOT: f32 = 0.33;
                let rim = r - FOOT;
                ColliderBuilder::round_cylinder(y - rim, FOOT, rim)
            } else {
                ColliderBuilder::capsule_y(y - r, r)
            };
            shapes.insert_with_parent(
                shape
                    .mass(kg.max(0.1))
                    .friction(if i == WEIGHT { 0.65 } else { 0. })
                    .build(),
                body,
                &mut bodies,
            );
            body
        });
        perimeter::install(m.seed, &mut bodies, &mut shapes, &mut joints);
        let mut world = Self {
            voyage: voyage::Voyage::install(&mut bodies, &mut shapes, m),
            lock: None,
            land: land::Land::default(),
            pipe: PhysicsPipeline::new(),
            islands: IslandManager::new(),
            broad: DefaultBroadPhase::new(),
            narrow: NarrowPhase::new(),
            bodies,
            shapes,
            joints,
            multi: MultibodyJointSet::new(),
            ccd: CCDSolver::new(),
            plate,
            gate,
            ids,
        };
        world.land.seed = m.seed;
        world.install_wickets();
        world.install_lock();
        world
    }
    pub fn place(&mut self, id: usize, q: P, enabled: bool) {
        let mut bottom = wire::port::floor(self.land.seed, q);
        if wire::harbor::aboard(q, self.deck_origin()) || wire::flagship::aboard(self.land.seed, q)
        {
            bottom = wire::harbor::DECK;
        } else {
            if wire::region::sea_depth(self.land.seed, q) > 0. {
                bottom = bottom.max(wire::harbor::SEA - voyage::SWIM_DRAFT);
            }
            if id < wire::MAX
                && let Some(stage) = wire::inlet::water(self.land.seed, q)
            {
                bottom = bottom.max(stage - voyage::SWIM_DRAFT);
            }
        }
        let body = &mut self.bodies[self.ids[id]];
        body.set_enabled(enabled);
        body.set_translation(
            vector![
                q.x,
                bottom + [0.88, 0.88, 0.88, 0.88, 0.51, 0.45, 0.68][id] + 0.02,
                q.z
            ],
            true,
        );
        body.set_linvel(Vector::zeros(), true);
    }
    pub fn drive(&mut self, id: usize, v: P) {
        let rise = self.walking_rise(id, v);
        let b = &mut self.bodies[self.ids[id]];
        b.set_linvel(vector![v.x, rise, v.z], true);
    }
    pub fn read(&self, id: usize, yaw: f32) -> Actor {
        let b = &self.bodies[self.ids[id]];
        let a = b.translation();
        Actor {
            pos: p(a.x, a.z),
            y: a.y - [0.88, 0.88, 0.88, 0.88, 0.51, 0.45, 0.68][id],
            yaw,
            alive: b.is_enabled(),
            moving: p(b.linvel().x, b.linvel().z).len() > 0.14,
        }
    }
    /// Return the newly supported kilograms and the gate's actual fraction of travel.
    pub fn step(&mut self, balance_kg: f32, travel_ticks: u16) -> (f32, f32) {
        self.drive_gate(balance_kg, travel_ticks);
        self.drive_lock();
        self.follow_ground();
        let params = IntegrationParameters {
            dt: 1. / HZ as f32,
            ..default_params()
        };
        self.pipe.step(
            &vector![0., -mechanism::GRAVITY, 0.],
            &params,
            &mut self.islands,
            &mut self.broad,
            &mut self.narrow,
            &mut self.bodies,
            &mut self.shapes,
            &mut self.joints,
            &mut self.multi,
            &mut self.ccd,
            None,
            &(),
            &(),
        );
        self.catch_lock();
        (self.plate_load(), self.opening())
    }
}
fn default_params() -> IntegrationParameters {
    IntegrationParameters::default()
}
