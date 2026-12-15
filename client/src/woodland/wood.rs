use super::*;

#[derive(Clone, Copy)]
pub(super) struct Limb(pub [Vec3; 4]);

impl Limb {
    pub fn at(self, t: f32) -> Vec3 {
        let [a, b, c, d] = self.0;
        let u = 1. - t;
        a * (u * u * u) + b * (3. * t * u * u) + c * (3. * t * t * u) + d * (t * t * t)
    }

    /// Anchor a fork to the actual chord drawn at this level.
    pub fn joint(self, t: f32, sections: usize) -> Vec3 {
        let n = sections as f32;
        let step = t * n;
        self.at(step.floor() / n)
            .lerp(self.at(step.ceil() / n), step.fract())
    }

    pub fn bark(self, b: &mut Paint, radii: [f32; 2], sections: usize, sides: usize, color: u32) {
        tube(b, sections, sides, color, |j| {
            let t = j as f32 / sections as f32;
            (self.at(t), radii[0] + (radii[1] - radii[0]) * t)
        });
    }
}

// Carry the radial frame around each bend. Adjacent segments share a
// ring, including the normals along each continuing ridge of bark.
fn tube(
    b: &mut Paint,
    sections: usize,
    sides: usize,
    color: u32,
    profile: impl Fn(usize) -> (Vec3, f32),
) {
    let mut across = (profile(1).0 - profile(0).0)
        .normalize()
        .any_orthonormal_vector();
    let start = b.len() as u32;
    for j in 0..=sections {
        let t = j as f32 / sections as f32;
        let (center, width) = profile(j);
        let tangent =
            (profile((j + 1).min(sections)).0 - profile(j.saturating_sub(1)).0).normalize_or_zero();
        let side = tangent.cross(across).normalize_or_zero();
        across = side.cross(tangent);
        for i in 0..sides {
            let a = i as f32 * TAU / sides as f32;
            let (s, c) = (a + t * 0.27).sin_cos();
            let out = across * c + side * s;
            let grain = (4. * a + 1.7 * t).sin();
            let q = center + out * (width * (1. + 0.064 * grain));
            let face = tint(color, (0.71 + 0.29 * t.sqrt()) * (1. + 0.19 * grain));
            b.point(q, out, face);
            if j > 0 {
                let n = sides as u32;
                let a = start + (j as u32 - 1) * n + i as u32;
                let c = if i + 1 == sides { a + 1 - n } else { a + 1 };
                // Survey +Z is Bevy -Z. Reverse the ring's winding.
                b.indices.extend([a, c + n, c, a, a + n, c + n]);
            }
        }
    }
}

pub(super) fn trunk(b: &mut Paint, tree: &Tree, leader: Limb, radius: f32, segments: usize) {
    let lod = tree.lod as usize;
    let foot = -Y * radius * 0.86;
    if lod == 0 {
        let end = leader.at(0.81);
        return tube(b, 1, 3, tree.c.bark, |j| {
            if j == 0 {
                (foot, radius * 1.11)
            } else {
                (end, radius * 0.45)
            }
        });
    }
    let neck = leader.0[0];
    let arc = Limb([
        foot,
        Y * (0.12 * tree.h) + Z * radius * 0.53,
        neck - (leader.0[1] - neck) * 0.37,
        neck,
    ]);
    let lower = [0, 1, 3, 5][lod];
    let sides = [0, 4, 8, 10][lod];
    let start = b.len();
    tube(b, lower + segments, sides, tree.c.bark, |j| {
        if j <= lower {
            let t = j as f32 / lower as f32;
            (arc.at(t), radius * (0.92 + 0.46 * (1. - t).powi(4)))
        } else {
            let t = (j - lower) as f32 / segments as f32;
            (leader.at(t), radius * (0.92 - 0.77 * t))
        }
    });
    if lod < 2 {
        return;
    }
    // Split grain and strips of peeling bark follow the actual surface,
    // starting and ending in its rings. Damp feet carry darker growth.
    let at = |b: &Paint, i: usize| {
        let [x, y, z] = b.points[start + i];
        v(x, y, -z)
    };
    let mut d = Dice(stream(tree.id, 0x6261726b));
    for j in 0..lower + segments / 2 {
        for i in 0..sides {
            let k = j * sides + i;
            let next = j * sides + (i + 1) % sides;
            let (a, c, tip) = (at(b, k), at(b, next), at(b, k + sides));
            let normal = (c - a).cross(tip - a).normalize_or_zero();
            let relief = normal * radius * d.between(0.025, 0.085);
            let mark = if j <= 1 && d.r() < tree.site.water * 0.76 {
                0x68713e
            } else {
                tint(tree.c.bark, d.between(0.52, 1.24))
            };
            let split = a.lerp(c, d.between(0.29, 0.72));
            let top = tip.lerp(at(b, next + sides), d.between(0.14, 0.87));
            let ridge = split.lerp(top, d.between(0.26, 0.77)) + relief;
            b.face(
                &[split, ridge, top],
                &[tint(mark, 0.7), mark, tree.c.bark],
                normal,
            );
        }
    }
}

pub(super) fn roots(b: &mut Paint, tree: &Tree, radius: f32) {
    let mut d = Dice(stream(tree.id, 0x726f6f74));
    let count = if tree.lod == 3 { 9 } else { 5 };
    for i in 0..count {
        let u = radial(tree.yaw + 2.4 * i as f32 + d.between(-0.24, 0.24));
        let length = radius * d.between(2.1, 4.2);
        let foot = tree.ground(tree.base + u * length);
        let normal = u.cross(Y);
        let arc = Limb([
            tree.base + Y * radius * 1.65,
            tree.base + u * radius * 0.96 + Y * radius * 0.49,
            foot + normal * radius * d.between(-0.66, 0.66) + Y * radius * 0.31,
            foot - Y * radius * 0.45,
        ]);
        let damp = tree.site.water * (1. - tree.site.light * 0.44);
        let bark = if d.r() < damp { 0x515536 } else { tree.c.bark };
        let (segments, sides) = if tree.lod == 3 { (5, 6) } else { (2, 3) };
        arc.bark(b, [radius * 0.71, radius * 0.11], segments, sides, bark);
        // Moisture shelters a few clumps of broad fronds on the root shoulders.
        // Dry stems leave individual fallen leaves instead. Both follow the
        // resolved ground even if a root crosses a tile boundary.
        if i < 3 || tree.lod == 3 {
            let at = tree.ground(foot + normal * (radius * 0.64));
            if at.y < wire::harbor::SEA + 0.18 {
                continue;
            }
            if d.r() < damp + 0.22 {
                for j in 0..5 {
                    let out = radial(2.4 * j as f32 + d.between(-0.31, 0.31));
                    let length = (0.26 + 0.55 * damp) * d.between(0.73, 1.32);
                    let end = at + (out * 0.86 + Y * d.between(0.32, 1.24)) * length;
                    let mid = at.lerp(end, 0.64) + Y * 0.18 * length;
                    let w = out.cross(Y) * d.between(0.065, 0.13) * length;
                    let tip = tint(tree.c.fresh, 0.78 + 0.17 * tree.site.light);
                    let first = b.len();
                    b.face(
                        &[at - Y * 0.015, mid + w, end, mid - w],
                        &[0x253e30, 0x517239, tip, 0x406438],
                        Y,
                    );
                    if b.len() == first + 4 {
                        b.breeze_from(first + 1, 0.23);
                        b.colors[first + 2][3] = 0.53;
                    }
                }
            } else {
                for j in 0..4 {
                    let out = radial(j as f32 * 2.4 + d.r());
                    let mid = at + out * d.between(0.04, 0.42);
                    let w = out.cross(Y) * 0.046;
                    let on_floor = |p| tree.ground(p) + Y * 0.009;
                    b.face(
                        &[
                            on_floor(mid - out * 0.08),
                            on_floor(mid + w),
                            on_floor(mid + out * 0.13),
                            on_floor(mid - w),
                        ],
                        &[0x624731, 0x996236, 0xc69446, 0x88733e],
                        Y,
                    );
                }
            }
        }
    }
}

/// Only the landmark has a fixed root beside a possible cutting. Give each
/// stone one separating plane. On that side growth slows from the flared
/// trunk to the available span. Clear sides keep their original silhouette.
pub(super) fn fit_stone(
    b: &mut Paint,
    tree: &Tree,
    first: usize,
    roots: usize,
    walls: &[wire::Block],
) {
    use wire::grove::{FLARE, SWAY};
    let base = tree.base;
    let reach = tree.form.species.clearance(tree.h) - SWAY;
    let keep = tree.radius() * FLARE;
    let mut room = [reach; 4];
    for wall in walls {
        let d = wall.center - p(base.x, base.z);
        let x = d.x.abs() - wall.half.x;
        let z = d.z.abs() - wall.half.z;
        let side = if x > z {
            usize::from(d.x < 0.)
        } else {
            2 + usize::from(d.z < 0.)
        };
        room[side] = room[side].min(x.max(z) - SWAY);
    }
    if room == [reach; 4] {
        return;
    }
    let bend = |offset: f32, axis: usize| {
        let span = room[axis + usize::from(offset < 0.)];
        let u = offset.abs() - keep;
        if u <= 0. || span >= reach {
            return (offset, 1.);
        }
        // u/(1+ku) meets the upright trunk with unit slope. Apply the
        // reciprocal derivative to the normal to preserve the bark light.
        let k = (span - keep).max(0.001).recip() - (reach - keep).recip();
        let scale = (1. + k * u).recip();
        ((keep + u * scale).copysign(offset), scale * scale)
    };
    for i in first..b.len() {
        let [x, y, z] = b.points[i];
        let (dx, sx) = bend(x - base.x, 0);
        let (dz, sz) = bend(-z - base.z, 2);
        if sx == 1. && sz == 1. {
            continue;
        }
        let (nx, nz) = (base.x + dx, base.z + dz);
        let lift = if i >= roots {
            region::height(tree.page, nx, nz) - region::height(tree.page, x, -z)
        } else {
            0.
        };
        b.points[i] = [nx, y + lift, -nz];
        b.normals[i] = (Vec3::from(b.normals[i]) / v(sx, 1., sz))
            .normalize()
            .to_array();
    }
}
