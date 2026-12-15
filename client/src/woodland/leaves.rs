use super::*;

/// A shoot opens along its supporting branch. Its upper fold catches the
/// sky, the old lower leaves trail under the fork. Neither side is closed.
#[derive(Clone, Copy)]
pub(super) struct Spray {
    pub tip: Vec3,
    pub out: Vec3,
    pub span: f32,
    pub rise: f32,
    pub hang: f32,
    pub light: f32,
}

impl Spray {
    pub fn paint(self, b: &mut Paint, tree: &Tree, seed: u64, fork: bool, broad: bool) {
        let lod = tree.lod;
        let mut d = Dice(seed);
        let side = self.out.cross(Y);
        let length = self.span * d.between(0.86, 1.18);
        let width = self.span * 1.08;
        let left = width * d.between(0.74, 1.06);
        let right = width * d.between(0.77, 1.12);
        let droop = self.hang * length;
        let lean = d.between(-0.28, 0.31);
        let lit = tint(tree.c.fresh, 0.69 + 0.25 * self.light);
        let mid = tint(tree.c.leaf, 0.75 + 0.30 * self.light);
        let shade = tint(tree.c.dark, 0.85 + 0.20 * self.light);
        let groups = match lod {
            1 if fork => 3,
            1 => 4,
            2 if fork => 4,
            2 => 6,
            _ if fork => 6,
            _ => 9,
        };
        let first = b.len();
        let normal = |q: Vec3| ((q - self.tip) / self.span + Y * 0.39).normalize_or_zero();
        let rows = match (lod, fork) {
            (1, true) => 2,
            (1, _) | (_, true) => 4,
            _ => 5,
        };
        let mut strokes = [[Vec3::ZERO; 3]; 10];
        let mut previous = 0;
        for i in 0..=groups {
            let t = 2. * i as f32 / groups as f32 - 1.;
            let mut noise = Dice(stream(seed, (120. * (1. + t)).round() as u64));
            let (u, arch) = (t * TAU * 0.25).sin_cos();
            let span = side * u * if t < 0. { left } else { right };
            let drift = lean * u;
            let spine = self.tip
                + span
                + self.out * length * (drift - 0.17 * u * u)
                + Y * (self.rise * drift - droop * (0.23 + 0.25 * u * u));
            let rise = self.rise * (arch * (1.11 - 0.11 * arch) + noise.between(-0.08, 0.08) * u);
            let ridge = spine
                + side * length * lean * arch
                + self.out * length * (-0.58 + 0.18 * u) * arch
                + Y * (rise * 0.79 + droop * 0.23 * arch);
            let shoulder = spine
                + self.out * length * arch * noise.between(0.31, 0.68)
                + Y * (rise + droop * 0.18 * arch);
            let mut edge = spine
                + self.out * length * arch * noise.between(0.88, 1.12)
                + Y * (self.rise * noise.between(-0.08, 0.37) - droop * 0.21) * arch;
            let mut low = spine
                - self.out * length * (0.48 - 0.12 * u) * arch
                - Y * (self.rise * noise.between(0.47, 0.82) + droop * 0.53) * arch;
            // Broad, overlapping shelves catch the light along the rim.
            // Keep the same horizontal reach and the same terminal buds.
            edge.y += (shoulder.y - edge.y).max(0.) * tree.rain.shelf * 0.52;
            low.y += self.rise * arch * tree.rain.shelf * 0.25;
            strokes[i] = [shoulder, edge, low];
            let top = tint(lit, d.between(0.88, 1.08));
            let current = b.len() as u32;
            if i == 0 || i == groups {
                b.point(spine, normal(spine), mid);
            } else if rows > 2 {
                b.point(ridge, normal(ridge), tint(top, 0.84));
                b.point(shoulder, normal(shoulder), top);
                b.point(edge, normal(edge), tint(mid, d.between(0.88, 1.11)));
                if rows == 5 {
                    let hem = edge.lerp(low, 0.51) + self.out * length * 0.34 * arch
                        - Y * self.rise * arch * 0.32;
                    b.point(hem, normal(hem), tint(mid, 0.71));
                }
                b.point(low, normal(low), shade);
            } else {
                let bottom = low.lerp(edge, 0.58) + self.out * length * 0.58 - Y * self.rise * 0.23;
                b.point(shoulder, normal(shoulder), tint(top, 0.94));
                b.point(bottom, normal(low), tint(mid, 0.76));
            }
            if i > 0 {
                for j in 0..rows - 1 {
                    if i == 1 {
                        b.indices.extend([previous, current + j + 1, current + j]);
                    } else if i == groups {
                        b.indices.extend([previous + j, previous + j + 1, current]);
                    } else {
                        let (a, c) = (previous + j, current + j);
                        b.indices.extend([a, a + 1, c, c, a + 1, c + 1]);
                    }
                }
            }
            previous = current;
        }
        b.crown_from(first, if fork { 0.36 } else { 0.21 }, false);
        if lod < 2 {
            return;
        }
        // Overlap the cuts in the outer fold with small lobes of new growth.
        // Each lobe shares an anchor with the supporting edge, and each leaf
        // starts along its lobe. The wind weights increase only towards tips.
        let mut fringe = Dice(stream(seed ^ tree.id, 0x62727573));
        for i in 0..groups {
            let sun = i % 3 == 0;
            let [ridge, lip, low] = strokes[i];
            let [peak, right, drop] = strokes[i + 1];
            let (a, c) = if sun {
                (ridge, peak)
            } else if i % 2 == 0 {
                (low, drop)
            } else {
                (lip, right)
            };
            let edge = a.lerp(c, fringe.between(0.22, 0.78));
            let base = edge.lerp(self.tip, 0.13);
            let fan = (c - a) * fringe.between(0.32, 0.61);
            let reach = (edge - self.tip).normalize_or_zero() * length * fringe.between(0.17, 0.41)
                + Y * if sun {
                    self.rise * 0.04
                } else {
                    -0.13 * length - 0.58 * droop
                };
            let (top, bottom) = if sun { (lit, mid) } else { (mid, shade) };
            let end = base + reach;
            let first = b.len();
            b.face(
                &[
                    base.lerp(ridge, 0.26),
                    base - fan,
                    end - fan * 0.61,
                    end + fan * 0.28,
                    base + fan,
                ],
                &[bottom, bottom, top, top, bottom],
                Y + self.out,
            );
            b.normals_from(first, normal);
            b.crown_from(first, 0.47, true);
            if i % 2 == 0 || lod == 3 {
                let axis = (reach.normalize_or_zero() + self.out * 0.24)
                    * length
                    * fringe.between(0.13, 0.31);
                if broad {
                    // One fewer terminal cluster on each of the three
                    // sprays pays for the climber and rosette on the fork.
                    if i != 2 {
                        rainforest::blade(b, end - reach * 0.28, axis, side, top, lod);
                    }
                    continue;
                }
                leaflets(
                    b,
                    &mut fringe,
                    end - reach * 0.28,
                    axis,
                    side,
                    top,
                    if lod == 3 {
                        5
                    } else if fork {
                        2
                    } else {
                        3
                    },
                );
            }
        }
    }
}

// Three curved profiles trace the same leaders seen from different sides.
// Each edge follows the outermost living shoot at that height. Missing or
// suppressed branches leave a shorter contour instead of a full shell.
pub(super) fn distant(b: &mut Paint, tree: &Tree, crown: Spray, tips: [Option<Spray>; 8]) {
    let first = b.len();
    let mut d = Dice(stream(tree.shape, 611));
    let bottom = |s: &Spray| s.tip.y - 0.71 * s.rise - s.span * s.hang;
    let floor = tips
        .iter()
        .flatten()
        .map(bottom)
        .fold(bottom(&crown), f32::min);
    for layer in 0..3 {
        let start = b.len() as u32;
        let axis = radial((layer as f32 + d.between(-0.13, 0.13)) * TAU / 6.);
        let front = axis.cross(Y);
        for (i, t) in [0.06, 0.22, 0.41, 0.65, 0.83, 0.97].into_iter().enumerate() {
            for hand in [-1., 1.] {
                let along = axis * hand;
                let h = floor + (tree.h - floor) * (t + d.between(-0.045, 0.038)).min(1.);
                let center = crown.tip * v(t, 0., t) + Y * h;
                let mut extent = 0.022 * tree.h;
                let mut q = center + along * extent;
                let mut normal = along;
                for patch in tips.iter().flatten().chain([&crown]) {
                    let delta = patch.tip - center;
                    let y = -delta.y
                        / if delta.y < 0. {
                            patch.rise
                        } else {
                            patch.tip.y - bottom(patch)
                        };
                    if y.abs() > 1. {
                        continue;
                    }
                    let width = (1. - y * y).sqrt();
                    let edge = delta.dot(along) + patch.span * width * 0.97;
                    if edge > extent {
                        extent = edge;
                        q = center + along * edge + front * (delta.dot(front) * 0.75);
                        normal = along * width + Y * (y * 0.78 + 0.34) + patch.out * 0.36;
                    }
                }
                let color = match i {
                    0 => tree.c.dark,
                    1..=3 => tint(tree.c.leaf, d.between(0.76, 1.14)),
                    _ => tint(tree.c.fresh, d.between(0.79, 0.96)),
                };
                // Draw the lower shelves a little higher, keeping each
                // projected width and the leader's height intact.
                q.y += tree.rain.shelf * (1. - t) * t * 0.12 * tree.h;
                b.point(q, normal.normalize_or_zero(), color);
            }
            if i > 0 {
                let a = start + (i as u32 - 1) * 2;
                b.indices.extend([a, a + 1, a + 2, a + 2, a + 1, a + 3]);
            }
        }
    }
    b.crown_from(first, 0.23, false);
}

fn leaflets(
    b: &mut Paint,
    dice: &mut Dice,
    base: Vec3,
    axis: Vec3,
    side: Vec3,
    color: u32,
    count: u8,
) {
    let length = axis.length();
    for i in 0..count {
        let hand = if i % 2 == 0 { 1. } else { -1. };
        let t = i as f32 / count as f32;
        let start = base + axis * (0.64 * t);
        let end = start
            + axis * dice.between(0.48, 0.84)
            + (side * hand * (0.43 - t * 0.25) - Y * dice.between(0.1, 0.4)) * length;
        let w = (end - start).cross(side + Y).normalize_or_zero() * (0.18 * length);
        let vein = start.lerp(end, 0.48) + Y * 0.12 * length;
        let first = b.len();
        let c = tint(color, dice.between(0.87, 1.13));
        b.face(
            &[start, vein - w, end, vein + w],
            &[tint(c, 0.69), c, tint(c, 1.12), c],
            Y,
        );
        if b.len() == first + 4 {
            for (j, flex) in [0.47 + t * 0.19, 0.69, 0.88, 0.69].into_iter().enumerate() {
                b.colors[first + j][3] = -1. - flex;
            }
        }
    }
}
