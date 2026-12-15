//! Only the ground near active bodies needs Rapier colliders. The world-space
//! tile key rides on the collider so checkpoint restore reuses identical handles.
use super::*;
use std::collections::{BTreeMap, BTreeSet};
use wire::Block;
use wire::region::{self, CELLS, SIZE, STEP, Tile};

#[cfg(test)]
mod tests;

const TAG: u128 = 0x4c414e44u128 << 64;
// A shutter in a recessed sill can descend into the bed. Keep all other
// colliders, including the adjacent masonry, outside this group.
pub(super) const GROUND: Group = Group::GROUP_2;
#[derive(Default)]
pub(super) struct Land {
    pub seed: u64,
    loaded: BTreeMap<Tile, Vec<ColliderHandle>>,
    growth: BTreeMap<u128, ColliderHandle>,
}

// A single long wall can cross several active tiles. Split it at the grid
// boundaries so unloading one tile never leaves overlapping faces in another.
fn wall_piece(corner: P, wall: &Block) -> Option<(Isometry<f32>, SharedShape)> {
    let low = wall.center - wall.half;
    let high = wall.center + wall.half;
    let x0 = low.x.max(corner.x);
    let z0 = low.z.max(corner.z);
    let x1 = high.x.min(corner.x + SIZE);
    let z1 = high.z.min(corner.z + SIZE);
    if x0 >= x1 || z0 >= z1 {
        return None;
    }
    const FOOT: f32 = -64.;
    Some((
        Isometry::translation((x0 + x1) * 0.5, (FOOT + wall.top) * 0.5, (z0 + z1) * 0.5),
        SharedShape::cuboid((x1 - x0) * 0.5, (wall.top - FOOT) * 0.5, (z1 - z0) * 0.5),
    ))
}

#[test]
fn wall_sections_meet_at_the_tile_boundary_without_double_contacts() {
    let wall = Block {
        center: p(0., 8.),
        half: p(50., 1.),
        top: 72.,
    };
    let bounds = |i| {
        let (pose, shape) = wall_piece(region::corner((i, 0)), &wall).unwrap();
        shape.compute_aabb(&pose)
    };
    assert_eq!(bounds(-1).maxs.x, bounds(0).mins.x);
    assert_eq!(bounds(-2).mins, point![-50., -64., 7.]);
    assert_eq!(bounds(1).maxs, point![50., 72., 9.]);
    assert!(wall_piece(region::corner((2, 0)), &wall).is_none());
}

// Run the survey one cell beyond the crest so the capsule meets a continuous
// change of grade, away from the exposed corner of the plate slab.
pub(super) const LANDING_END: f32 = wire::RAMP_END + STEP;
const RAMP: u128 = 0x52414d50;

// Both surveys use the renderer’s p00-to-p11 diagonal. Reuse the
// exact sample coordinates at shared tile and bank edges.
fn survey(lo: P, hi: P, spacing: f32, height: impl Fn(P) -> f32) -> HeightField {
    let span = hi - lo;
    let data = nalgebra::DMatrix::from_fn(
        (span.z / spacing) as usize + 1,
        (span.x / spacing) as usize + 1,
        |r, c| height(lo + p(c as f32 * spacing, r as f32 * spacing)),
    );
    let mut hills = HeightField::new(data, vector![span.x, 1., span.z]);
    hills
        .cells_statuses_mut()
        .fill(HeightFieldCellStatus::ZIGZAG_SUBDIVISION);
    hills
}

pub(super) fn fine(seed: u64, shapes: &mut ColliderSet) {
    regrowth::prepare();
    let mut patch = |half_width: f32, south: f32, north: f32, spacing: f32, tag: u128| {
        let length = north - south;
        let mut hills = survey(p(-half_width, south), p(half_width, north), spacing, |q| {
            terrain::source_survey(seed, q.x, q.z)
        });
        // The crest lies inside this continuous patch. Weld the internal
        // contacts to avoid a vertical impulse from the edge of the next face.
        if tag == RAMP {
            hills.set_flags(HeightFieldFlags::FIX_INTERNAL_EDGES);
        }
        shapes.insert(
            ColliderBuilder::new(SharedShape::new(hills))
                .collision_groups(InteractionGroups::new(GROUND, Group::ALL))
                .user_data(tag)
                .translation(vector![0., 0., south + length * 0.5])
                .build(),
        );
    };
    patch(
        terrain::BANK,
        region::WALL_START,
        terrain::NORTH,
        terrain::SPACING,
        0,
    );
    // Same survey as the walking motor, ending exactly at the flat slab.
    // The town's separate fine survey follows moving bodies instead.
    patch(14., wire::RAMP_START, LANDING_END, STEP, RAMP);
}

/// Clip the finer survey to this active tile. The inlet centre and both
/// half extents lie on the same 2 m vertices as the coarse land, including
/// at partially occupied edge tiles. Each face has exactly one owner.
fn inlet_patch(seed: u64, corner: P) -> Option<ColliderBuilder> {
    use wire::{inlet, terrain::town};
    let origin = inlet::site(seed).origin;
    let lo = origin - inlet::HALF;
    let hi = origin + inlet::HALF;
    let x = lo.x.max(corner.x);
    let z = lo.z.max(corner.z);
    let width = hi.x.min(corner.x + SIZE) - x;
    let length = hi.z.min(corner.z + SIZE) - z;
    if width <= 0. || length <= 0. {
        return None;
    }
    let field = survey(p(x, z), p(x + width, z + length), terrain::SPACING, |q| {
        town::height(seed, q)
    });
    Some(
        ColliderBuilder::new(SharedShape::new(field))
            .collision_groups(InteractionGroups::new(GROUND, Group::ALL))
            .translation(vector![x + width * 0.5, 0., z + length * 0.5]),
    )
}
impl World {
    /// Align a planted stride to the next terrain triangle. Carrying an
    /// uphill velocity through a turn otherwise launches the capsule.
    /// https://catlikecoding.com/unity/tutorials/movement/surface-contact/
    pub(super) fn walking_rise(&self, id: usize, v: P) -> f32 {
        let body = &self.bodies[self.ids[id]];
        let rise = body.linvel().y;
        let foot = body.colliders()[0];
        let sole = &self.shapes[foot];
        let speed = v.len();
        if speed == 0. || !body.is_enabled() || sole.shape().as_capsule().is_none() {
            return rise;
        }
        let pos = body.translation();
        let here = p(pos.x, pos.z);
        let next = here + v * (1. / HZ as f32);
        let floor = |q: P| wire::port::floor(self.land.seed, q);
        let target = (floor(next) - floor(here)) * HZ as f32;
        // Test grade along the actual stride. A traversable contour can
        // cross a very steep hillside. Leave small corrections to gravity
        // and keep ballistic motion over drop-offs steeper than 1:1.
        if rise <= target + mechanism::GRAVITY / HZ as f32 || target < -speed {
            return rise;
        }
        let supported = self.narrow.contact_pairs_with(foot).any(|pair| {
            use rapier3d::parry::query::{ShapeCastOptions, cast_shapes};
            let ground = &self.shapes[if pair.collider1 == foot {
                pair.collider2
            } else {
                pair.collider1
            }];
            // A crest can unload the trailing foot for one solver step.
            // Probe only actual nearby heightfields, within half a stride.
            // Rigid props, deck motion and distant ground cannot pull us down.
            if ground.shape().as_heightfield().is_none() {
                return false;
            }
            let hit = cast_shapes(
                ground.position(),
                &Vector::zeros(),
                ground.shape(),
                sole.position(),
                &-Vector::y(),
                sole.shape(),
                ShapeCastOptions::with_max_time_of_impact(speed / (2. * HZ as f32)),
            );
            matches!(hit, Ok(Some(hit)) if hit.normal1.y > 0.)
        });
        if supported {
            // The vertical motor can spend at most one stride's speed.
            // Rapier alone resolves the final pose and uphill impulse.
            target.max(rise - speed)
        } else {
            rise
        }
    }

    pub fn resume(&mut self, seed: u64) {
        self.resume_voyage();
        self.lock = self.restored_lock();
        self.land.seed = seed;
        self.land.loaded.clear();
        self.land.growth.clear();
        // Older checkpoints saved pseudo-normals on the outside of each
        // patch. There is no adjacency information across two colliders.
        let old: Vec<_> = self
            .shapes
            .iter()
            .filter(|(_, c)| {
                c.user_data != RAMP
                    && c.shape()
                        .as_heightfield()
                        .is_some_and(|f| f.flags().contains(HeightFieldFlags::FIX_INTERNAL_EDGES))
            })
            .map(|(h, _)| h)
            .collect();
        for h in old {
            self.shapes[h]
                .shape_mut()
                .as_heightfield_mut()
                .unwrap()
                .set_flags(HeightFieldFlags::empty());
        }
        for (handle, c) in self.shapes.iter() {
            let tag = c.user_data;
            if tag >> 64 == TAG >> 64 {
                let tile = ((tag >> 32) as i32, tag as i32);
                self.land.loaded.entry(tile).or_default().push(handle);
            } else if regrowth::restored(tag) {
                self.land.growth.insert(tag, handle);
            }
        }
    }
    pub(super) fn follow_ground(&mut self) {
        let mut wanted = BTreeSet::new();
        let mut growth = BTreeMap::new();
        for &handle in self.ids.iter().chain([&self.voyage.relic]) {
            let b = &self.bodies[handle];
            if !b.is_enabled() {
                continue;
            }
            let q = b.translation();
            growth.extend(regrowth::adjacent(self.land.seed, p(q.x, q.z)));
            if q.x.abs() < 10. && (11. ..52.).contains(&q.z) {
                continue;
            }
            if q.x.abs() < terrain::BANK - 4.
                && q.z > region::WALL_START + 4.
                && q.z < terrain::NORTH - 4.
            {
                continue;
            }
            for dx in [-4., 4.] {
                for dz in [-4., 4.] {
                    wanted.insert(region::key(p(q.x + dx, q.z + dz)));
                }
            }
        }
        self.land.loaded.retain(|k, handles| {
            if wanted.contains(k) {
                return true;
            }
            for &h in handles.iter() {
                self.shapes
                    .remove(h, &mut self.islands, &mut self.bodies, false);
            }
            false
        });
        self.land.growth.retain(|tag, h| {
            if growth.contains_key(tag) {
                return true;
            }
            self.shapes
                .remove(*h, &mut self.islands, &mut self.bodies, false);
            false
        });
        for (tag, instance) in growth {
            self.land
                .growth
                .entry(tag)
                .or_insert_with(|| self.shapes.insert(regrowth::collider(tag, instance)));
        }
        for cell in wanted {
            if self.land.loaded.contains_key(&cell) {
                continue;
            }
            let seed = self.land.seed;
            let corner = region::corner(cell);
            let tag = TAG | ((cell.0 as u32 as u128) << 32) | (cell.1 as u32 as u128);
            let heights = nalgebra::DMatrix::from_fn(CELLS + 1, CELLS + 1, |r, c| {
                region::sample(seed, corner.x + c as f32 * STEP, corner.z + r as f32 * STEP)
            });
            // Edge correction assumes one connected surface. At a joint
            // between separately streamed fields it can reject both supports
            // of a capsule travelling along the seam. Keep raw face contacts.
            let mut hills = HeightField::new(heights, vector![SIZE, 1., SIZE]);
            for c in 0..CELLS {
                for r in 0..CELLS {
                    let inside = region::detailed(
                        seed,
                        corner.x + (c as f32 + 0.5) * STEP,
                        corner.z + (r as f32 + 0.5) * STEP,
                    );
                    hills.set_cell_status(
                        r,
                        c,
                        if inside {
                            HeightFieldCellStatus::CELL_REMOVED
                        } else {
                            HeightFieldCellStatus::ZIGZAG_SUBDIVISION
                        },
                    );
                }
            }
            let handle = self.shapes.insert(
                ColliderBuilder::new(SharedShape::new(hills))
                    .collision_groups(InteractionGroups::new(GROUND, Group::ALL))
                    .translation(vector![corner.x + SIZE * 0.5, 0., corner.z + SIZE * 0.5])
                    .user_data(tag)
                    .build(),
            );
            let mut handles = vec![handle];
            if let Some(fine) = inlet_patch(seed, corner) {
                handles.push(self.shapes.insert(fine.user_data(tag)));
            }
            let solids: Vec<_> = region::trees(seed, cell)
                .into_iter()
                .map(|tree| {
                    let q = tree.pos;
                    let h = tree.height * 0.32;
                    let y = region::height(seed, q.x, q.z);
                    (
                        Isometry::translation(q.x, y + h * 0.5 - 0.2, q.z),
                        SharedShape::cylinder(h * 0.5 + 0.2, tree.radius()),
                    )
                })
                .chain(wire::valley::local_walls(seed, cell).filter_map(|w| wall_piece(corner, w)))
                .collect();
            if !solids.is_empty() {
                handles.push(
                    self.shapes
                        .insert(ColliderBuilder::compound(solids).user_data(tag).build()),
                );
            }
            handles.sort_by_key(|h| h.into_raw_parts());
            self.land.loaded.insert(cell, handles);
        }
    }
}
