//! A shallow trader tied between two quay piles. All parts share one hull
//! transform. Only the inboard end of each mooring moves with the swell.
use super::*;
use wire::commerce::Berth;

const TAR: u32 = 0x40272a;
const ROPE: u32 = 0xd39859;
const WOOD: u32 = 0xab613e;
const LID: f32 = 0.235;
const AFT: f32 = -1.75;
const FORE: f32 = 0.61;
const EDGE: f32 = -0.54;
const OPENING: f32 = 0.74;
pub(super) const BUNK: f32 = EDGE + OPENING * 0.5;
pub(super) const FOOT: f32 = 0.39;

/// Sample the same two waves as wind.wgsl and the local depth attenuation
/// in the harbour workshop. The moorings damp their motion across the keel.
pub(super) struct Water {
    hull: Berth,
    phases: [[f32; 3]; 4],
}

impl Water {
    pub fn new(seed: u64, hull: Berth) -> Self {
        let phases = [p(-0.56, 0.), p(0.56, 0.), p(0., -1.5), p(0., 1.5)].map(|d| {
            let q = hull.center + d;
            let depth = region::sea_depth(seed, q);
            let transmission = 1. - ((depth - 1.4) / 1.4).clamp(0., 1.);
            let shoal = (1. - depth / 4.5) * transmission;
            [
                0.37 * q.x - 1.184 * q.z,
                0.91 * q.x + 0.67 * q.z,
                1. - 0.69 * shoal,
            ]
        });
        Self { hull, phases }
    }

    pub fn pose(&self, seconds: f32) -> Transform {
        let [left, right, aft, fore] = self.phases.map(|[a, b, strength]| {
            (0.116 * (a + 2.31 * seconds).sin() + 0.061 * (b - 1.64 * seconds).sin()) * strength
        });
        let rise = (left + right + aft + fore) * 0.11;
        let tilt = Quat::from_rotation_x(0.13 * (fore - aft))
            * Quat::from_rotation_z(0.17 * (right - left));
        Transform::from_translation(at(self.hull.center, self.hull.top + rise))
            .with_rotation(Quat::from_rotation_y(-self.hull.yaw) * tilt)
    }
}

fn cleat(side: f32, end: f32) -> Vec3 {
    v(0.649 * side, 0.175, 1.4 * end)
}

pub(super) fn line() -> Paint {
    let mut b = Paint::default();
    let point = |i: usize| {
        let t = i as f32 / 6.;
        v(0., -0.46 * t * (1. - t), t)
    };
    for j in 0..6 {
        b.spar(point(j), point(j + 1), 0.016, 0.016, ROPE, 5);
    }
    b
}

pub(super) fn moor(deck: Transform, pier: P, side: f32, end: f32) -> Transform {
    let tie = cleat(side, end);
    let here = deck.transform_point(tie.with_z(-tie.z));
    // Match the six pile stations in generators/harbor/coast.rs.
    let bay = ((-here.z - pier.z + 7.) / 2.8).round().clamp(0., 5.);
    let post = pier + p(-side * 1.57, 2.8 * bay - 7.);
    let span = at(post, harbor::DECK + 0.29) - here;
    Transform::from_translation(here)
        .looking_to(span, Y)
        .with_scale(v(1., 1., span.length()))
}

pub(super) fn hinge(side: f32, rest: f32) -> Transform {
    let open = smooth(rest, 0., 0.16) * (1. - smooth(rest, 0.84, 1.));
    Transform::from_xyz(EDGE * side, LID, 0.)
        .with_rotation(Quat::from_rotation_z(side * open * 1.59))
}

pub(super) fn lid(side: f32, [dye, linen, dark]: [u32; 3]) -> Paint {
    let mut b = Paint::default();
    let center = v(side * OPENING * 0.5, 0., (AFT + FORE) * 0.5);
    b.surface(4);
    for k in 0..6 {
        let q = center + X * ((k as f32 - 2.5) * OPENING / 6.);
        b.block(
            q,
            v(OPENING / 6. - 0.004, 0.039, FORE - AFT),
            if k % 3 == 0 { dye } else { WOOD },
        );
    }
    b.surface(0);
    for z in [AFT + 0.18, FORE - 0.18] {
        let strap = v(0.32 * side, 0.033, z);
        b.block(strap, v(0.629, 0.027, 0.068), dark);
        b.spar(
            v(0., 0., z - 0.077),
            v(0., 0., z + 0.077),
            0.034,
            0.034,
            GOLD,
            7,
        );
        for x in [-0.21, 0.21] {
            b.oval(strap + v(x, 0.015, 0.), Vec3::splat(0.017), GOLD, 5);
        }
    }
    let q = v(side * (OPENING - 0.074), 0.025, 0.16);
    for z in [-0.067, 0.067] {
        b.beam(q + Z * z, q + Z * z + Y * 0.044, 0.018, dark);
    }
    b.beam(
        q + v(0., 0.044, -0.067),
        q + v(0., 0.044, 0.067),
        0.018,
        linen,
    );
    b
}

fn cabin(b: &mut Paint, side: f32, [dye, linen, dark]: [u32; 3]) {
    let q = v(side * BUNK, 0., (AFT + FORE) * 0.5);
    b.block(q - Y * 0.327, v(OPENING, 0.036, FORE - AFT), dark);
    for s in [-1., 1.] {
        b.block(
            q + v(s * (OPENING + 0.033) * 0.5, -0.049, 0.),
            v(0.033, 0.524, FORE - AFT),
            WOOD,
        );
        b.block(
            q + v(0., -0.049, s * (FORE - AFT + 0.029) * 0.5),
            v(OPENING, 0.524, 0.029),
            dark,
        );
    }
    b.surface(0);
    b.block(
        q - Y * 0.27,
        v(OPENING - 0.025, 0.077, FORE - AFT - 0.05),
        dye,
    );
    b.oval(v(q.x, -0.17, AFT + 0.35), v(0.29, 0.09, 0.22), linen, 8);
}

fn rig(b: &mut Paint, side: f32, [dye, linen, dark]: [u32; 3]) {
    let step = v(-side * 0.19, 0., 1.87);
    let head = step + Y * 2.65;
    b.spar(step, head, 0.061, 0.034, WOOD, 9);
    b.spar(step, step + Y * 0.14, 0.112, 0.078, dark, 8);
    let yard = v(-side * 0.36, 2.05, 0.56);
    let tip = head + v(0., -0.21, 0.15);
    let span = tip - yard;
    b.spar(yard, tip, 0.034, 0.041, dark, 7);
    // A furled triangular sail, with a separate binding at every fold.
    for i in 0..8 {
        let a = i as f32 / 8.;
        let z = yard + span * (a + 0.066);
        b.oval(
            z - Y * 0.085,
            v(0.102, 0.122 - a * 0.04, 0.171),
            if i % 4 == 0 { dye } else { linen },
            7,
        );
        if i % 2 == 0 {
            b.spar(
                z - Y * 0.065,
                z - Y * 0.065 + span * 0.017,
                0.148 - a * 0.031,
                0.141 - a * 0.031,
                ROPE,
                8,
            );
        }
    }
    b.spar(head, yard, 0.012, 0.012, ROPE, 5);
    b.oval(head, Vec3::splat(0.059), GOLD, 7);
    let start = b.len();
    b.face(
        &[
            head - Y * 0.04,
            head - Y * 0.26,
            head + v(-0.05 * side, -0.15, -0.81),
        ],
        &[dye, linen, dye],
        X,
    );
    b.breeze_from(start, 0.24);
}

pub(super) fn build(hull: Berth, side: f32, palette: [u32; 3], exposure: u8) -> Paint {
    let [dye, linen, dark] = palette;
    let mut b = Paint::default();
    b.surface(4);
    let length = hull.half.z - 0.067;
    let beam = |z: f32| {
        let t = z / length;
        (hull.half.x - 0.075) * (1. - t.powi(4) * if t > 0. { 0.86 } else { 0.25 })
    };
    let mut planks: Vec<_> = (0..=24).map(|i| length * (i as f32 / 12. - 1.)).collect();
    planks.extend([AFT, FORE]);
    planks.sort_unstable_by(f32::total_cmp);
    for (i, ends) in planks.windows(2).enumerate() {
        let (a, z) = (ends[0], ends[1]);
        let sheer = |q: f32| 0.105 + 0.223 * (q / length).powi(4);
        for s in [-1., 1.] {
            let edge = |q: f32, height: f32, width: f32| {
                v(s * beam(q) * width, height + sheer(q) * width.powi(6), q)
            };
            let bands: [(f32, f32, u32); 7] = [
                (-0.84, 0., TAR),
                (-0.62, 0.64, 0x874731),
                (-0.50, 0.83, dark),
                (-0.263, 0.956, dye),
                (-0.19, 0.985, linen),
                (-0.132, 1., dye),
                (0., 1., WOOD),
            ];
            for band in bands.windows(2) {
                let (y, w, c) = band[0];
                let (h, u, _) = band[1];
                b.exposure(0.08, (-y * 1.2).min(0.95), f32::from(exposure) * 0.004);
                b.face(
                    &[edge(a, y, w), edge(z, y, w), edge(z, h, u), edge(a, h, u)],
                    &[tint(c, 0.75), tint(c, 0.84), c, tint(c, 0.96)],
                    X * s,
                );
            }
            b.exposure(0., 0., 0.);
            b.beam(edge(a, 0., 1.), edge(z, 0., 1.), 0.052, WOOD);
            if i % 3 == 0 {
                b.beam(
                    v(s * beam(a) * 0.93, 0., a),
                    edge(a, -0.01, 0.98),
                    0.036,
                    dark,
                );
            }
        }
        let deck = |b: &mut Paint, left: [f32; 2], right: [f32; 2]| {
            let color = [0xa86440, 0xb8794a, 0xc68756][i % 3];
            b.face(
                &[
                    v(left[0], 0., a),
                    v(right[0], 0., a),
                    v(right[1], 0., z),
                    v(left[1], 0., z),
                ],
                &[color, tint(color, 0.83), color],
                Y,
            );
        };
        if a >= AFT && z <= FORE {
            let x = side * BUNK;
            deck(&mut b, [-beam(a), -beam(z)], [x - OPENING * 0.5; 2]);
            deck(&mut b, [x + OPENING * 0.5; 2], [beam(a), beam(z)]);
        } else {
            deck(&mut b, [-beam(a), -beam(z)], [beam(a), beam(z)]);
        }
    }
    for end in [-1., 1.] {
        let z = length * end;
        let width = beam(z);
        b.face(
            &[
                v(-width, 0.328, z),
                v(width, 0.328, z),
                v(width * 0.73, -0.5, z),
                v(0., -0.84, z),
                v(-width * 0.73, -0.5, z),
            ],
            &[WOOD, WOOD, TAR],
            Z * end,
        );
        let q = cleat(side, end);
        b.spar(q.with_y(0.), q + Y * 0.028, 0.048, 0.036, dark, 7);
        b.spar(q - Z * 0.093, q + Z * 0.093, 0.026, 0.026, GOLD, 7);
    }
    cabin(&mut b, side, palette);
    rig(&mut b, side, palette);
    b
}
