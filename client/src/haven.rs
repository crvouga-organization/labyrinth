//! Fit two authored plant patterns to the same ground triangles as Rapier.
//! Rooted, crossed fans follow GPU Gems ch. 7, "Rendering Countless Blades
//! of Waving Grass". The existing vertex wind carries both stems and ripples.
use super::paint::*;
use bevy::prelude::Vec3;
use wire::{Layout, haven, p, region};

pub(super) fn build(m: &Layout) -> Paint {
    let mut b = Paint::default();
    pond(&mut b, m.seed);
    crops(&mut b, m.seed);
    sheaf(&mut b, m.seed, false);
    b
}

/// Absolute coordinates. Hide only this mesh when the sheaves are taken.
pub(super) fn harvest(m: &Layout) -> Paint {
    let mut b = Paint::default();
    sheaf(&mut b, m.seed, true);
    b
}

// Two arching leaves and a bending culm. Place the first vertex on a fold,
// so Paint's triangle fan hinges across the blade and not down its length.
fn fan(b: &mut Paint, root: Vec3, axis: Vec3, height: f32, green: u32, straw: u32) {
    let side = axis.cross(Y);
    let reach = height.min(1.);
    let first = b.len();
    for (dir, rise, ink) in [(axis, 0.43, green), (-axis, 0.66, straw)] {
        let crest = root + dir * (0.19 * reach) + Y * (height * rise);
        let width = (dir.cross(Y) - Y * 0.46) * (0.047 * reach);
        let tip = crest + (dir * 0.26 + X * 0.035 - Y * 0.074) * reach;
        let start = b.len();
        b.face(
            &[crest - width, root, crest + width, tip],
            &[green, 0x35472b, ink, tint(ink, 1.18)],
            Y,
        );
        b.breeze_from(start, 0.27 * reach);
        b.breeze_from(start + 1, 0.002);
        b.breeze_from(start + 2, 0.27 * reach);
        b.breeze_from(start + 3, 0.48 * reach);
    }
    b.normals_from(first, |_| Y + side * 0.28);
    let knee = root + (Y * 0.44 - axis * 0.048 + side * 0.018) * height;
    let neck = root + (Y * 0.79 + side * 0.085) * height;
    let wide = axis * 0.027;
    let fine = axis * 0.013;
    let stem = b.len();
    b.face(
        &[
            knee - wide,
            root - wide,
            root + wide,
            knee + wide,
            neck + fine,
            neck - fine,
        ],
        &[green, 0x47491f, 0x636b26, green, straw, green],
        Y,
    );
    b.breeze_from(stem, 0.19 * reach);
    b.breeze_from(stem + 1, 0.002);
    b.breeze_from(stem + 3, 0.19 * reach);
    b.breeze_from(stem + 4, 0.49 * reach);
    // The grain narrows towards an awn. Bury its base in the stalk and
    // bend both at the same rate so the seed head cannot drift free in wind.
    let base = neck - Y * 0.026;
    let belly = neck + (Y * 0.069 + side * 0.025) * height;
    let crown = neck + (Y * 0.151 + side * 0.079) * height;
    let tip = neck + (Y * 0.24 + side * 0.15) * height;
    let broad = axis * 0.039;
    let narrow = axis * 0.022;
    let head = b.len();
    b.face(
        &[
            base,
            belly - broad,
            crown - narrow,
            tip,
            crown + narrow,
            belly + broad,
        ],
        &[
            green,
            straw,
            straw,
            tint(straw, 1.42),
            tint(straw, 1.23),
            tint(straw, 0.91),
        ],
        Y,
    );
    b.breeze_from(head, 0.49 * reach);
    b.breeze_from(head + 1, 0.56 * reach);
    b.breeze_from(head + 2, 0.66 * reach);
    b.breeze_from(head + 3, 0.78 * reach);
    b.breeze_from(head + 4, 0.66 * reach);
    b.breeze_from(head + 5, 0.56 * reach);
    let wing = side * 0.028;
    let cross = b.len();
    b.face(
        &[base, belly - wing, tip, belly + wing],
        &[green, straw, tint(straw, 1.32), tint(straw, 0.87)],
        Y,
    );
    b.breeze_from(cross, 0.49 * reach);
    b.breeze_from(cross + 1, 0.56 * reach);
    b.breeze_from(cross + 2, 0.78 * reach);
    b.breeze_from(cross + 3, 0.56 * reach);
    b.normals_from(stem, |_| Y + axis * 0.52);
}

// Row offsets in metres, individual height, lean across the furrow. Fallow
// breaks separate the two outer brassica beds from the grain on the lane.
const DRILL: [(f32, f32, f32); 9] = [
    (0.00, 1.01, 0.35),
    (-0.14, 0.82, -0.70),
    (0.03, 0.86, 0.9),
    (0.12, 1.08, -0.48),
    (0.08, 1.14, 0.61),
    (-0.12, 0.96, -0.37),
    (-0.06, 0.79, 1.13),
    (0.05, 0.91, 0.14),
    (0.02, 1.07, -0.96),
];

// The miller arrives along the centre lane from +Z, stops at farm and
// turns away from the village. Only the close handful shrinks when cut.
fn sheaf(b: &mut Paint, seed: u64, standing: bool) {
    let farm = haven::site(seed).farm;
    let sign = farm.x.signum();
    for (row, x) in [0.49, 0.61].into_iter().enumerate() {
        for (i, &(offset, tall, lean)) in DRILL.iter().enumerate() {
            let z = (i as f32 - 4.) * 0.088 + row as f32 * 0.041;
            let q = farm + p(sign * (x + offset * 0.26), z);
            let root = v(q.x, region::height(seed, q.x, q.z) - 0.045, q.z);
            let axis = v(lean * 0.31, 0., sign).normalize();
            if standing {
                fan(b, root, axis, 1.06 + tall * 0.24, 0x9b802c, 0xffbf46);
            } else {
                for dir in [axis, axis.cross(Y)] {
                    b.face(
                        &[
                            root - dir * 0.025,
                            root + dir * 0.025,
                            root + Y * (0.18 * tall),
                        ],
                        &[0x74532b, 0xad813a, 0xe9bb62],
                        Y,
                    );
                }
            }
        }
    }
}

fn crops(b: &mut Paint, seed: u64) {
    let site = haven::site(seed);
    let half = haven::FIELD_HALF;
    // Inner drill continues along the open cartway to the cut sheaf.
    // Its outer end spills back into the longer furrows on either side.
    for j in -28i32..=28 {
        let (jitter, high, lean) = DRILL[j.rem_euclid(DRILL.len() as i32) as usize];
        let z = j as f32 * 0.63;
        for side in [1., -1.] {
            if j == 0 && side == 1. {
                continue;
            }
            let x = side * site.farm.x.signum() * (0.78 + jitter + 0.04 * z.abs());
            let q = site.farm + p(x, z);
            let root = v(q.x, region::height(seed, q.x, q.z) - 0.045, q.z);
            fan(
                b,
                root,
                v(lean, 0., 1.).normalize(),
                high * 1.08,
                0x948439,
                0xe7ba52,
            );
        }
    }
    for sign in [-1., 1.] {
        for row in 0..24 {
            let dx = 2.1 + row as f32 * (half.x - 3.) / 23.;
            if row == 13 {
                continue;
            }
            let greens = row > 13 && sign < 0.;
            for mark in 0..44 {
                let (jitter, high, angle) = DRILL[(mark + row * 4) % DRILL.len()];
                let x = sign * (dx + jitter);
                let z = (mark as f32 - 21.5) * (half.z - 0.8) / 21.5 + angle * 0.19;
                let q = site.farm + p(x, z);
                if !site.field(q) {
                    continue;
                }
                let root = v(q.x, region::height(seed, q.x, q.z) - 0.055, q.z);
                let axis = v(angle, 0., 1.).normalize();
                if greens {
                    for dir in [axis, -axis, axis.cross(Y), Y.cross(axis)] {
                        let shoulder = root + (dir * 0.42 + Y * 0.33) * high;
                        let wing = dir.cross(Y) * 0.23;
                        let start = b.len();
                        b.face(
                            &[
                                root,
                                shoulder - wing,
                                shoulder + dir * 0.22,
                                shoulder + wing,
                            ],
                            &[0x1b4739, 0x478447, 0xb6c757, 0x72ab53],
                            Y,
                        );
                        b.breeze_from(start, 0.002);
                        b.breeze_from(start + 1, 0.30);
                    }
                } else if row > 13 {
                    fan(b, root, axis, high * 0.80, 0x757536, 0xcd6535);
                } else {
                    fan(b, root, axis, high, 0x998a30, 0xffc950);
                }
            }
        }
    }
}

// The waterline is the intersection of the level surface and the terrain.
// Reuse the two-metre sampling grid and its diagonal. The same bank points
// anchor the rushes and tint the shallows, even when the shore is irregular.
fn pond(b: &mut Paint, seed: u64) {
    let site = haven::site(seed);
    const SIDE: usize = 35;
    let step = region::STEP;
    let origin = p(
        (site.pond.x / step).round() - 17.,
        (site.pond.z / step).round() - 17.,
    ) * step;
    let water = site.water_y;
    let row = |j: usize| -> [(Vec3, f32, u32); SIDE] {
        std::array::from_fn(|i| {
            let q = origin + p(i as f32, j as f32) * step;
            let depth = water - region::sample(seed, q.x, q.z);
            let ink = if depth < 0.04 {
                0xb3c984
            } else if depth < 0.24 {
                0x54aca1
            } else if depth < 0.60 {
                0x328c92
            } else {
                0x255d76
            };
            (v(q.x, water, q.z), depth, ink)
        })
    };
    let mut south = row(0);
    for j in 1..SIDE {
        let north = row(j);
        for i in 1..SIDE {
            let panel = [south[i - 1], south[i], north[i], north[i - 1]];
            let (a, depth, _) = panel[0];
            let q = p(a.x, a.z) - site.pond;
            if q.dot(q) > (site.radius * 1.30).powi(2) {
                continue;
            }
            if panel.iter().any(|p| p.1 > 0.) {
                b.face(&panel.map(|p| p.0), &panel.map(|p| p.2), Y);
            }
            let shelter = (q.x * 0.28 + q.z * 0.19).sin() + (q.z * 0.31 - q.x * 0.15).cos();
            if (-0.28..0.15).contains(&depth) && shelter > -0.24 {
                let wet = site.wet(p(a.x, a.z));
                for &(k, h, lean) in &DRILL[..4] {
                    let axis = v(lean, 0., 1.).normalize();
                    let mut root = a + axis * (k * 2.8);
                    let ground = region::height(seed, root.x, root.z);
                    if !(-0.28..0.15).contains(&(water - ground)) {
                        continue;
                    }
                    root.y = ground - 0.075;
                    fan(b, root, axis, (0.9 + wet * 0.58) * h, 0x427653, 0x985032);
                }
            }
            // Feather a family of long, broken sky reflections across the
            // prevailing wind. Their tips dip below the surface in a gust.
            if depth > 0.1 && shelter > 0.3 {
                let (shift, size, angle) = DRILL[(i * 2 + j * 5 + i * j) % DRILL.len()];
                let at = a + v(shift * 4., 0.012, angle * 0.81);
                let span = v(0.46, 0., 0.11) * (size + shift * 3.);
                let first = b.len();
                b.face(
                    &[at - span, at - X * 0.072, at + span * 0.65, at + X * 0.038],
                    &[0x30838b, 0x56a3a7, 0x86c3c1, 0x30727c],
                    Y,
                );
                b.breeze_from(first, 0.46);
            }
        }
        south = north;
    }
}

#[test]
fn harvest_faces_outward_and_leaves_the_approach_clear() {
    use bevy::prelude::Mesh;
    let mut sides = [false; 2];
    for &seed in wire::worlds::installed() {
        let m = Layout {
            seed,
            ..Layout::default()
        };
        let farm = haven::site(seed).farm;
        sides[usize::from(farm.x > 0.)] = true;
        let patch = harvest(&m).mesh();
        let points = patch
            .attribute(Mesh::ATTRIBUTE_POSITION)
            .unwrap()
            .as_float3()
            .unwrap();
        let mut reachable = false;
        for &[x, y, neg_z] in points {
            let dx = (x - farm.x) * farm.x.signum();
            let dz = -neg_z - farm.z;
            assert!(dx > 0.11 && dx < 0.86 && dz.abs() < 0.90);
            let h = y - region::height(seed, x, -neg_z);
            if h < 0.04 {
                assert!(dx > 0.4 && dx < 0.70);
            }
            reachable |= (0.24..0.48).contains(&dx) && dz.abs() < 0.25 && h > 1.12;
        }
        assert!(reachable && points.len() < 500);
    }
    assert_eq!(sides, [true; 2]);
    let m = Layout {
        seed: wire::worlds::id(0),
        ..Layout::default()
    };
    assert!((39_000..70_000).contains(&build(&m).len()));
}
