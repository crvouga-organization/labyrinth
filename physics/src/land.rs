//! Only the ground near active bodies needs Rapier colliders. The world-space
//! tile key rides on the collider so checkpoint restore reuses identical handles.
use super::*;
use std::collections::{BTreeMap, BTreeSet};
use wire::region::{self, CELLS, SIZE, STEP, Tile};

const TAG: u128 = 0x4c414e44u128 << 64;
#[derive(Default)]
pub(super) struct Land {
    pub seed: u64,
    loaded: BTreeMap<Tile, Vec<ColliderHandle>>,
}

pub(super) fn fine(shapes: &mut ColliderSet) {
    for (south, north) in region::SITES {
        let width = terrain::BANK * 2.;
        let length = north - south;
        let heights = nalgebra::DMatrix::from_fn(
            (length / terrain::SPACING) as usize + 1,
            (width / terrain::SPACING) as usize + 1,
            |r, c| {
                terrain::survey(
                    c as f32 * terrain::SPACING - terrain::BANK,
                    r as f32 * terrain::SPACING + south,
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
                .translation(vector![0., 0., south + length * 0.5])
                .build(),
        );
    }
}
impl World {
    pub fn resume(&mut self, seed: u64) {
        self.land.seed = seed;
        self.land.loaded.clear();
        for (handle, c) in self.shapes.iter() {
            let tag = c.user_data;
            if tag >> 64 == TAG >> 64 {
                let tile = ((tag >> 32) as i32, tag as i32);
                self.land.loaded.entry(tile).or_default().push(handle);
            }
        }
    }
    pub(super) fn follow_ground(&mut self) {
        let mut wanted = BTreeSet::new();
        for &handle in &self.ids {
            let b = &self.bodies[handle];
            if !b.is_enabled() {
                continue;
            }
            let q = b.translation();
            if q.x.abs() < 10. && (11. ..52.).contains(&q.z) {
                continue;
            }
            if q.x.abs() < terrain::BANK - 4.
                && region::SITES
                    .iter()
                    .any(|&(lo, hi)| q.z > lo + 4. && q.z < hi - 4.)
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
            let mut hills = HeightField::with_flags(
                heights,
                vector![SIZE, 1., SIZE],
                HeightFieldFlags::FIX_INTERNAL_EDGES,
            );
            for c in 0..CELLS {
                for r in 0..CELLS {
                    let inside = region::detailed(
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
                    .translation(vector![corner.x + SIZE * 0.5, 0., corner.z + SIZE * 0.5])
                    .user_data(tag)
                    .build(),
            );
            let mut handles = vec![handle];
            let trees: Vec<_> = region::trees(seed, cell)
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
                .collect();
            if !trees.is_empty() {
                handles.push(
                    self.shapes
                        .insert(ColliderBuilder::compound(trees).user_data(tag).build()),
                );
            }
            handles.sort_by_key(|h| h.into_raw_parts());
            self.land.loaded.insert(cell, handles);
        }
    }
}
