//! Offline walking-eye visibility. A leaf edge or a narrow line of gold is
//! not a readable course. Accumulate terrain and wall horizons front to back
//! (Wang, Robinson & White, 1996, see docs/review.md).
//! Trunks and crowns cover separate angles so a low gap remains a real view.
use wire::{P, forward, grove, region, regrowth, valley};

const RANGE: f32 = 400.;
const HALF: i32 = 39;
const HEIGHT: f32 = 1.17 / 2.;
const COURSE: f32 = 0.005; // About five pixels at 1280x720 with the native 67° vertical FOV.

struct Screen {
    pos: P,
    low: f32,
    high: f32,
    radius: f32,
}

#[derive(Debug, Clone, Copy, Default)]
pub struct Sight {
    pub layered: usize,
    pub occupied: usize,
    pub courses: usize,
    pub deepest: usize,
    pub contiguous: usize,
}

pub struct Landscape {
    seed: u64,
    screens: Vec<Screen>,
}

impl Landscape {
    pub fn new(seed: u64) -> Self {
        let mut screens = vec![];
        let mut tree = |pos, ground, height, trunk, crown| {
            screens.push(Screen {
                pos,
                low: ground,
                high: ground + height * 0.67,
                radius: trunk,
            });
            screens.push(Screen {
                pos,
                low: ground + height * 0.42,
                high: ground + height,
                radius: crown,
            });
        };
        for x in grove::X {
            for z in grove::Z {
                for t in region::trees(seed, (x, z)) {
                    let form = grove::Form::new(grove::Crown::from_seed(t.seed).model);
                    // The maximum branch sweep includes isolated outlying
                    // leaves. Use only the leafy interior as an opaque mass.
                    let crown = 0.48 * (form.species.clearance(t.height) - grove::SWAY);
                    tree(
                        t.pos,
                        region::height(seed, t.pos.x, t.pos.z),
                        t.height,
                        t.radius(),
                        crown,
                    );
                }
            }
        }
        for t in regrowth::all(seed)
            .iter()
            .filter(|t| t.model == regrowth::TREE)
        {
            tree(
                t.pos,
                t.base,
                t.height(),
                t.solid_radius(),
                regrowth::form(t.model).radius * t.scale * 0.8,
            );
        }
        for r in regrowth::all(seed)
            .iter()
            .filter(|r| r.model != regrowth::TREE)
        {
            if r.model != regrowth::FERN {
                screens.push(Screen {
                    pos: r.pos,
                    low: r.base,
                    high: r.base + r.height(),
                    radius: regrowth::form(r.model).radius * r.scale * 0.82,
                });
            }
        }
        Self { seed, screens }
    }

    /// The central 78° of a walk at 16:9. No steering and no searching
    /// other headings after the fact. Excludes time-dependent fog and light.
    pub fn trace(&self, eye: P, height: f32, toward: f32) -> Sight {
        let mut result = Sight::default();
        let mut streak = 0;
        let mut masks = Vec::new();
        let mut hits = Vec::new();
        for i in -HALF..=HALF {
            let direction = forward(toward + (i as f32).to_radians());
            hits.clear();
            for stone in valley::walls(self.seed) {
                if let Some((a, b)) = slab(stone.center - eye, stone.half, direction) {
                    hits.push((a, b, stone.top));
                }
            }
            if hits.is_empty() {
                streak = 0;
                continue;
            }
            hits.sort_unstable_by(|a, b| a.0.total_cmp(&b.0));
            masks.clear();
            for s in &self.screens {
                let delta = s.pos - eye;
                let across = (delta.x * direction.z - delta.z * direction.x).abs();
                if across > s.radius {
                    continue;
                }
                let range = delta.dot(direction);
                if range <= 0. || range >= RANGE {
                    continue;
                }
                let near = (range - (s.radius * s.radius - across * across).sqrt()).max(0.1);
                masks.push((
                    near,
                    ((s.low - height) / range).atan(),
                    ((s.high - height) / range).atan(),
                ));
            }
            masks.sort_unstable_by(|a, b| a.1.total_cmp(&b.1));
            let mut limit = f32::NEG_INFINITY;
            let mut range = 0.5;
            let mut edge = 0.;
            let mut seen = 0;
            for &(near, far, top) in &hits {
                while range < near {
                    let q = eye + direction * range;
                    limit = limit.max((region::height(self.seed, q.x, q.z) - height) / range);
                    range += 0.5;
                }
                let slope = ((top - height) / near).max((top - height) / far);
                if slope > limit
                    && near > edge + 1.
                    && exposed(near, limit.atan(), slope.atan(), &masks)
                {
                    seen += 1;
                }
                edge = far.max(edge);
                limit = limit.max(slope);
            }
            if seen >= 3 {
                result.layered += 1;
                streak += 1;
                result.contiguous = result.contiguous.max(streak);
            } else {
                streak = 0;
            }
            result.occupied += usize::from(seen != 0);
            result.courses += seen;
            result.deepest = result.deepest.max(seen);
        }
        result
    }
}

// Sorted interval union. Overlapping leaves cannot add negative occlusion.
// A hole smaller than a legible course does not qualify on its own.
fn exposed(distance: f32, low: f32, high: f32, masks: &[(f32, f32, f32)]) -> bool {
    let mut bottom = low.max(-HEIGHT);
    let top = high.min(HEIGHT);
    for &(depth, from, to) in masks {
        if top - bottom < COURSE {
            return false;
        }
        if depth < distance {
            if from - bottom >= COURSE {
                return true;
            }
            bottom = bottom.max(to);
        }
    }
    top - bottom >= COURSE
}

fn slab(delta: P, half: P, dir: P) -> Option<(f32, f32)> {
    let mut from = 0_f32;
    let mut to = RANGE;
    for (d, h, v) in [(delta.x, half.x, dir.x), (delta.z, half.z, dir.z)] {
        if v.abs() < 1e-6 {
            if d.abs() > h {
                return None;
            }
        } else {
            let (a, b) = ((d - h) / v, (d + h) / v);
            from = from.max(a.min(b));
            to = to.min(a.max(b));
            if from >= to {
                return None;
            }
        }
    }
    (from > 0.).then_some((from, to))
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn thin_edges_and_hidden_courses_fail() {
        assert!(!exposed(80., 0.07, 0.071, &[]));
        assert!(!exposed(
            80.,
            0.07,
            0.12,
            &[(10., 0.04, 0.10), (70., 0.09, 0.14)]
        ));
        assert!(!exposed(
            80.,
            0.07,
            0.12,
            &[(10., 0.04, 0.10), (70., 0.103, 0.14)]
        ));
        assert!(exposed(
            80.,
            0.07,
            0.12,
            &[(10., 0.04, 0.10), (70., 0.115, 0.14)]
        ));
        assert!(exposed(80., 0.07, 0.12, &[(120., 0., 0.16)]));
    }
}
