//! Give each wall a surviving height from the masonry around it. The
//! broken perimeter has borne more weather. Inside, a return at either
//! end can support a taller face. This is a silhouette model, in metres.
use super::{Plan, inside_yard};
use std::collections::VecDeque;
use wire::valley::grid::{BAYS, centre, step};

pub(super) struct Shelter {
    // Distances to the exposed boundary in half-bays. An outermost
    // cell's centre is one half-bay in from its exposed edge.
    depth: [u16; BAYS],
}

impl Shelter {
    pub fn survey(cells: &Plan) -> Self {
        let built = |i| cells[i] != 0 || inside_yard(centre(i));
        let mut depth = [0; BAYS];
        let mut queue = VecDeque::new();
        for (i, d) in depth.iter_mut().enumerate() {
            if built(i) && (0..4).any(|dir| step(i, dir).is_none_or(|j| !built(j))) {
                *d = 1;
                queue.push_back(i);
            }
        }
        while let Some(i) = queue.pop_front() {
            for j in (0..4).filter_map(|d| step(i, d)) {
                if depth[j] == 0 && built(j) {
                    depth[j] = depth[i] + 2;
                    queue.push_back(j);
                }
            }
        }
        Self { depth }
    }

    pub fn parapet(&self, cells: &Plan, i: usize, dir: usize, bed: f32) -> f32 {
        let Some(j) = step(i, dir).filter(|&j| cells[j] != 0) else {
            return BASE;
        };
        let bays = (self.depth[i] + self.depth[j]) as f32 * 0.25;
        // At each end either flanking cell may still have its transverse
        // wall. A hole on both sides leaves the course unsupported.
        let returns = [(dir + 1) % 4, (dir + 3) % 4]
            .into_iter()
            .filter(|d| cells[i] & cells[j] & (1 << d) == 0)
            .count();
        let supported = (1.5 + 2. * returns as f32 + 0.55 * bed).max(1.);
        let sheltered = (1.4 * bays).min(9.);
        BASE + sheltered.min(1.96 * supported)
    }
}

const BASE: f32 = 3.35;

#[cfg(test)]
mod tests {
    use super::*;
    use wire::valley::grid::{ACTIVE, WIDTH};

    #[test]
    fn removing_braces_and_exposing_the_same_face_lowers_it() {
        let mut cells = [ACTIVE; BAYS];
        let i = WIDTH * 12 + 10;
        let j = i + 1;
        let sheltered = Shelter::survey(&cells);
        let full = sheltered.parapet(&cells, i, 0, 0.);
        for k in [i, j] {
            cells[k] |= 1 << 1;
        }
        let one = sheltered.parapet(&cells, i, 0, 0.);
        cells[i] |= 1 << 3;
        assert_eq!(one, sheltered.parapet(&cells, i, 0, 0.));
        cells[j] |= 1 << 3;
        let bare = sheltered.parapet(&cells, i, 0, 0.);
        assert!(full > one && one > bare);
        // A breach one row away exposes both sides, even if they
        // remain far from the outside edge of the map.
        cells[i - WIDTH] = 0;
        cells[j - WIDTH] = 0;
        let wet = Shelter::survey(&cells);
        assert!(wet.parapet(&cells, i, 0, 0.) < bare);
        assert_eq!(wet.parapet(&cells, j, 2, 0.), wet.parapet(&cells, i, 0, 0.));
        assert_eq!(wet.parapet(&cells, i, 3, 0.), BASE);
    }
}
