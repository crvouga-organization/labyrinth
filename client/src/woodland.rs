//! The same six leaders survive from the distant silhouette to the bark
//! study. Only their tessellation, smaller forks and leaf sprays change.
use super::paint::*;
use bevy::prelude::Vec3;
use std::f32::consts::TAU;
use wire::stream;

fn radial(angle: f32) -> Vec3 {
    let (s, c) = angle.sin_cos();
    v(c, 0., s)
}

#[derive(Clone, Copy)]
struct Limb([Vec3; 4]);

impl Limb {
    fn at(self, t: f32) -> Vec3 {
        let [a, b, c, d] = self.0;
        let u = 1. - t;
        a * (u * u * u) + b * (3. * t * u * u) + c * (3. * t * t * u) + d * (t * t * t)
    }

    // Transport each cross section along the branch. Keeping the same ridges
    // on a twist lets the light follow the grain through a change in direction.
    fn bark(self, b: &mut Paint, radius: f32, sections: usize, sides: usize, color: u32) {
        let mut ring = [Vec3::ZERO; 12];
        let mut across = (self.0[1] - self.0[0]).normalize().any_orthonormal_vector();
        for j in 0..=sections {
            let t = j as f32 / sections as f32;
            let center = self.at(t);
            let tangent = (self.at(t + 0.01) - self.at(t - 0.01)).normalize_or_zero();
            let side = tangent.cross(across).normalize_or_zero();
            across = side.cross(tangent);
            let width = radius * (1.0 - 0.81 * t + 0.43 * (1. - t).powi(8));
            let previous = ring;
            for (i, point) in ring[..sides].iter_mut().enumerate() {
                let a = i as f32 * TAU / sides as f32;
                let (s, c) = (a + t * 0.46).sin_cos();
                let grain = 1. + 0.105 * (a * 4. + t * 2.).sin();
                *point = center + (c * across + s * side) * (grain * width);
            }
            if j == 0 {
                continue;
            }
            for i in 0..sides {
                let k = (i + 1) % sides;
                let out = ring[i] + ring[k] - center * 2.;
                let facet = tint(color, 1. + 0.095 * (i as f32 * 2.4).cos());
                let shade = tint(facet, if j == 1 { 0.69 } else { 0.92 });
                b.face(
                    &[previous[i], previous[k], ring[k], ring[i]],
                    &[shade, shade, facet, facet],
                    out,
                );
                if sides >= 10 {
                    let moss = if out.y > 0.1 || i % 5 == 1 {
                        0x6b713b
                    } else {
                        0x966d50
                    };
                    let lo = previous[i].lerp(previous[k], 0.31);
                    let hi = ring[i].lerp(ring[k], 0.63);
                    let relief = out.normalize() * width * 0.09;
                    b.face(
                        &[lo, lo.lerp(hi, 0.56) + relief, hi],
                        &[facet, moss, shade],
                        out,
                    );
                }
            }
        }
    }
}

#[derive(Clone, Copy)]
struct Foliage {
    shadow: u32,
    bough: u32,
    new: u32,
    hang: f32,
}

// Curl the tips down at the edge of each wind-pressed mass. The narrower
// yellow leaves emerge along sunward creases, the old ones hang in shadow.
fn spray(b: &mut Paint, d: &mut Dice, q: Vec3, axis: Vec3, width: f32, color: u32, count: u8) {
    let around = axis.cross(Y).normalize_or_zero();
    let stem = axis + X * (width * 0.42);
    for j in 0..count {
        let sign = if j % 2 == 0 { 1. } else { -1. };
        let t = j as f32 * 0.15;
        let start = q + stem * t;
        let reach = (stem * (0.62 - t * 0.24)
            + (around * sign * (1. - t) - Y * d.between(0.12, 0.87)) * width)
            * d.between(0.75, 1.25);
        let half = reach.cross(around + Y).normalize_or_zero() * (0.32 * width);
        let ridge = start + 0.52 * reach + Y * (0.09 * width);
        let c = tint(color, d.between(0.86, 1.13));
        let first = b.len();
        b.face(
            &[start, ridge - half, start + reach, ridge + half],
            &[tint(c, 0.7), c, tint(c, 1.16), c],
            Y,
        );
        // The lowest leaves travel with their supporting bough. The tip can
        // flutter independently without pulling the spray away in a gust.
        if b.len() == first + 4 {
            b.crown_from(first, 0.31 + t * 0.47, true);
            b.crown_from(first + 1, 0.6, true);
            b.crown_from(first + 2, 0.89, true);
            b.crown_from(first + 3, 0.6, true);
        }
    }
}

fn crown(
    b: &mut Paint,
    seed: u64,
    center: Vec3,
    span: Vec3,
    leaves: Foliage,
    lod: u8,
    outer: bool,
) {
    let mut d = Dice(seed);
    let start = b.len();
    let offset = d.r() * TAU;
    let dark = leaves.shadow;
    let sun = leaves.new;
    let flex = if outer { 0.34 } else { 0.17 };
    let droop = leaves.hang * span.y;
    let high = center + (Y + X * 0.18 + radial(offset) * 0.21) * span;
    let low = center - (Y * 0.83 + X * 0.12) * span - Y * droop * 0.48;
    // The adjacent arcs belong to a single mass of leaves. Let the light
    // turn continuously over it, even where the silhouette is very coarse.
    let normal = |p| (p - center) / span + Y * 0.27;
    if lod == 0 && !outer {
        for axis in [radial(offset), radial(offset).cross(Y)] {
            let side = axis * span * 1.24;
            b.face(
                &[center - side - Y * span.y * 0.32, high, center + side, low],
                &[leaves.bough, sun, leaves.bough, dark],
                Y,
            );
        }
        b.normals_from(start, normal);
        b.crown_from(start, flex, false);
        return;
    }
    let n = match lod {
        0 => 3,
        1 => 5,
        2 if outer => 6,
        2 => 8,
        _ => 9,
    };
    let mut rim = [Vec3::ZERO; 9];
    let mut lip = rim;
    let mut greens = [0; 9];
    let mut tips = [0; 9];
    for i in 0..n {
        let u = radial(offset + (i as f32 + d.between(-0.11, 0.11)) * TAU / n as f32);
        let r = d.between(0.88, 1.14);
        let rise = d.between(-0.28, 0.18);
        let drape = droop * d.between(0.2, 0.78);
        let size = if lod < 2 { 1.17 } else { 1. };
        rim[i] = center + (u * (r * size) + Y * rise) * span - Y * drape;
        lip[i] = center + (u * (r * 0.8) + Y * d.between(0.51, 0.79) + X * 0.11) * span;
        greens[i] = tint(leaves.bough, 0.94 + rise * 0.27 + d.between(-0.08, 0.08));
        tips[i] = tint(sun, d.between(0.77, 0.97));
    }
    for i in 0..n {
        let k = (i + 1) % n;
        let (a, e, c, f) = (rim[i], rim[k], lip[i], lip[k]);
        let side = (a + e - center * 2.).normalize_or_zero();
        b.face(&[a, e, low], &[greens[i], greens[k], dark], -Y);
        if lod == 0 {
            b.face(&[a, e, high], &[greens[i], greens[k], sun], Y);
        } else {
            b.face(
                &[a, e, f, c],
                &[greens[i], greens[k], tips[k], tips[i]],
                side + Y * 0.38,
            );
            b.face(&[c, f, high], &[tips[i], tips[k], sun], Y);
        }
    }
    b.normals_from(start, normal);
    b.crown_from(start, flex, false);
    if lod < 2 {
        return;
    }
    // Lobed edges: short convex fans catch the light above each fork. Longer
    // sprays underneath hang below the weight of the previous year's growth.
    let start = b.len();
    for i in 0..n {
        let k = (i + 1) % n;
        for j in 0..if lod == 3 { 2 } else { 1 } {
            let t = d.between(0.16, 0.84);
            let out = rim[i].lerp(rim[k], t);
            let upper = lip[i].lerp(lip[k], t);
            let lit = (i + j) % 3 == 0;
            let root = if lit { upper } else { out };
            let anchor = if lit {
                root.lerp(center, 0.28)
            } else {
                upper.lerp(center, 0.26)
            };
            let tangent = (rim[k] - rim[i]) * d.between(0.26, 0.57);
            let end = (root - center) * d.between(0.19, 0.39)
                + if lit {
                    Y * span.y * d.between(0., 0.18)
                } else {
                    -Y * span.y * d.between(0.12, 0.48) - Y * droop * 0.51
                };
            let l = root - tangent;
            let r = root + tangent;
            let a = root + end * 0.77 - tangent * 0.59;
            let bough = root + end + tangent * 0.41;
            let light = if lit { sun } else { greens[k] };
            let shade = if lit { tips[i] } else { tint(greens[i], 0.77) };
            b.face(
                &[anchor, l, a, bough, r],
                &[shade, shade, light, light, shade],
                (root - center) + Y * span.y,
            );
        }
    }
    b.normals_from(start, normal);
    b.crown_from(start, 0.51, true);
    let (count, blades) = match (lod, outer) {
        (3, _) => (9, 4),
        (_, true) => (3, 3),
        _ => (4, 4),
    };
    for i in 0..count {
        let j = (i * 5 + 1) % n;
        let u = (rim[j] - center).normalize();
        let light = i % 3 == 1;
        let from = if light { lip[j] } else { rim[j] };
        let axis = (u * 0.73
            + Y * if light {
                0.28
            } else {
                -0.51 - leaves.hang * 0.71
            })
            * span.x
            * d.between(0.29, 0.48);
        spray(
            b,
            &mut d,
            from - u * span.x * 0.092,
            axis,
            span.x * 0.24,
            if light { sun } else { leaves.bough },
            blades,
        );
    }
}

pub(super) fn tree(b: &mut Paint, seed: u64, base: Vec3, height: f32, quality: u8) {
    let lod = quality.min(3);
    let k = lod as usize;
    let mut d = Dice(stream(seed, 0x74726565));
    let age = ((height - 12.) / 6.).clamp(0., 1.);
    let width = height * (0.029 + 0.018 * age);
    // Swept, broad oaks, upright poplars, silver birches with pendent
    // branchlets and the longer skirts of willows.
    let kind = if age > 0.8 {
        0
    } else {
        (stream(seed, 0x6721) % 6) as usize
    };
    let (reach, depth, hang, grain, shadow, bough, new) = match kind {
        1 => (0.155, 1.4, 0.04, 0x79604b, 0x24483e, 0x517f41, 0xb3c459),
        2 => (0.32, 1.14, 0.59, 0xb9afa0, 0x254e49, 0x678f50, 0xc6c875),
        3 => (0.39, 1.09, 0.93, 0x604840, 0x204341, 0x4d7750, 0x99ae63),
        4 => (0.28, 1.17, 0.13, 0x714c3e, 0x303e37, 0x87833e, 0xd3ac5a),
        _ => (0.35, 1., 0.13, 0x654537, 0x1d4140, 0x507643, 0xa7b758),
    };
    let spread = reach * d.between(0.83, 1.18) + age * 0.16;
    let wind = X * (d.between(-0.055, 0.19) + age * 0.25) + Z * d.between(-0.14, 0.14);
    let angle = d.r() * TAU;
    let leaves = Foliage {
        shadow,
        bough,
        new,
        hang,
    };
    let twist = radial(angle + 1.3) * (0.06 + age * 0.09);
    let trunk = Limb([
        base - Y * width * 0.82,
        base + (Y * 0.30 - twist * 0.5) * height,
        base + (Y * 0.47 + wind + twist) * height,
        base + (Y * 0.86 + wind) * height,
    ]);
    let sections = [1, 2, 5, 9][k];
    trunk.bark(b, width, sections, [3, 4, 7, 12][k], grain);
    if lod >= 2 {
        let mut roots = Dice(stream(seed, 0x617368));
        for i in 0..if lod == 3 { 9 } else { 5 } {
            let u = radial(i as f32 * 2.4 + angle);
            let length = width * roots.between(2.6, 4.8);
            let foot = base + u * length;
            let arc = Limb([
                trunk.at(0.084),
                base + u * width * 0.96 + Y * width * 0.37,
                foot + u.cross(Y) * width * 0.64 - Y * length * 0.05,
                foot - Y * length * 0.39,
            ]);
            arc.bark(
                b,
                width * 0.63,
                if lod == 3 { 5 } else { 3 },
                if lod == 3 { 6 } else { 3 },
                grain,
            );
        }
    }
    for i in 0..6 {
        let mut growth = Dice(stream(seed, 0x627564 + i));
        let u = radial(angle + 2.4 * i as f32 + growth.between(-0.39, 0.39));
        let ratio = i as f32 / 5.;
        let joint = 0.31 + ratio * 0.47 + growth.between(-0.045, 0.05);
        // Anchor the branch to the visible piece of the trunk, including
        // when two long chords approximate the bend at middle distance.
        let step = joint * sections as f32;
        let start = trunk
            .at(step.floor() / sections as f32)
            .lerp(trunk.at(step.ceil() / sections as f32), step.fract());
        let lift = 0.51 + ratio * 0.37 - (depth - 1.) * 0.31 * (1. - ratio)
            + growth.between(-0.091, 0.081) * (1. - ratio);
        let length = spread
            * (1. - ratio.powf(if kind == 1 { 2.1 } else { 1.36 }) * 0.82)
            * growth.between(0.77, 1.14);
        let light = u * length + wind * (0.7 + ratio * 0.43);
        let end = base + (Y * lift + light) * height;
        let elbow = start + (end - start) * 0.48 - Y * height * growth.between(0.015, 0.121);
        let curve = u.cross(Y) * height * growth.between(-0.12, 0.11);
        let limb = Limb([
            start,
            elbow + curve * 0.62,
            end - u * height * 0.12 - curve - Y * height * 0.14,
            end,
        ]);
        let thick = width * (0.63 - ratio * 0.32);
        if lod == 0 {
            let axis = u.cross(Y);
            b.face(
                &[start - axis * thick, start + axis * thick, end],
                &[grain],
                axis.cross(Y),
            );
        } else {
            limb.bark(b, thick, [1, 2, 4, 8][k], [3, 3, 4, 7][k], grain);
        }
        let radius = (0.105 + spread * 0.29) * growth.between(0.9, 1.07) * height;
        let span = v(
            radius,
            height * growth.between(0.105, 0.158) * depth,
            radius * growth.between(0.7, 1.03),
        );
        let mut canopy = leaves;
        canopy.new = tint(new, 0.78 + 0.22 * ratio);
        crown(b, stream(growth.0, 1), end, span, canopy, lod, false);
        if lod == 0 {
            continue;
        }
        // Pair of staggered forks. The lower one reaches around the older
        // limb, the higher one takes the sun on the opposite side.
        for j in 0..if lod == 3 { 3 } else { 2 } {
            let mut bud = Dice(stream(growth.0, 20 + j));
            let dir = u.cross(Y) * if j == 0 { -1. } else { 1. };
            let split = limb.at(0.40 + j as f32 * 0.145);
            let tip = if j == 2 {
                end + X * span.x * 0.56 + Y * span.y * 0.35
            } else {
                split.lerp(end, bud.between(0.53, 0.93)) - Y * span.y * hang * 0.48
                    + dir * radius * bud.between(0.54, 0.95)
                    + u * radius * 0.24
            };
            if lod >= 2 {
                let twig = Limb([
                    split,
                    split + dir * radius * 0.41 - Y * radius * 0.09,
                    tip - Y * radius * 0.52,
                    tip,
                ]);
                twig.bark(
                    b,
                    thick * 0.44,
                    if lod == 3 { 5 } else { 2 },
                    if lod == 3 { 5 } else { 3 },
                    grain,
                );
            }
            let size = span * bud.between(0.46, 0.73);
            canopy.bough = tint(bough, bud.between(0.86, 1.18));
            crown(
                b,
                stream(bud.0, 9),
                tip,
                size,
                canopy,
                if lod == 1 { 0 } else { lod },
                true,
            );
        }
    }
}

#[test]
fn woodland_lod_budget_and_height() {
    use bevy::prelude::Mesh;
    for (seed, height) in [(stream(7, 2711), 19.), (42, 4.7), (17, 10.)] {
        for (lod, cap) in [36, 280, 1_768, 6_500].into_iter().enumerate() {
            let mut paint = Paint::default();
            tree(&mut paint, seed, v(204., 3., -146.), height, lod as u8);
            let mesh = paint.mesh();
            let count = mesh.indices().unwrap().len() / 3;
            assert!(
                count <= cap,
                "tree {seed} level {lod} used {count} triangles"
            );
            let Some(bevy::mesh::VertexAttributeValues::Float32x4(colors)) =
                mesh.attribute(Mesh::ATTRIBUTE_COLOR)
            else {
                panic!("missing canopy weights")
            };
            assert!(colors.iter().any(|c| c[3] == 1.), "rigid trunk");
            assert!(colors.iter().any(|c| (-1.0..0.).contains(&c[3])), "canopy");
            assert_eq!(colors.iter().any(|c| c[3] < -1.), lod >= 2, "fringe");
            let points = mesh
                .attribute(Mesh::ATTRIBUTE_POSITION)
                .unwrap()
                .as_float3()
                .unwrap();
            assert!(points.iter().flatten().all(|f| f.is_finite()));
            let top = points.iter().map(|p| p[1] - 3.).fold(0., f32::max);
            assert!(
                (0.96..1.21).contains(&(top / height)),
                "tree {seed} level {lod} grew to {top} m"
            );
        }
    }
}
