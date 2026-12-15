//! One-time transfer between surveys. Never import old collision handles,
//! contact pairs, terrain tiles or the previous port's static buildings.
use super::*;
use wire::{Block, basin, harbor, region, valley};

#[cfg(test)]
mod tests;

impl World {
    /// Transfer only tagged mechanisms present in both worlds. Sills,
    /// axis directions and hinge offsets belong to the destination survey.
    pub fn transplant_guides(&mut self, old: &Self, island: bool) {
        for (_, joint) in self.joints.iter_mut() {
            let tag = joint.data.user_data;
            let mill = joint.body2 == self.gate;
            if !mill && (!island || tag == 0) {
                continue;
            }
            let Some((_, saved)) = old.joints.iter().find(|(_, j)| {
                if mill {
                    j.body2 == old.gate && j.data.as_prismatic().is_some()
                } else {
                    j.data.user_data == tag && j.data.locked_axes == joint.data.locked_axes
                }
            }) else {
                continue;
            };
            let prior = &old.bodies[saved.body2];
            let frame = &old.bodies[saved.body1];
            let stroke = prior.translation() - frame.translation();
            let seat = *self.bodies[joint.body1].translation();
            let moving = &mut self.bodies[joint.body2];
            if tag == lock::RAIL {
                // The stone is free to bear on the pan or bounce above it.
                // Transfer its travel along the runner AND its vertical play.
                moving.set_translation(seat + vector![0., stroke.y, stroke.z], true);
                moving.set_linvel(vector![0., prior.linvel().y, prior.linvel().z], true);
            } else if let Some(hinge) = saved.data.as_revolute() {
                // Preserve opening and angular momentum around the new pin,
                // even when this seam now faces another cardinal direction.
                let angle = hinge.angle(frame.rotation(), prior.rotation());
                let axis = joint.data.local_axis1();
                let rotation = Rotation::from_axis_angle(&axis, angle);
                let arm = -(rotation * joint.data.local_anchor2().coords);
                let speed = prior.angvel().dot(&saved.data.local_axis1());
                let spin = axis.into_inner() * speed;
                moving.set_translation(seat + arm, true);
                moving.set_rotation(rotation, true);
                moving.set_angvel(spin, true);
                moving.set_linvel(spin.cross(&arm), true);
            } else if joint.data.as_prismatic().is_some() {
                moving.set_translation(seat + Vector::y() * stroke.y, true);
                moving.set_linvel(Vector::y() * prior.linvel().y, true);
                // Guide limits are the physical state of both the pressure
                // pawl and the released pin at the other end of the cable.
                // Daylight doors instead inherit the current clock's motor.
                if mill || lock::has_catch(tag) {
                    joint.data = saved.data;
                    joint.impulses = saved.impulses;
                }
            }
        }
    }

    /// A body supporting the moving slab belongs to the sill. Mere proximity
    /// to a former opening is not a reason to move anyone.
    fn support_shift(&self, old: &Self, handle: RigidBodyHandle) -> Vector<f32> {
        let body = &old.bodies[handle];
        if !body.is_enabled() {
            return Vector::zeros();
        }
        let support = body.colliders()[0];
        let contact = |other| {
            old.narrow.contact_pair(support, other).filter(|pair| {
                pair.has_any_active_contact
                    && pair
                        .manifolds
                        .iter()
                        .any(|m| m.points.iter().any(|p| p.data.impulse > 0.))
            })
        };
        // A traveller still weighing down the pan must continue to do
        // so in the new survey. Mere proximity to a lock is insufficient.
        if let Some((_, pan)) = old
            .shapes
            .iter()
            .find(|(h, c)| c.user_data == lock::PLATE && contact(*h).is_some())
            && let Some((_, next)) = self.shapes.iter().find(|(_, c)| c.user_data == lock::PLATE)
        {
            return next.translation() - pan.translation();
        }
        for (_, joint) in self
            .joints
            .iter()
            .filter(|(_, j)| j.body2 != self.gate && j.data.user_data != 0)
        {
            let Some((_, saved)) = old
                .joints
                .iter()
                .find(|(_, j)| j.data.user_data == joint.data.user_data)
            else {
                continue;
            };
            let slab = &old.bodies[saved.body2];
            let Some(pair) = contact(slab.colliders()[0]) else {
                continue;
            };
            if joint.data.as_revolute().is_some() {
                // Preserve the side and radial station of a person or load
                // still leaning on a leaf, including a rotated doorway.
                let leaf = &self.bodies[joint.body2];
                let before = slab.rotation() * saved.data.local_anchor2().coords.normalize();
                let after = leaf.rotation() * joint.data.local_anchor2().coords.normalize();
                let d = body.translation() - slab.translation();
                return leaf.translation()
                    + after * d.dot(&before)
                    + Vector::y().cross(&after) * d.dot(&Vector::y().cross(&before))
                    + Vector::y() * d.y
                    - body.translation();
            }
            let sign = if pair.collider1 == support { 1. } else { -1. };
            if joint.data.user_data == lock::RAIL
                || pair.manifolds.iter().any(|m| {
                    sign * m.data.normal.y > 0.85 && m.points.iter().any(|p| p.data.impulse > 0.)
                })
            {
                return self.bodies[joint.body1].translation()
                    - old.bodies[saved.body1].translation();
            }
        }
        Vector::zeros()
    }

    /// Use the new scene's real slab bounds before its first solver step.
    pub fn sites<'a>(&'a mut self, old: &'a Self, map: &'a Layout, island: bool) -> Sites<'a> {
        // The fixed guide retains the bed height used when the room was
        // saved. The current survey can have moved either up or down.
        let frame = |world: &World| {
            world
                .joints
                .attached_joints(world.gate)
                .find(|(_, _, _, j)| j.data.as_prismatic().is_some())
                .map(|(_, _, _, joint)| world.bodies[joint.body1].translation().y)
        };
        let bed_shift = if let Some((now, was)) = frame(self).zip(frame(old)) {
            now - was
        } else {
            // Kinematic gates had no fixed guide. The upper face of the
            // pressure plate still records the level of the original yard.
            let top = |world: &World| {
                world
                    .shapes
                    .get(world.plate)
                    .map(|plate| plate.compute_aabb().maxs.y)
            };
            top(self).zip(top(old)).map_or(0., |(now, was)| now - was)
        };
        let pier = if island { old.saved_pier() } else { None };
        Sites {
            map,
            old,
            island,
            pier,
            bed_shift,
            // Use the transferred poses even before the next contact solve.
            doors: self
                .joints
                .iter()
                .filter(|(_, j)| {
                    j.data.as_prismatic().is_some()
                        || j.data.as_revolute().is_some()
                        || j.data.limits(JointAxis::LinZ).is_some()
                })
                .map(|(_, joint)| {
                    let body = &self.bodies[joint.body2];
                    let size = self.shapes[body.colliders()[0]]
                        .shape()
                        .compute_local_aabb()
                        .half_extents();
                    (*body.position(), size)
                })
                .collect(),
            taken: vec![],
            yard_shift: &|_| P::default(),
            world: self,
        }
    }
}

pub struct Sites<'a> {
    map: &'a Layout,
    world: &'a mut World,
    old: &'a World,
    island: bool,
    pier: Option<Block>,
    bed_shift: f32,
    doors: Vec<(Isometry<f32>, Vector<f32>)>,
    taken: Vec<(P, f32)>,
    yard_shift: &'a dyn Fn(P) -> P,
}

impl<'a> Sites<'a> {
    /// Save revisions define the extent of their own harbour survey.
    /// A deck or pier contact takes precedence over the general translation.
    pub fn set_yard_shift(&mut self, shift: &'a dyn Fn(P) -> P) {
        self.yard_shift = shift;
    }

    /// A passenger, the stowed vessel and loose deck cargo inherit the
    /// kinematic hull's displacement across a survey change. Swimmers
    /// under the old jetty remain in the water.
    fn deck_shift(&self, item: Actor) -> P {
        if self.island && item.y < harbor::SEA {
            return P::default();
        }
        if !(harbor::DECK - 0.2..=harbor::DECK + 1.5).contains(&item.y) {
            return (self.yard_shift)(item.pos);
        }
        self.deck_offset(item.pos)
    }

    fn deck_offset(&self, at: P) -> P {
        if !self.island {
            return (self.yard_shift)(at);
        }
        // A supported position on the home ship follows its own fitting,
        // even when the launch was on the other side of the channel.
        if self.old.has_coffer() {
            let saved = self.old.saved_socket();
            let offset = at - (saved - wire::flagship::SOCKET);
            if offset.z.abs() <= wire::flagship::HALF.z && offset.x.abs() <= wire::flagship::HALF.x
            {
                return wire::flagship::cradle(self.map.seed) - saved;
            }
        }
        let old = self.old.deck_origin();
        if harbor::aboard(at, old) {
            return self.world.deck_origin() - old;
        }
        if let Some(was) = self.pier.filter(|p| p.contains(at, 0.)) {
            let now = harbor::pier(self.map.seed);
            let d = at - was.center;
            let q = now.center + p(d.x * now.half.x / was.half.x, d.z * now.half.z / was.half.z);
            return q - at;
        }
        (self.yard_shift)(at)
    }

    /// Loose fruit saves only its footprint. A location over the deck
    /// follows its previous support, just as the carried items do.
    pub fn fruit(&self, at: P, wet: bool) -> wire::Result<P> {
        self.nearest(at + self.deck_offset(at), 0.18, 0.36, wet)
    }

    fn elevation_change(&self, at: P) -> f32 {
        // A northern harbour can also have a fine ground mesh.
        if region::works(at.x, at.z) {
            self.bed_shift
        } else {
            0.
        }
    }

    /// Reserve valid positions first, including places held for reconnect.
    /// Only bodies displaced by the survey need to search around neighbours.
    pub fn actors<'actor>(
        &mut self,
        saved: impl Iterator<Item = (usize, bool, &'actor mut Actor)>,
    ) -> wire::Result<()> {
        let mut actors = Vec::new();
        for (id, enabled, actor) in saved {
            let body = &self.world.bodies[self.world.ids[id]];
            let size = self.world.shapes[body.colliders()[0]]
                .shape()
                .compute_local_aabb()
                .half_extents();
            actor.y += self.elevation_change(actor.pos);
            if self.island {
                let shift = self.world.support_shift(self.old, self.old.ids[id]);
                actor.pos = actor.pos + self.deck_shift(*actor) + p(shift.x, shift.z);
                actor.y += shift.y;
            } else {
                actor.pos = actor.pos + (self.yard_shift)(actor.pos);
            }
            let wet = self.island && actor.y < harbor::SEA;
            if self.clear(actor.pos, size.x, 2. * size.y, wet) {
                self.taken.push((actor.pos, size.x));
            }
            actors.push((id, enabled, actor, size, wet));
        }
        for (id, enabled, actor, size, wet) in actors {
            let q = self.nearest(actor.pos, size.x, 2. * size.y, wet)?;
            let immersed = wet && actor.y >= self.floor(q) - 0.01;
            self.world.place(id, q, enabled);
            let body = &mut self.world.bodies[self.world.ids[id]];
            if q != actor.pos {
                self.taken.push((q, size.x));
            } else if immersed || (body.translation().y - size.y - actor.y).abs() < 0.06 {
                body.set_translation(vector![q.x, actor.y + size.y, q.z], true);
                body.set_linvel(*self.old.bodies[self.old.ids[id]].linvel(), true);
            }
            *actor = self.world.read(id, actor.yaw);
        }
        Ok(())
    }

    /// Keep a held object's offset from its carrier when the ground changes.
    pub fn cargo(&mut self, item: Actor, carrier: Option<(Actor, Actor)>) -> wire::Result<Actor> {
        let (at, mut y) = if let Some((before, after)) = carrier {
            (
                after.pos + (item.pos - before.pos),
                after.y + (item.y - before.y),
            )
        } else {
            let shift = self.world.support_shift(self.old, self.old.voyage.relic);
            (
                item.pos + p(shift.x, shift.z) + self.deck_shift(item),
                item.y + shift.y + self.elevation_change(item.pos),
            )
        };
        let top = 2. * harbor::HALF_HEIGHT + (y - self.floor(at)).clamp(0., 1.5);
        let q = self.nearest(at, harbor::RADIUS, top, y < harbor::SEA)?;
        // Preserve immersion. The live water response owns the float level.
        let floor = self.floor(q);
        if y < floor - 0.01 || (carrier.is_none() && y >= harbor::SEA && y > floor + 1.5) {
            y = floor + 0.015;
        }
        let body = &mut self.world.bodies[self.world.voyage.relic];
        body.set_translation(vector![q.x, y + harbor::HALF_HEIGHT, q.z], true);
        if q == at {
            body.set_linvel(*self.old.bodies[self.old.voyage.relic].linvel(), true);
        }
        Ok(self.world.cargo())
    }

    fn floor(&self, q: P) -> f32 {
        let floor = wire::port::floor(self.map.seed, q);
        if harbor::aboard(q, self.world.deck_origin()) {
            harbor::DECK
        } else {
            floor
        }
    }

    fn clear(&self, q: P, radius: f32, height: f32, wet: bool) -> bool {
        let y = self.floor(q);
        if !wet && y < harbor::SEA {
            return false;
        }
        // Allow a centimetre of resting contact at a jamb or under a stalled
        // drive. Use a circular footprint around rectangular corners.
        let overlaps = |center: P, half: P| {
            let d = q - center;
            p((d.x.abs() - half.x).max(0.), (d.z.abs() - half.z).max(0.)).len() < radius - 0.01
        };
        let blocked =
            |b: &Block| b.top > y + 0.01 && b.contains(q, radius) && overlaps(b.center, b.half);
        if self.map.blocks.iter().any(blocked)
            || valley::walls(self.map.seed).iter().any(blocked)
            || regrowth::obstructs(self.map.seed, q, y, radius, height)
            || self.doors.iter().any(|(pose, half)| {
                // A half-open wicket's axis-aligned bounds fill most of
                // the passage, including valid contact on the pushing side.
                let d = pose.inverse_transform_point(&point![q.x, y, q.z]);
                d.y + height - 0.01 > -half.y
                    && d.y < half.y - 0.01
                    && p((d.x.abs() - half.x).max(0.), (d.z.abs() - half.z).max(0.)).len()
                        < radius - 0.01
            })
        {
            return false;
        }
        // Include trunks rooted on the other side of a streaming boundary.
        let low = region::key(q - p(2., 2.));
        let high = region::key(q + p(2., 2.));
        for i in low.0..=high.0 {
            for j in low.1..=high.1 {
                if region::trees(self.map.seed, (i, j))
                    .into_iter()
                    .any(|t| q.dist(t.pos) < radius + t.radius() - 0.01)
                {
                    return false;
                }
            }
        }
        true
    }

    pub fn nearest(&self, at: P, radius: f32, height: f32, wet: bool) -> wire::Result<P> {
        if !at.x.is_finite() || !at.z.is_finite() {
            return Err("invalid saved position".into());
        }
        if self.clear(at, radius, height, wet) {
            return Ok(at);
        }
        // Minimize horizontal displacement with stable ties. A quarter-metre
        // grid suffices for one blocked site. The inland world once extended
        // far beyond this coast, so also handle vanished patches of dry land.
        let closest = |points: &mut dyn Iterator<Item = P>| {
            let mut best = None;
            let mut distance = f32::INFINITY;
            for q in points {
                let d = at.dist(q);
                if d < distance
                    && self.clear(q, radius, height, wet)
                    && self.taken.iter().all(|(pos, r)| q.dist(*pos) > radius + r)
                {
                    best = Some(q);
                    distance = d;
                }
            }
            best
        };
        let mut local =
            (-24..=24).flat_map(|i| (-24..=24).map(move |j| at + p(i as f32, j as f32) * 0.25));
        closest(&mut local)
            .or_else(|| {
                let mut survey = (0..basin::WIDTH).flat_map(|i| {
                    (0..basin::ROWS).map(move |j| {
                        p(
                            basin::WEST + i as f32 * region::STEP,
                            basin::SOUTH + j as f32 * region::STEP,
                        )
                    })
                });
                closest(&mut survey)
            })
            .ok_or_else(|| "no clear ground on the restored island".into())
    }
}
