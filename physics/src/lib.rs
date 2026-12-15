//! All lengths in metres, masses in kg. The last three stable body slots are props/inhabitants.
use rapier3d::{
    parry::shape::{HeightField, HeightFieldCellStatus, HeightFieldFlags},
    prelude::*,
};
use serde::{Deserialize, Serialize};
use wire::{Actor, GATE, HZ, Layout, P, height, p};
use wire::{ground, terrain};
pub const WEIGHT: usize = 4;
pub const GRAZER: usize = 5;
pub const STALKER: usize = 6;
#[derive(Serialize, Deserialize)]
pub struct World {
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
        for r in &m.blocks {
            block(
                r.center.x,
                (r.top - 2.) / 2.,
                r.center.z,
                r.half.x,
                (r.top + 2.) / 2.,
                r.half.z,
            );
        }
        block(0., -1., 9., 16., 1., 1.);
        let (x, z, h) = (m.plate.x, m.plate.z, m.half_plate);
        let floor = height(z);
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
        slab(-16., 16., 24., z - h, 0.);
        slab(-16., 16., z + h, 60., 0.);
        slab(-16., x - h, z - h, z + h, 0.);
        slab(x + h, 16., z - h, z + h, 0.);
        let plate = slab(x - h, x + h, z - h, z + h, 0.012);
        let width = terrain::BANK * 2.;
        let length = terrain::NORTH - terrain::SOUTH;
        let heights = nalgebra::DMatrix::from_fn(
            (length / terrain::SPACING) as usize + 1,
            (width / terrain::SPACING) as usize + 1,
            |row, col| {
                terrain::survey(
                    col as f32 * terrain::SPACING - terrain::BANK,
                    row as f32 * terrain::SPACING + terrain::SOUTH,
                )
            },
        );
        let mut hills = HeightField::with_flags(
            heights,
            vector![width, 1., length],
            HeightFieldFlags::FIX_INTERNAL_EDGES,
        );
        hills
            .cells_statuses_mut()
            .fill(HeightFieldCellStatus::ZIGZAG_SUBDIVISION);
        shapes.insert(
            ColliderBuilder::new(SharedShape::new(hills))
                .translation(vector![0., 0., terrain::SOUTH + length * 0.5])
                .build(),
        );
        let angle = -0.2_f32.atan();
        shapes.insert(
            ColliderBuilder::cuboid(16., 0.5, 7. * 1.04_f32.sqrt() + 0.02)
                .rotation(vector![angle, 0., 0.])
                .translation(vector![
                    0.,
                    1.4 - 0.5 * angle.cos(),
                    17. - 0.5 * angle.sin()
                ])
                .build(),
        );
        let gate = bodies.insert(
            RigidBodyBuilder::kinematic_position_based()
                .translation(vector![0., floor + 1.8, GATE])
                .build(),
        );
        shapes.insert_with_parent(
            ColliderBuilder::cuboid(1.85, 1.8, 0.19).build(),
            gate,
            &mut bodies,
        );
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
                    .can_sleep(false)
                    .enabled(i >= WEIGHT && kg > 0.)
                    .translation(vector![q.x, ground(q.x, q.z) + y + 0.02, q.z])
                    .build(),
            );
            let shape = if i == WEIGHT {
                ColliderBuilder::cylinder(y, r)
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
        Self {
            pipe: PhysicsPipeline::new(),
            islands: IslandManager::new(),
            broad: DefaultBroadPhase::new(),
            narrow: NarrowPhase::new(),
            bodies,
            shapes,
            joints: ImpulseJointSet::new(),
            multi: MultibodyJointSet::new(),
            ccd: CCDSolver::new(),
            plate,
            gate,
            ids,
        }
    }
    pub fn place(&mut self, id: usize, q: P, enabled: bool) {
        let body = &mut self.bodies[self.ids[id]];
        body.set_enabled(enabled);
        body.set_translation(
            vector![
                q.x,
                ground(q.x, q.z) + [0.88, 0.88, 0.88, 0.88, 0.51, 0.45, 0.68][id] + 0.02,
                q.z
            ],
            true,
        );
        body.set_linvel(Vector::zeros(), true);
    }
    pub fn drive(&mut self, id: usize, v: P) {
        let b = &mut self.bodies[self.ids[id]];
        b.set_linvel(vector![v.x, b.linvel().y, v.z], true);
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
    pub fn step(&mut self, opening: f32) -> f32 {
        self.bodies[self.gate].set_next_kinematic_translation(vector![
            0.,
            height(GATE) + 1.8 + 3.5 * opening,
            GATE
        ]);
        let params = IntegrationParameters {
            dt: 1. / HZ as f32,
            ..default_params()
        };
        self.pipe.step(
            &vector![0., -9.81, 0.],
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
        self.narrow
            .contact_pairs_with(self.plate)
            .filter(|pair| {
                pair.has_any_active_contact
                    && pair.manifolds.iter().any(|m| m.data.normal.y.abs() > 0.85)
            })
            .filter_map(|pair| {
                self.shapes[if pair.collider1 == self.plate {
                    pair.collider2
                } else {
                    pair.collider1
                }]
                .parent()
            })
            .map(|h| self.bodies[h].mass())
            .sum()
    }
}
fn default_params() -> IntegrationParameters {
    IntegrationParameters::default()
}
