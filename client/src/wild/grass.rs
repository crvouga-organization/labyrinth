//! Decode the selected tufts. Indexing, eligibility and natural forms are
//! offline. Contact follows the same triangle as the walker at each root.
use super::{
    atlas::{Detail, EXPOSED, TUFTS, Tuft},
    cover, *,
};
use crate::landscape::soil::{Ground, mix};

pub(super) fn sward(plots: &mut [Paint], seed: u64, key: Tile, lod: i32, rows: &Heights) {
    let Some(tile) = cover::lookup(seed, key) else {
        return;
    };
    let corner = tile.corner;
    let anchor = |q: P| {
        let u = (q.x - corner.x) / STEP;
        let w = (q.z - corner.z) / STEP;
        let valid = 0. ..CELLS as f32;
        let y = if tile.town.contains(q) {
            wire::terrain::town::height(seed, q)
        } else if !valid.contains(&u) || !valid.contains(&w) || region::detailed(seed, q.x, q.z) {
            region::height(seed, q.x, q.z)
        } else {
            let (i, j) = (u as usize, w as usize);
            let (u, w) = (u.fract(), w.fract());
            rows[j][i] * (1. - u.max(w))
                + rows[j + 1][i + 1] * u.min(w)
                + rows[j][i + 1] * (u - w).max(0.)
                + rows[j + 1][i] * (w - u).max(0.)
        };
        v(q.x, y, q.z)
    };
    let close = lod == 2;
    let count = if close { TUFTS } else { EXPOSED };
    let walls = if close {
        wire::valley::local_walls(seed, key).collect::<Vec<_>>()
    } else {
        Vec::new()
    };
    for j in 0..CELLS {
        for i in 0..CELLS {
            let (stamp, mask) = tile.square(i, j);
            if mask == 0 {
                continue;
            }
            // Four smaller batches keep frustum tests and uploads local.
            let plot = if close {
                i / (CELLS / 2) + 2 * (j / (CELLS / 2))
            } else {
                0
            };
            let b = &mut plots[plot];
            let base = corner + p(i as f32 * STEP, j as f32 * STEP);
            let mut dry = None;
            for (k, tuft) in stamp[..count].iter().enumerate() {
                if mask & (1 << k) == 0 {
                    continue;
                }
                let q = base + tuft.origin;
                if matches!(tuft.detail, Detail::Gravel) {
                    if close {
                        gravel(b, q, tuft, anchor);
                    }
                    continue;
                }
                let ground = tile.underfoot(i, j, tuft.origin);
                let tuft = &shoot(*tuft, ground);
                let lean = v(tuft.lean.x, 0., tuft.lean.z);
                let shade = tint(tuft.green, 0.52 + 0.12 * ground.wear);
                for (i, blade) in tuft.blades[..if close { 4 } else { 2 }].iter().enumerate() {
                    let [left, right] = blade.feet(q).map(|q| anchor(q) - Y * ROOT_DEPTH);
                    let base = (left + right) * 0.5;
                    let h = tuft.length * blade.scale;
                    let radial = v(blade.radial.x, 0., blade.radial.z);
                    let bend = lean + radial * if i == 2 { 1.3 } else { 0.48 };
                    let top = base + (Y + bend) * h;
                    let top = top.with_y(top.y.max(anchor(p(top.x, top.z)).y + h * 0.29));
                    let flex = (h * 1.47).min(1.);
                    // Roll the lit edge towards the tip as the blade opens.
                    // Each strip shares both knee vertices.
                    // Winding depends only on the horizontal reach, so
                    // projecting its root to a slope cannot flip the face.
                    let start = b.len() as u32;
                    let root = (Y + radial * (0.36 + 0.2 * blade.scale)).normalize();
                    let face = (Y - bend * 0.38).normalize();
                    swaying(b, left, root, shade, ROOT_FLEX);
                    swaying(b, right, root, tint(tuft.green, 0.73), ROOT_FLEX);
                    let triangle = |a: u32, b: u32, c: u32| {
                        if radial.dot(bend) < 0. {
                            [start + a, start + b, start + c]
                        } else {
                            [start + a, start + c, start + b]
                        }
                    };
                    if i == 3 {
                        let knee = base + (Y * 0.63 + bend * 0.21) * h;
                        let breadth = 0.43 + 0.21 * ground.shade;
                        let half = radial.cross(Y) * (blade.width * breadth);
                        swaying(b, knee + half, root, tint(tuft.green, 1.12), flex * 0.28);
                        swaying(b, knee - half, root, tint(tuft.green, 0.92), flex * 0.28);
                        swaying(b, top, face, tuft.tip, flex);
                        b.indices.extend(triangle(0, 1, 2));
                        b.indices.extend(triangle(0, 2, 3));
                        b.indices.extend(triangle(3, 2, 4));
                    } else {
                        swaying(b, top, face, tuft.tip, flex);
                        b.indices.extend(triangle(0, 1, 2));
                    }
                }
                if let Detail::Blossom(petal) = tuft.detail {
                    bloom(b, q, tuft, petal, lean, anchor);
                }
                if close {
                    let leaves = basal_leaves(mask, ground);
                    if leaves > 0
                        && *dry.get_or_insert_with(|| dry_cell(seed, base))
                        && !walls.iter().any(|wall| wall.contains(q, 0.36))
                    {
                        let stem = anchor(q);
                        if stem.y > harbor::SEA + 0.33 {
                            rosette(b, stem, tuft, leaves, ground, anchor);
                        }
                    }
                }
            }
        }
    }
}

// Reserve the entire bank for river planting. A triangle carrying stage
// in this square or within 24 cm of its edge shares at least one of these
// four vertices. Read them only once, and only when a plant could spread.
fn dry_cell(seed: u64, base: P) -> bool {
    let site = wire::haven::site(seed);
    [
        base,
        base + p(STEP, 0.),
        base + p(0., STEP),
        base + p(STEP, STEP),
    ]
    .into_iter()
    .all(|q| wire::inlet::stage(seed, q).is_none() && site.wet(q) == 0.)
}

fn swaying(b: &mut Paint, q: Vec3, normal: Vec3, colour: u32, flex: f32) {
    b.point(q, normal, colour);
    b.colors.last_mut().unwrap()[3] = 1. - flex;
}

// Shorten the prepared form inside its swept clearance. Never re-roll a
// neighbour, move a foot, or amplify the reach certified by the compiler.
fn shoot(mut tuft: Tuft, ground: Ground) -> Tuft {
    let growth = ground.growth();
    tuft.length *= (0.79 + 0.27 * growth - 0.23 * ground.wear).min(1.);
    tuft.green = mix(tuft.green, ground.foliage(), 0.48);
    tuft.tip = mix(tuft.tip, tint(tuft.green, 1.26), 0.26 + 0.33 * ground.shade);
    tuft
}

// A 4 m² patch budgets six triangles per surviving tuft. In a gap, spend
// at most the missing neighbours' triangles on low leaves of live plants.
// Use the whole compiled mask, including the blades hidden at middle LOD.
fn basal_leaves(mask: u16, ground: Ground) -> usize {
    let neighbours = mask.count_ones() as usize;
    if neighbours == 0 || ground.wear >= 0.35 || ground.soil.flood > 0. {
        return 0;
    }
    let space = 3 * (TUFTS - neighbours) / neighbours;
    let growth = 4. * ground.growth() + ground.shade;
    space.min(3).min(growth.round() as usize)
}

fn rosette(
    b: &mut Paint,
    stem: Vec3,
    tuft: &Tuft,
    leaves: usize,
    ground: Ground,
    anchor: impl Fn(P) -> Vec3,
) {
    let root = b.len() as u32;
    let colour = mix(tuft.green, 0x275944, 0.29 + 0.26 * ground.shade);
    swaying(b, stem - Y * ROOT_DEPTH, Y, tint(colour, 0.56), ROOT_FLEX);
    for blade in &tuft.blades[..leaves] {
        // Inside the compiler's minimum 24 cm radius, including the gust
        // in wind.wgsl (up to 27.1 cm times the flex of the vertex).
        let reach = 0.095 + 0.075 * ground.growth() + 0.02 * blade.scale;
        let flex = reach * 0.52;
        let along = v(blade.radial.x, 0., blade.radial.z);
        let side = along.cross(Y);
        let rim = stem + along * reach;
        let tip = anchor(p(rim.x, rim.z)) + Y * reach * (0.32 + 0.22 * blade.scale);
        let ridge = stem.lerp(tip, 0.57) + Y * (reach * 0.29);
        let wing = side * reach * (0.19 + 0.16 * ground.shade);
        let k = b.len() as u32;
        for sign in [-1., 1.] {
            let n = (Y - side * (sign * 0.52)).normalize();
            let c = tint(colour, 1. + 0.14 * sign);
            swaying(b, ridge + wing * sign, n, c, flex * 0.34);
        }
        swaying(b, tip, Y, mix(colour, tuft.tip, 0.44), flex);
        b.indices.extend([root, k, k + 2, root, k + 2, k + 1]);
    }
}

fn gravel(b: &mut Paint, q: P, tuft: &Tuft, anchor: impl Fn(P) -> Vec3) {
    let radius = tuft.blades[0].distance;
    let a = tuft.blades[1].radial * radius;
    let c = p(-a.z, a.x) * 0.67;
    let rim = [q + a, q + c, q - a, q - c].map(|r| anchor(r) - Y * 0.008);
    let top = anchor(q) + Y * (radius * tuft.length * 1.85);
    let colors = [tint(tuft.green, 0.78), tuft.green, tuft.tip];
    for i in 0..4 {
        b.face(&[rim[i], rim[(i + 1) % 4], top], &colors, Y);
    }
}

fn bloom(b: &mut Paint, q: P, tuft: &Tuft, petal: u32, lean: Vec3, anchor: impl Fn(P) -> Vec3) {
    let h = tuft.length * (1.15 + tuft.blades[0].distance);
    let flex = (h * 1.18).min(0.89);
    let head = anchor(q) + (Y + lean * 0.44) * h;
    // Both crossed stem ribbons and petals share the same tip and weight.
    for axis in [X, Z] {
        let width = axis * 0.009;
        let delta = p(width.x, width.z);
        let start = b.len();
        b.face(
            &[
                anchor(q - delta) - Y * ROOT_DEPTH,
                anchor(q + delta) - Y * ROOT_DEPTH,
                head + width,
                head,
            ],
            &[0x4b642d, tuft.green, tuft.green, tuft.green],
            Y,
        );
        b.breeze_from(start, ROOT_FLEX);
        b.breeze_from(start + 2, flex);
        b.normals_from(start, |_| Y + axis * 0.35);
    }
    let r = tuft.blades[1].width + 0.01;
    let start = b.len();
    let a = tuft.blades[0].radial;
    let a = v(a.x, 0., a.z);
    let across = a.cross(Y);
    for dir in [a, across, -a, -across] {
        let tip = head + (dir + Y * (0.34 + 0.35 * dir.x)) * r;
        let shoulder = head.lerp(tip, 0.72);
        let width = dir.cross(Y) * r * 0.48;
        b.face(
            &[head, shoulder - width, tip, shoulder + width],
            &[0xc97526, petal, tint(petal, 1.12), petal],
            Y,
        );
    }
    b.breeze_from(start, flex);
}

#[cfg(test)]
mod tests {
    use super::*;

    fn patch() -> Ground {
        Ground {
            soil: wire::inlet::Soil {
                cover: 1.,
                fertility: 1.,
                moisture: 0.8,
                flood: 0.,
            },
            shade: 0.,
            wear: 0.,
        }
    }

    fn shoot_from_pack() -> Tuft {
        let seed = wire::worlds::id(0);
        let tile = cover::lookup(seed, region::key(wire::haven::site(seed).plain)).unwrap();
        for j in 0..CELLS {
            for i in 0..CELLS {
                let (form, mask) = tile.square(i, j);
                for (k, tuft) in form.iter().enumerate() {
                    if mask & (1 << k) != 0 && !matches!(tuft.detail, Detail::Gravel) {
                        return *tuft;
                    }
                }
            }
        }
        panic!("no living plants in the compiled plain")
    }

    #[test]
    fn traffic_and_retained_water_change_the_same_pigment_and_shoot_but_never_its_feet() {
        let original = shoot_from_pack();
        let ground = patch();
        let mut dry = ground;
        dry.soil.moisture = 0.05;
        let worn = Ground {
            wear: 0.68,
            ..ground
        };
        let before = shoot(original, ground);
        assert_eq!(worn.foliage(), ground.foliage());
        assert_ne!(dry.foliage(), ground.foliage());
        for changed in [dry, worn] {
            let after = shoot(original, changed);
            assert_ne!(ground.pigment(0x889446), changed.pigment(0x889446));
            assert!(after.length < before.length && before.length <= original.length);
            assert_eq!(before.origin, after.origin);
            assert_eq!(before.lean, after.lean);
            for (lhs, rhs) in before.blades.iter().zip(after.blades) {
                assert_eq!(lhs.feet(before.origin), rhs.feet(after.origin));
            }
        }
        let mut flood = ground;
        flood.soil.flood = 0.1;
        assert_eq!(basal_leaves(1, flood), 0);
        assert_eq!(basal_leaves(1, worn), 0);
        assert_eq!(basal_leaves(1, ground), 3);
        assert_eq!(basal_leaves(atlas::ROOTS, ground), 0);
    }

    #[test]
    fn sparse_rosettes_stay_inside_the_dry_sweep_and_the_dense_triangle_budget() {
        let mut ground = patch();
        ground.soil.moisture = 1.;
        let mut tuft = shoot_from_pack();
        for blade in &mut tuft.blades {
            blade.scale = 1.45; // maximum accepted by the stamp reader
        }
        let anchor = |q: P| v(q.x, 0.36 * q.x - 0.17 * q.z, q.z);
        let mut mesh = Paint::default();
        let stem = anchor(p(-2.6, 4.1));
        rosette(&mut mesh, stem, &tuft, 3, ground, anchor);
        assert_eq!(mesh.indices.len(), 3 * 2 * 3);
        assert_eq!(mesh.colors[0][3], 1. - ROOT_FLEX);
        for (i, (&[x, y, z], color)) in mesh.points.iter().zip(&mesh.colors).enumerate() {
            let reach = (x - stem.x).hypot(-z - stem.z);
            let flex = 1. - color[3];
            assert!(reach + 0.271 * flex <= 0.24);
            let above = y - anchor(p(x, -z)).y;
            if i == 0 {
                assert!((above + ROOT_DEPTH).abs() < 1e-5);
            } else {
                assert!((0. ..0.16).contains(&above));
                assert!(flex > ROOT_FLEX && flex < 0.11);
            }
        }
        for mask in 0..=atlas::ROOTS {
            let roots = mask.count_ones() as usize;
            let triangles = roots * (6 + 2 * basal_leaves(mask, ground));
            // A compiled tile admits at most 96 blossoms, 12 triangles each.
            assert!(triangles * CELLS * CELLS + 96 * 12 <= 15_000);
        }
    }

    #[test]
    fn the_river_and_mill_own_their_bank_on_every_installed_island() {
        for &seed in wire::worlds::installed() {
            let site = wire::inlet::site(seed);
            for q in [site.wheel, site.bridge] {
                let base = p((q.x / STEP).floor(), (q.z / STEP).floor()) * STEP;
                assert!(!dry_cell(seed, base), "unreserved river at {seed} {q:?}");
            }
        }
    }
}
