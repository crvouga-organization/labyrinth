//! The deck moves as one kinematic body. The cargo always has one collider,
//! including during a handoff. A bounded velocity target lets the solver
//! stop it at jambs, other bodies or the shutter. Only a load on the socket
//! itself can be locked down. No camera transform participates in physics.
use super::*;
use wire::harbor::*;

const BOAT: u128 = 0x534b494646;
const RELIC: u128 = 0x52454c4943;
const SOCKET_TAG: u128 = 0x53454154;
const COFFER: u128 = 0x434f46464552;
const PIER_TAG: u128 = 0x50494552;

#[cfg(test)]
mod tests;

pub(super) const SWIM_DRAFT: f32 = 1.12;
const CARGO_DRAFT: f32 = 0.26;

/// A bridge can have a flowing channel underneath. Test the moving body's
/// actual feet against the surface, and the draft against the earth, so
/// both the dry deck and a shallow ford retain normal ground contact.
fn water(seed: u64, a: Actor, onset: f32, draft: f32) -> Option<(f32, P)> {
    if let Some(stage) = wire::inlet::water(seed, a.pos)
        && stage >= SEA
    {
        // The channel bed can dip below sea level upstream. Never
        // substitute ocean buoyancy in a shallow stretch of river.
        return (a.y < stage - onset && stage - region::height(seed, a.pos.x, a.pos.z) > draft)
            .then(|| (stage, wire::inlet::flow(seed, a.pos).unwrap_or_default()));
    }
    // The spring pool is shallow enough to wade. A free vessel still
    // floats once the actual bed clears its smaller draft.
    if let Some(stage) = wire::haven::site(seed).pond_stage(a.pos) {
        return (a.y < stage - onset && stage - region::height(seed, a.pos.x, a.pos.z) > draft)
            .then_some((stage, P::default()));
    }
    if a.y < SEA - onset && region::sea_depth(seed, a.pos) > 0. {
        return Some((SEA, P::default()));
    }
    None
}

#[derive(Default)]
pub(super) struct Voyage {
    pub relic: RigidBodyHandle,
    boat: RigidBodyHandle,
    socket: ColliderHandle,
    lid: RigidBodyHandle,
}
impl Voyage {
    pub fn install(bodies: &mut RigidBodySet, shapes: &mut ColliderSet, map: &Layout) -> Self {
        let shaft = wire::port::shaft(map.seed);
        shapes.insert(
            ColliderBuilder::cylinder(shaft.half.x, shaft.half.z)
                .rotation(vector![0., 0., std::f32::consts::FRAC_PI_2])
                .translation(vector![
                    shaft.center.x,
                    shaft.top - shaft.half.z,
                    shaft.center.z
                ]),
        );
        let start = boat(map.seed, 0);
        let hull = bodies.insert(
            RigidBodyBuilder::kinematic_position_based()
                .translation(vector![start.x, DECK, start.z])
                .user_data(BOAT),
        );
        let thickness = 0.97;
        shapes.insert_with_parent(
            ColliderBuilder::cuboid(HALF.x, thickness, HALF.z)
                .translation(vector![0., -thickness, 0.]),
            hull,
            bodies,
        );
        // The mast and the two rails move with the launch. The middle
        // passage is open at both ends when either deck meets the boat.
        shapes.insert_with_parent(
            ColliderBuilder::cylinder(2.1, MAST_RADIUS).translation(vector![MAST.x, 2.1, MAST.z]),
            hull,
            bodies,
        );
        for side in [-1., 1.] {
            shapes.insert_with_parent(
                ColliderBuilder::cuboid(0.055, 0.18, HALF.z - 0.25).translation(vector![
                    side * (HALF.x - 0.055),
                    0.18,
                    0.
                ]),
                hull,
                bodies,
            );
        }
        let seat = wire::flagship::cradle(map.seed);
        let socket = shapes.insert(
            ColliderBuilder::cylinder(LIP * 0.5, 0.47)
                .translation(vector![seat.x, DECK + LIP * 0.5, seat.z])
                .user_data(SOCKET_TAG),
        );
        // The bank, bed and water remain below the independent decks.
        // Bridge rails have their own footprints in the map's static solids.
        for (deck, half, tag) in [
            (pier(map.seed), thickness, PIER_TAG),
            (wire::flagship::deck(map.seed), thickness, 0),
            (terrain::town::bridge(map.seed), 0.12, 0),
        ] {
            shapes.insert(
                ColliderBuilder::cuboid(deck.half.x, half, deck.half.z)
                    .user_data(tag)
                    .translation(vector![deck.center.x, deck.top - half, deck.center.z]),
            );
        }
        let supplier = wire::commerce::site(map.seed);
        if let Some(trader) = supplier.hull {
            shapes.insert(
                ColliderBuilder::cuboid(trader.half.x, 0.56, trader.half.z).translation(vector![
                    trader.center.x,
                    trader.top - 0.56,
                    trader.center.z
                ]),
            );
        }
        if let Some(table) = supplier.counter() {
            // The station fits its feet to the seller's floor, including
            // the merchant's offset and heading on a diagonal frontage.
            let y = wire::port::floor(map.seed, supplier.point);
            let half = table.height * 0.5;
            shapes.insert(
                ColliderBuilder::cuboid(table.half.x, half, table.half.z)
                    .rotation(vector![0., supplier.yaw, 0.])
                    .translation(vector![table.center.x, y + half, table.center.z]),
            );
        }
        let prize = map.prize;
        let lid = coffer(bodies, shapes, map);
        let relic = bodies.insert(
            RigidBodyBuilder::dynamic()
                .lock_rotations()
                .ccd_enabled(true)
                .translation(vector![
                    prize.x,
                    region::height(map.seed, prize.x, prize.z)
                        + wire::voyage::REST
                        + HALF_HEIGHT
                        + 0.015,
                    prize.z
                ])
                .user_data(RELIC),
        );
        // The rolled rims keep the vessel from snagging on a triangle edge.
        shapes.insert_with_parent(
            ColliderBuilder::round_cylinder(HALF_HEIGHT - 0.055, RADIUS - 0.055, 0.055)
                .mass(MASS)
                .friction(0.86),
            relic,
            bodies,
        );
        Self {
            relic,
            boat: hull,
            lid,
            socket,
        }
    }
}

/// All six boards and the moving hood surround the one dynamic prize.
/// The hinge is the origin of the rotating body. The paired skirts
/// keep the talisman inside until the player lifts the lid.
fn coffer(bodies: &mut RigidBodySet, shapes: &mut ColliderSet, map: &Layout) -> RigidBodyHandle {
    use wire::voyage::{CHEST_HALF as H, CROWN, REST, RIM, WALL};
    let at = map.prize;
    let y = region::height(map.seed, at.x, at.z);
    let hinge = bodies.insert(
        RigidBodyBuilder::kinematic_position_based()
            .translation(vector![at.x, y + RIM, at.z + H.z])
            .user_data(COFFER),
    );
    let d = WALL * 0.5;
    shapes.insert(
        ColliderBuilder::cuboid(H.x, REST * 0.5, H.z).translation(vector![
            at.x,
            y + REST * 0.5,
            at.z
        ]),
    );
    let k = (CROWN - RIM - WALL) * 0.5;
    shapes.insert_with_parent(
        ColliderBuilder::cuboid(H.x, d, H.z).translation(vector![0., CROWN - RIM - d, -H.z]),
        hinge,
        bodies,
    );
    for face in [-1., 1.] {
        for (x, z, w, l) in [
            (face * (H.x - d), 0., d, H.z),
            (0., face * (H.z - d), H.x - WALL, d),
        ] {
            shapes.insert(
                ColliderBuilder::cuboid(w, RIM * 0.5, l).translation(vector![
                    at.x + x,
                    y + RIM * 0.5,
                    at.z + z
                ]),
            );
            shapes.insert_with_parent(
                ColliderBuilder::cuboid(w, k, l).translation(vector![x, k, z - H.z]),
                hinge,
                bodies,
            );
        }
    }
    hinge
}

impl World {
    pub(super) fn saved_pier(&self) -> Option<wire::Block> {
        // Before piers had identity, the only fixed box with its upper
        // face flush with the skiff was the jetty directly in front of it.
        let boat = self.deck_origin();
        self.shapes.iter().find_map(|(_, c)| {
            let b = c.shape().as_cuboid()?;
            let q = c.translation();
            let d = b.half_extents;
            let top = q.y + d.y;
            let old_pier = c.user_data == 0
                && c.parent().is_none()
                && (q.x - boat.x).abs() < 0.001
                && q.z > boat.z
                && (top - DECK).abs() < 0.001;
            (c.user_data == PIER_TAG || old_pier).then_some(wire::Block {
                center: p(q.x, q.z),
                half: p(d.x, d.z),
                top,
            })
        })
    }

    pub(super) fn resume_voyage(&mut self) {
        // Keep the handles out of the old Rapier prefix. Earlier scenes are
        // rebuilt on migration, so a missing tag is only valid until then.
        for (h, b) in self.bodies.iter() {
            match b.user_data {
                BOAT => self.voyage.boat = h,
                RELIC => self.voyage.relic = h,
                COFFER => self.voyage.lid = h,
                _ => {}
            }
        }
        for (h, b) in self.shapes.iter() {
            if b.user_data == SOCKET_TAG {
                self.voyage.socket = h;
            }
        }
    }
    pub fn valid_voyage(&self) -> bool {
        self.bodies
            .get(self.voyage.relic)
            .is_some_and(|b| b.user_data == RELIC)
            && self
                .bodies
                .get(self.voyage.boat)
                .is_some_and(|b| b.user_data == BOAT)
            && self
                .shapes
                .get(self.voyage.socket)
                .is_some_and(|c| c.user_data == SOCKET_TAG)
    }
    pub(super) fn deck_origin(&self) -> P {
        let t = self.bodies[self.voyage.boat].translation();
        p(t.x, t.z)
    }
    pub fn saved_socket(&self) -> P {
        let pos = self.shapes[self.voyage.socket].translation();
        p(pos.x, pos.z)
    }
    pub fn has_coffer(&self) -> bool {
        self.bodies
            .get(self.voyage.lid)
            .is_some_and(|b| b.user_data == COFFER)
    }
    pub fn open_coffer(&mut self, lid: u8, snap: bool) {
        let body = &mut self.bodies[self.voyage.lid];
        let r = Rotation::from_scaled_axis(vector![wire::voyage::lid_angle(lid), 0., 0.]);
        if snap {
            body.set_rotation(r, true);
        }
        body.set_next_kinematic_rotation(r);
    }
    pub fn dock_at(&mut self, tick: u64) {
        let q = boat(self.land.seed, tick);
        let b = &mut self.bodies[self.voyage.boat];
        b.set_translation(vector![q.x, DECK, q.z], true);
        b.set_next_kinematic_translation(vector![q.x, DECK, q.z]);
    }
    pub fn sail(&mut self, tick: u64) {
        let current = self.deck_origin();
        let q = boat(self.land.seed, tick);
        self.bodies[self.voyage.boat].set_next_kinematic_translation(vector![q.x, DECK, q.z]);
        for id in 0..wire::MAX {
            let a = self.read(id, 0.);
            if !a.alive {
                continue;
            }
            let b = &mut self.bodies[self.ids[id]];
            if q != current && aboard(a.pos, current) && (a.y - DECK).abs() < 0.2 {
                let vel = (q - current) * HZ as f32;
                let mut v = *b.linvel();
                v.x += vel.x;
                v.z += vel.z;
                b.set_linvel(v, true);
            } else if let Some((surface, flow)) = water(self.land.seed, a, 0.55, SWIM_DRAFT) {
                // Immersion supports a swimmer at shoulder level. Swim back
                // to either sloping bank, including if you leave before docking.
                let mut v = *b.linvel();
                v.y = ((surface - SWIM_DRAFT - a.y) * 5.).clamp(-1.7, 3.) + 0.2;
                v.x = flow.x + (v.x - flow.x) * 0.56;
                v.z = flow.z + (v.z - flow.z) * 0.56;
                b.set_linvel(v, true);
            }
        }
    }
    pub fn cargo(&self) -> Actor {
        let b = &self.bodies[self.voyage.relic];
        let t = b.translation();
        Actor {
            pos: p(t.x, t.z),
            y: t.y - HALF_HEIGHT,
            alive: true,
            moving: b.linvel().norm() > 0.12,
            ..Default::default()
        }
    }
    /// Feet of the object, in world coordinates. Carry, don't teleport.
    pub fn guide_cargo(&mut self, target: Option<(P, f32)>) {
        let a = self.cargo();
        let b = &mut self.bodies[self.voyage.relic];
        if b.is_fixed() {
            return;
        }
        if let Some((q, y)) = target {
            let d = q - a.pos;
            let v = d.unit() * (d.len() * 16.).min(7.6);
            let lift = ((y - a.y) * 15.).clamp(-3.2, 5.5) + 0.19;
            b.set_linvel(vector![v.x, lift, v.z], true);
        } else if let Some((surface, flow)) = water(self.land.seed, a, 0.14, CARGO_DRAFT) {
            let mut v = *b.linvel();
            v.y = ((surface - CARGO_DRAFT - a.y) * 5.).clamp(-1., 3.) + 0.2;
            v.x = flow.x + (v.x - flow.x) * 0.92;
            v.z = flow.z + (v.z - flow.z) * 0.92;
            b.set_linvel(v, true);
        }
    }
    pub fn seated(&self) -> bool {
        let a = self.cargo();
        let shape = self.bodies[self.voyage.relic].colliders()[0];
        a.pos.dist(wire::flagship::cradle(self.land.seed)) < 0.14
            && (a.y - (DECK + LIP)).abs() < 0.025
            && self
                .narrow
                .contact_pair(shape, self.voyage.socket)
                .is_some_and(|pair| {
                    pair.has_any_active_contact && pair.total_impulse_magnitude() > 0.
                })
    }
    /// The old berth's secured trophy already earned its place in the
    /// hold. Migrating it must never fire another contact award.
    pub fn restore_secured(&mut self, old: &Self) {
        // Keep the precise contact offset as well as the deck's new
        // position. The physics solver rarely puts it exactly at centre.
        let q = old.cargo().pos + (wire::flagship::cradle(self.land.seed) - old.saved_socket());
        let body = &mut self.bodies[self.voyage.relic];
        body.set_translation(vector![q.x, DECK + LIP + HALF_HEIGHT, q.z], true);
        body.set_linvel(Vector::zeros(), true);
        self.secure();
    }
    pub fn secure(&mut self) {
        let b = &mut self.bodies[self.voyage.relic];
        b.set_body_type(RigidBodyType::Fixed, true);
    }
    pub fn recover_cargo(&mut self, q: P) {
        let floor = if aboard(q, self.deck_origin()) {
            DECK
        } else {
            wire::port::floor(self.land.seed, q)
        };
        let b = &mut self.bodies[self.voyage.relic];
        b.set_translation(vector![q.x, floor + HALF_HEIGHT + 0.05, q.z], true);
        b.set_linvel(Vector::zeros(), true);
    }
}
