//! The deck moves as one kinematic body. The cargo always has one collider,
//! including during a handoff. A bounded velocity target lets the solver
//! stop it at jambs, other bodies or the shutter. Only a load on the socket
//! itself can be locked down. No camera transform participates in physics.
use super::*;
use wire::harbor::*;

const BOAT: u128 = 0x534b494646;
const RELIC: u128 = 0x52454c4943;
const SOCKET_TAG: u128 = 0x53454154;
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
        let socket = shapes.insert_with_parent(
            ColliderBuilder::cylinder(LIP * 0.5, 0.47)
                .translation(vector![SOCKET.x, LIP * 0.5, SOCKET.z])
                .user_data(SOCKET_TAG),
            hull,
            bodies,
        );
        // The bank, bed and water remain below the two independent decks.
        // Bridge rails have their own footprints in the map's static solids.
        for (deck, half, tag) in [
            (pier(map.seed), thickness, PIER_TAG),
            (terrain::town::bridge(map.seed), 0.12, 0),
        ] {
            shapes.insert(
                ColliderBuilder::cuboid(deck.half.x, half, deck.half.z)
                    .user_data(tag)
                    .translation(vector![deck.center.x, deck.top - half, deck.center.z]),
            );
        }
        let prize = map.prize;
        let relic = bodies.insert(
            RigidBodyBuilder::dynamic()
                .lock_rotations()
                .ccd_enabled(true)
                .translation(vector![
                    prize.x,
                    region::height(map.seed, prize.x, prize.z) + HALF_HEIGHT + 0.015,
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
            socket,
        }
    }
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
            if tick <= ARRIVAL && aboard(a.pos, current) && (a.y - DECK).abs() < 0.2 {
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
        a.pos.dist(self.deck_origin() + SOCKET) < 0.14
            && (a.y - (DECK + LIP)).abs() < 0.025
            && self
                .narrow
                .contact_pair(shape, self.voyage.socket)
                .is_some_and(|pair| {
                    pair.has_any_active_contact && pair.total_impulse_magnitude() > 0.
                })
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
