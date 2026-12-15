//! Decode the selected tufts. Indexing, eligibility and natural forms are
//! offline. Contact follows the same triangle as the walker at each root.
use super::{
    atlas::{Detail, EXPOSED, TUFTS, Tuft},
    cover, *,
};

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
                let lean = v(tuft.lean.x, 0., tuft.lean.z);
                let shade = tint(tuft.green, 0.65);
                for (i, blade) in tuft.blades[..if close { 4 } else { 2 }].iter().enumerate() {
                    let [left, right] = blade.feet(q).map(|q| anchor(q) - Y * ROOT_DEPTH);
                    let base = (left + right) * 0.5;
                    let h = tuft.length * blade.scale;
                    let radial = v(blade.radial.x, 0., blade.radial.z);
                    let bend = lean + radial * if i == 2 { 1.3 } else { 0.48 };
                    let top = base + (Y + bend) * h;
                    let top = top.with_y(top.y.max(anchor(p(top.x, top.z)).y + h * 0.29));
                    let flex = (h * 1.47).min(1.);
                    // Each strip shares its normal and both knee vertices.
                    // Winding depends only on the horizontal reach, so
                    // projecting its root to a slope cannot flip the face.
                    let start = b.len() as u32;
                    let normal = (Y + radial * 0.42).normalize();
                    let mut point = |q, colour, weight: f32| {
                        b.point(q, normal, colour);
                        b.colors.last_mut().unwrap()[3] = 1. - weight;
                    };
                    point(left, shade, ROOT_FLEX);
                    point(right, tint(tuft.green, 0.79), ROOT_FLEX);
                    let triangle = |a: u32, b: u32, c: u32| {
                        if radial.dot(bend) < 0. {
                            [start + a, start + b, start + c]
                        } else {
                            [start + a, start + c, start + b]
                        }
                    };
                    if i == 3 {
                        let knee = base + (Y * 0.58 + bend * 0.21) * h;
                        let half = radial.cross(Y) * (blade.width * 0.64);
                        point(knee + half, tuft.green, flex * 0.28);
                        point(knee - half, tuft.green, flex * 0.28);
                        point(top, tuft.tip, flex);
                        b.indices.extend(triangle(0, 1, 2));
                        b.indices.extend(triangle(0, 2, 3));
                        b.indices.extend(triangle(3, 2, 4));
                    } else {
                        point(top, tuft.tip, flex);
                        b.indices.extend(triangle(0, 1, 2));
                    }
                }
                if let Detail::Blossom(petal) = tuft.detail {
                    bloom(b, q, tuft, petal, lean, anchor);
                }
            }
        }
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
