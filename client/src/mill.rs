//! Saffron Mill. An elevated leat, a covered headrace and a copper-shod overshot wheel.
//! All sculpture is in metres in the district's +Z coordinates until upload.
use super::paint::*;
use bevy::prelude::*;
use std::f32::consts::{PI, TAU};
use wire::{Layout, stream};

pub(super) const AXLE: Vec3 = v(-5.6, 5.03, 44.5);
pub(super) const PLACEMENT: Vec3 = v(0., -2.8, wire::WHEEL.z - AXLE.z);
const PITCH: f32 = TAU / 18.;
pub(super) const SPEED: f32 = 0.26;
const SHADE: u32 = 0x233b41;
const OXIDE: u32 = 0x256462;
const BRASS: u32 = 0xd98535;
const WATER: u32 = 0x489ea7;
const MINT: u32 = 0x81dbcb;
const FOAM: u32 = 0xdaf5dd;

pub(super) fn build(m: &Layout) -> Paint {
    let mut b = Paint::default();
    let mut d = Dice(stream(m.seed, 947));
    millhouse(&mut b, &mut d);
    water(&mut b, &mut d);
    b.translate(PLACEMENT);
    aqueduct(&mut b, &mut d);
    // Inlay the broken sun flush with the paving. Its spokes surround the plinth,
    // leaving the sightline from the gate to the real, removable seal open.
    let q = v(m.prize.x, 2.823, m.prize.z);
    for i in 0..12 {
        let a = i as f32 * TAU / 12.;
        let u = X * a.cos() + Z * a.sin();
        let w = u.cross(Y) * 0.085;
        b.band(q, X, -Z, 0.53, 0.73, a + 0.016, a + 0.5, OXIDE);
        b.band(q, X, -Z, 0.76, 0.8, a + 0.016, a + 0.5, BRASS);
        b.face(
            &[
                q + u * 0.83,
                q + u * 0.91 + w,
                q + u * if i % 2 == 0 { 1.35 } else { 1.12 },
                q + u * 0.91 - w,
            ],
            &[COPPER, BRASS, GOLD, BRASS],
            Y,
        );
    }
    b
}

// The middle span frames a quiet, blue-green gap behind the sun seal.
fn aqueduct(b: &mut Paint, d: &mut Dice) {
    const SPAN: f32 = 8.9;
    let q = v(0., 4.16, 56.45);
    for j in -2..=2 {
        let center = q + X * j as f32 * SPAN;
        for i in 0..23 {
            let edge = |n: i32| {
                let a = PI * (n as f32 / 23.);
                X * a.cos() + Y * a.sin()
            };
            let (u, w) = (edge(i), edge(i + 1));
            let top = |dir: Vec3| center + v(dir.x * 4.45, 4.64, 0.);
            let (a, e) = (center + u * 3.7, center + w * 3.7);
            let (s, t) = (center + u * 4.45, center + w * 4.45);
            b.face(
                &[s, t, top(w), top(u)],
                &[0xa36c44, 0xca8957, 0xe5ad68, 0xcb8e54],
                -Z,
            );
            b.face(
                &[a, e, e + Z * 1.23, a + Z * 1.23],
                &[SHADE, BLUE, OXIDE, SHADE],
                -(u + w),
            );
            let c = if i == 11 {
                BRASS
            } else {
                d.pick(&[0xf2c680, 0xe2af76, 0xd69962])
            };
            b.face(&[a, e, t, s], &[tint(c, 0.79), c, c, c], -Z);
            b.beam(a - Z * 0.07, s - Z * 0.07, 0.035, 0x945937);
        }
        b.band(center - Z * 0.12, X, Y, 3.64, 3.84, 0., PI, OXIDE);
        b.band(center - Z * 0.14, X, Y, 3.8, 3.85, 0., PI, GOLD);
        let spring = center + X * (SPAN * 0.5);
        b.block(spring + v(0., -2.7, 0.61), v(1.53, 5.4, 1.23), 0xb58250);
        for (y, h, w, c) in [
            (0., 0.33, 2.16, SHADE),
            (0.21, 0.17, 1.91, GOLD),
            (0.52, 0.5, 1.6, BRASS),
        ] {
            b.block(spring + v(0., y, 0.37), v(w, h, 2.), c);
        }
    }
    for (y, h, w, c) in [
        (4.65, 0.22, 1.48, SHADE),
        (4.79, 0.09, 1.56, BRASS),
        (5.1, 0.56, 1.28, JADE),
        (5.43, 0.17, 1.49, OXIDE),
    ] {
        b.block(q + v(0., y, 0.56), v(5. * SPAN, h, w), c);
    }
    // Downspouts and damp foliage break the roof line at the springings.
    for x in [-13.35, -4.45, 4.45, 13.35] {
        let post = q + v(x, 0.48, -0.32);
        b.spar(post, post + Y * 4.98, 0.19, 0.15, JADE, 10);
        for h in [0.48, 1.22, 3.54, 4.4] {
            b.spar(post + Y * h, post + Y * (h + 0.15), 0.225, 0.23, BRASS, 10);
        }
        for _ in 0..19 {
            let base = post
                + v(
                    d.between(-1.7, 1.6),
                    d.between(4.8, 5.45),
                    d.between(-0.32, 0.55),
                );
            let c = d.pick(&[0x678141, 0x7c953e, 0x91a649, 0x456f54]);
            b.oval(base, v(0.62, 0.38, 0.58) * d.between(0.58, 1.45), c, 6);
            for i in 0..d.between(3., 20.) as i32 {
                let s = i as f32 * 0.29;
                let p = base + v(0.12 * s.sin(), -s * 0.54, -0.46);
                let w = X * (0.23 - s * 0.024);
                b.face(
                    &[p + Y * 0.17, p - w, p - Y * 0.3 - Z * 0.05, p + w],
                    &[0x304b40, c, tint(c, 1.19), c],
                    -Z,
                );
            }
        }
    }
    // Blue spruce on the slope across the spillway, under the masonry.
    for j in -28..29 {
        let x = j as f32 * 0.47;
        let h = 3.8 + (x * 0.56).sin() * 0.58 + d.between(0.7, 1.84);
        let foot = v(x, 0., d.between(56.1, 58.9));
        let c = d.pick(&[0x224748, 0x325856, 0x3f6a60, 0x2d5152]);
        b.spar(foot + Y * 2., foot + Y * h, 0.94, 0.026, c, 6);
    }
}

fn millhouse(b: &mut Paint, d: &mut Dice) {
    // The mill's gable faces the arch. A timber bearing frame transfers the
    // load to the wall. Keep the cladding behind the paddles.
    let q = AXLE + Z * 0.49;
    b.block(q, v(3.85, 4.25, 0.12), SHADE);
    for i in -8..=8 {
        let c = d.pick(&[0x523630, 0x58372a, 0x643d2e, 0x603629]);
        b.block(q + v(i as f32 * 0.221, 0., -0.061), v(0.211, 4.19, 0.02), c);
    }
    for x in [-1., 1.] {
        let foot = q + v(x * 2.01, -2.23, -0.08);
        b.beam(foot, foot + Y * 5.18, 0.19, DARK);
        b.beam(foot + Y * 3.98, foot + Y * 4.88 - X * x * 0.86, 0.15, WOOD);
        for h in [0.44, 4.1, 4.79] {
            b.block(foot + Y * h, v(0.23, 0.14, 0.24), BRASS);
        }
    }
    b.block(q + v(0., 2.57, -0.13), v(4.19, 0.41, 0.31), WOOD);
    // Vent with a flared, folded copper hood. The lantern of the mill can be
    // seen above the eaves from either side of the sluice.
    let vent = v(-5.1, 8.05, 47.35);
    b.profile(
        vent,
        &[
            (0., 0.81, 0xdeae70),
            (1.94, 0.78, BLUE),
            (2., 0.91, BRASS),
            (2.11, 0.89, SHADE),
            (2.91, 0.75, WOOD),
            (3., 1.13, OXIDE),
            (3.16, 1.21, JADE),
            (3.57, 0.52, OXIDE),
            (4.23, 0.12, BRASS),
            (4.52, 0.055, GOLD),
        ],
        8,
    );
    for i in 0..8 {
        let t = i as f32 * TAU / 8.;
        let u = X * t.cos() + Z * t.sin();
        b.beam(
            vent + u * 0.87 + Y * 2.09,
            vent + u * 0.78 + Y * 2.96,
            0.13,
            COPPER,
        );
        b.beam(
            vent + u * 1.22 + Y * 3.16,
            vent + u * 0.53 + Y * 3.57,
            0.05,
            GOLD,
        );
    }
    b.oval(vent + Y * 4.5, Vec3::splat(0.14), GOLD, 7);
    // The grain store door is closed. Stay inside the player's clearance.
    let door = v(-3.47, 2.8, 48.5);
    b.block(door + Y * 1.14, v(0.12, 2.28, 1.34), DARK);
    for i in -3..=3 {
        b.block(
            door + v(0.076, 1.09, i as f32 * 0.16),
            v(0.055, 2.12, 0.153),
            if i % 2 == 0 { JADE } else { OXIDE },
        );
    }
    for y in [0.41, 1.79] {
        b.block(door + v(0.111, y, 0.), v(0.05, 0.097, 1.16), BLUE);
    }
    let lintel = door + v(0.085, 2.18, 0.);
    b.band(lintel, -Z, Y, 0., 0.65, 0., PI, BLUE);
    b.band(lintel + X * 0.005, -Z, Y, 0.59, 0.72, 0., PI, WOOD);
    b.band(lintel + X * 0.009, -Z, Y, 0.55, 0.59, 0., PI, BRASS);
    for j in 1..8 {
        let a = j as f32 * PI / 8.;
        let radial = Y * a.sin() + Z * a.cos();
        b.beam(lintel + radial * 0.13, lintel + radial * 0.565, 0.033, GOLD);
    }
    b.block(lintel, v(0.14, 0.11, 1.52), WOOD);
    b.oval(
        door + v(0.143, 1.12, -0.36),
        v(0.036, 0.074, 0.074),
        BRASS,
        7,
    );
    // A painted grain merchant's sign faces the gate. Its ear of wheat is
    // legible in silhouette against a dark, glazed field.
    let sign = v(-2.82, 5.82, 46.08);
    b.beam(
        sign + v(-0.81, 0.69, 0.),
        sign + v(0.61, 0.69, 0.),
        0.11,
        WOOD,
    );
    b.beam(
        sign + v(-0.8, 1.28, 0.),
        sign + v(0.33, 0.7, 0.),
        0.074,
        DARK,
    );
    for x in [-0.27, 0.27] {
        b.spar(
            sign + v(x, 0.28, 0.),
            sign + v(x, 0.69, 0.),
            0.021,
            0.021,
            BRASS,
            6,
        );
    }
    b.spar(sign - Z * 0.065, sign + Z * 0.065, 0.48, 0.48, BLUE, 18);
    for s in [-1., 1.] {
        let a = sign + Z * s * 0.07;
        b.band(a, X, Y, 0.4, 0.45, 0., TAU, BRASS);
        b.beam(a - Y * 0.32, a + Y * 0.26, 0.022, GOLD);
        for j in 0..3 {
            for k in [-1., 1.] {
                let p = a + Y * (j as f32 * 0.117 - 0.19) + Z * s * 0.008;
                b.face(
                    &[
                        p,
                        p + v(k * 0.05, 0.118, 0.),
                        p + v(k * 0.197, 0.16, 0.),
                        p + v(k * 0.134, 0.044, 0.),
                    ],
                    &[BRASS, CREAM, GOLD, GOLD],
                    Z * s,
                );
            }
        }
        b.face(
            &[
                a + Y * 0.17,
                a + v(-0.06, 0.25, 0.),
                a + Y * 0.35,
                a + v(0.06, 0.25, 0.),
            ],
            &[GOLD],
            Z * s,
        );
    }
}

// A short, full sheet from the wooden lip, then overflow from the descending
// buckets. The highlights follow exactly the same curves as the painted falls.
fn fall(upper: bool, t: f32) -> Vec3 {
    if upper {
        v(-6.66 - 0.19 * t, 7.59 - 1.28 * t * t, 44.67 - 0.36 * t)
    } else {
        v(
            -7.08 - 0.15 * t,
            6.12 - 0.59 * t - 2.40 * t * t,
            44.18 - 0.53 * t,
        )
    }
}

fn water(b: &mut Paint, d: &mut Dice) {
    let lip = fall(true, 0.);
    b.block(lip + v(0., -0.17, 0.41), v(0.98, 0.28, 0.82), OXIDE);
    for s in [-1., 1.] {
        b.block(lip + v(0.45 * s, 0.04, 0.4), v(0.14, 0.53, 0.83), WOOD);
        b.block(lip + v(0.45 * s, 0.29, 0.4), v(0.16, 0.076, 0.89), BRASS);
    }
    b.block(lip + v(0., -0.04, 0.37), v(0.79, 0.076, 0.76), MINT);
    for upper in [true, false] {
        for i in -5..=5 {
            if !upper && (i == -3 || i == 2) {
                continue;
            }
            let x = i as f32 * 0.064;
            let c = d.pick(&[WATER, 0x358287, 0x5cbeb1, MINT]);
            let point = |t: f32, side: f32| {
                let edge = x + side * 0.032;
                let offset = 0.027 * (t * 3. + edge * 14.).sin();
                // Turn the overflow along the blade. Seen from the latch,
                // a curtain facing straight down the lane becomes a thread.
                let across = if upper {
                    X * (1. - 0.37 * t)
                } else {
                    X * 0.39 + Z * (0.82 + t * 0.24)
                };
                fall(upper, t) + across * edge + v(offset, 0., -offset)
            };
            for k in 0..10 {
                let a = k as f32 * 0.1;
                let t = a + 0.1;
                let color = |a: f32| if a < 0.12 || a > 0.91 { FOAM } else { c };
                b.face(
                    &[point(a, -1.), point(a, 1.), point(t, 1.), point(t, -1.)],
                    &[color(a), color(a), color(t), color(t)],
                    if upper { -Z } else { X - Z },
                );
            }
        }
    }
    // Capture the spill in the existing stone trough. Lift its water to the
    // paddles so each one enters the stream before rising up the other side.
    let pool = v(-5.65, 3.149, 43.91);
    b.block(pool - Y * 0.084, v(3.66, 0.166, 1.89), 0x22606b);
    for s in [-1., 1.] {
        b.block(pool + v(s * 1.83, -0.13, 0.), v(0.15, 0.47, 2.14), SHADE);
        b.block(pool + v(0., -0.13, s), v(3.81, 0.47, 0.16), 0x644943);
        b.block(pool + v(0., 0.09, s), v(3.87, 0.092, 0.18), JADE);
        for i in -3..4 {
            b.block(
                pool + v(i as f32 * 0.56, -0.13, s),
                v(0.085, 0.5, 0.21),
                BRASS,
            );
        }
    }
    let near = pool + v(1.92, -0.13, 0.);
    b.block(near + Y * 0.21, v(0.16, 0.11, 2.17), JADE);
    for i in -2..=2 {
        let foot = near + Z * (i as f32 * 0.44);
        b.block(foot, v(0.098, 0.47, 0.088), BRASS);
        b.spar(foot, foot + X * 0.08, 0.042, 0.038, GOLD, 6);
    }
    // Yellow flag irises crowd the damp masonry at the downstream corner.
    for i in 0..4 {
        let foot = v(-7.57 + i as f32 * 0.21, 2.8, 42.69);
        for j in 0..13 {
            let a = j as f32 * 2.4;
            let dir = X * a.cos() + Z * a.sin();
            let blade = dir.cross(Y) * 0.052;
            let tip = foot + Y * d.between(0.32, 0.83) + dir * d.between(0.14, 0.39);
            b.face(
                &[foot - blade, tip, foot + blade],
                &[0x224d47, 0x8ca443, 0x437352],
                dir,
            );
        }
        let top = foot + Y * d.between(0.67, 0.99);
        b.beam(foot, top, 0.018, LEAF);
        for j in 0..6 {
            let a = j as f32 * TAU / 6.;
            let petal = X * a.cos() + Z * a.sin();
            let w = petal.cross(Y) * 0.042;
            let tip = top + petal * 0.109 + Y * if j % 2 == 0 { 0.114 } else { -0.041 };
            let mid = top + petal * 0.076 + Y * 0.06;
            b.face(
                &[top, mid + w, tip, mid - w],
                &[BRASS, GOLD, CREAM, GOLD],
                Y,
            );
        }
    }
    for _ in 0..74 {
        let p = pool + v(d.between(-1.57, 1.57), 0.012, d.between(-0.86, 0.86));
        let w = X * d.between(0.06, 0.23);
        let c = d.pick(&[OXIDE, WATER, WATER, MINT]);
        b.face(
            &[p - w, p - Z * 0.021, p + w, p + Z * 0.027],
            &[WATER, c, MINT, c],
            Y,
        );
    }
    for _ in 0..31 {
        let p = fall(false, 1.) + v(d.between(-0.14, 0.66), 0., d.between(-0.32, 0.53));
        let c = d.pick(&[FOAM, MINT, 0x78caca]);
        b.oval(p, v(0.23, 0.13, 0.16) * d.between(0.25, 1.16), c, 6);
    }
}

#[derive(Component)]
pub(super) enum Race {
    Drip { upper: bool, offset: f32 },
    Splash(f32),
}

// Append the bucket hardware to the existing paddle mesh, sharing its exact pivot.
pub(super) fn rim(b: &mut Paint) {
    let hub = -Z * 0.49;
    b.spar(hub, hub - Z * 0.085, 0.33, 0.25, BRASS, 16);
    b.spar(hub - Z * 0.085, hub - Z * 0.129, 0.17, 0.15, SHADE, 12);
    b.band(-Z * 0.34, X, Y, 1.53, 1.67, 0., TAU, OXIDE);
    b.band(-Z * 0.344, X, Y, 1.545, 1.583, 0., TAU, GOLD);
    for i in 0..18 {
        let a = i as f32 * PITCH;
        let u = X * a.cos() + Y * a.sin();
        let w = u.cross(Z);
        // Canted bucket bottoms connect adjacent radial paddles. Iron hoops
        // catch the light in the otherwise cool shadow of the mill roof.
        let end = X * (a + PITCH).cos() + Y * (a + PITCH).sin();
        b.slab(
            (u + end) * 0.804,
            (u - end) * 1.63,
            Z * 0.66,
            (u + end) * 0.028,
            0x50342d,
        );
        b.slab(u * 1.9, w * 0.09, u * 0.053, Z * 0.82, BRASS);
        b.spar(
            u * 1.63 - Z * 0.34,
            u * 1.63 - Z * 0.41,
            0.069,
            0.057,
            GOLD,
            6,
        );
        if i % 2 == 0 {
            b.slab(u * 1.13 - Z * 0.093, u * 0.67, w * 0.067, Z * 0.031, COPPER);
        }
    }
}

pub(super) fn moving() -> Vec<(Paint, Race)> {
    let mut parts = Vec::with_capacity(12);
    let mut d = Dice(2849);
    for i in 0..4 {
        let offset = i as f32 * 0.25;
        for upper in [true, false] {
            let mut b = Paint::default();
            for _ in 0..6 {
                let q = v(
                    d.between(-0.125, 0.125),
                    d.between(-0.07, 0.07),
                    d.between(-0.074, -0.045),
                );
                b.oval(
                    q,
                    v(0.013, d.between(0.02, 0.094), 0.016),
                    d.pick(&[MINT, FOAM]),
                    5,
                );
            }
            parts.push((b, Race::Drip { upper, offset }));
        }
        let mut b = Paint::default();
        for _ in 0..10 {
            let q = v(
                d.between(-0.21, 0.24),
                d.between(-0.08, 0.08),
                d.between(-0.23, 0.23),
            );
            b.oval(
                q,
                v(0.029, 0.043, 0.029) * d.between(0.53, 1.3),
                d.pick(&[FOAM, MINT]),
                5,
            );
        }
        parts.push((b, Race::Splash(offset)));
    }
    parts
}

pub(super) fn animate(game: Res<super::Game>, mut parts: Query<(&Race, &mut Transform)>) {
    let seconds = game.view.tick as f32 / wire::HZ as f32;
    let angle = seconds * SPEED;
    for (kind, mut tr) in &mut parts {
        let q = match *kind {
            Race::Drip { upper, offset } => {
                let t = (seconds / if upper { 0.51 } else { 0.72 } + offset).fract();
                tr.scale = Vec3::splat((PI * t).sin().max(0.001).sqrt());
                fall(upper, t)
            }
            Race::Splash(offset) => {
                let t = (angle / PITCH * 2. + offset).fract();
                tr.scale = Vec3::splat((PI * t).sin().max(0.001).sqrt());
                fall(false, 1.)
                    + v(
                        0.12 + t * 0.47,
                        2.2 * t * (1. - t),
                        offset * 0.59 - t * 0.38,
                    )
            }
        };
        let mut q = q + PLACEMENT;
        let gust = wire::gust(wire::p(q.x, q.z), seconds);
        q.x += gust
            * if matches!(kind, Race::Splash(_)) {
                0.064
            } else {
                0.012
            };
        tr.translation = v(q.x, q.y, -q.z);
    }
}

#[test]
fn mill_geometry_stays_within_budget() {
    fn triangles(paint: Paint) -> usize {
        let mesh = paint.mesh();
        let positions = mesh
            .attribute(Mesh::ATTRIBUTE_POSITION)
            .unwrap()
            .as_float3()
            .unwrap();
        assert!(positions.iter().flatten().all(|x| x.is_finite()));
        mesh.indices().unwrap().len() / 3
    }
    let mut hardware = Paint::default();
    rim(&mut hardware);
    let animated = triangles(hardware)
        + moving()
            .into_iter()
            .map(|(mesh, _)| triangles(mesh))
            .sum::<usize>();
    for seed in [7, 42, 93] {
        let m = Layout {
            seed,
            prize: wire::p(0., 47.),
            ..Layout::default()
        };
        let count = triangles(build(&m)) + animated;
        assert!(
            count < 20_000,
            "seed {seed} uses {count} triangles. Inspect the mesh with cargo xtask still {seed} mill day"
        );
    }
}
