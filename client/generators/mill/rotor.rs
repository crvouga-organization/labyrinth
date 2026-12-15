//! The wheel is built up from paired felloes rather than one thick disc.
//! Its lower lip is the radius used by the contact clock.
use super::*;
use std::f32::consts::TAU;

fn radial(a: f32) -> Vec3 {
    v(0., -a.cos(), a.sin())
}

/// A chased copper cap protects the end grain. The long bright quill
/// lets the slow rotation read even when the floats hide one another.
fn cap(b: &mut Paint, end: f32, r: f32) {
    b.surface(0);
    let at = X * (end - 0.014);
    b.spar(at - X * 0.019, at, r * 0.983, r * 0.959, COPPER, 24);
    b.spar(at - X * 0.001, at + X * 0.003, r * 0.9, r * 0.869, IRON, 24);
    b.band(at + X * 0.004, -Y, -Z, r * 0.819, r * 0.86, 0., TAU, GOLD);
    let face = at + X * 0.005;
    for i in 0..3 {
        let phase = i as f32 * TAU / 3.;
        let quill = |t: f32| {
            let bend = phase + 1.98 * t - 0.48;
            let width = 0.51 * (std::f32::consts::PI * t).sin();
            let reach = r * (0.115 + 0.683 * t);
            [
                face + radial(bend - width) * reach,
                face + X * 0.005 + radial(bend) * reach,
                face + radial(bend + width) * reach,
            ]
        };
        let mut prior = quill(0.02);
        for j in 1..=8 {
            let next = quill(0.02 + 0.96 * j as f32 / 8.);
            b.face(
                &[prior[0], next[0], next[1], prior[1]],
                &[if i == 0 { COPPER } else { JADE }],
                X,
            );
            b.face(
                &[prior[1], next[1], next[2], prior[2]],
                &[if i == 0 { 0xffd582 } else { 0x7eb49b }],
                X,
            );
            prior = next;
        }
    }
    b.spar(at + X * 0.004, at + X * 0.014, r * 0.19, r * 0.148, GOLD, 8);
}

pub(super) fn wheel(d: Drive, shaft: wire::Block) -> Paint {
    let mut b = Paint::default();
    let r = d.radius;
    let span = d.half_span;
    let trunnion = format::WHEEL_HALF.x;
    let axle_end = trunnion + shaft.half.x * 2.;
    // Through-tenoned oak drive with shrink-fitted iron tyres. The west
    // extension has the same circular section as the collision cylinder.
    let axle = shaft.half.z;
    b.surface(4);
    b.exposure(0.3, 0.26, 0.2);
    b.spar(
        -X * axle_end,
        X * (trunnion - 0.031),
        axle - 0.006,
        axle - 0.006,
        0x72402b,
        12,
    );
    cap(&mut b, trunnion, axle);
    b.surface(0);
    for x in [-axle_end + 0.31, -trunnion - 0.24, -0.27, 0.27] {
        b.spar(X * (x - 0.047), X * (x + 0.047), axle, axle, IRON, 16);
        b.spar(
            X * (x - 0.046),
            X * (x - 0.031),
            axle + 0.001,
            axle + 0.001,
            COPPER,
            16,
        );
    }

    for side in [-1., 1.] {
        let hub = X * side * (span - 0.135);
        let out = X * side;
        b.surface(8);
        b.exposure(0.26, 0.15, 0.12);
        b.spar(
            hub - out * 0.145,
            hub + out * 0.085,
            0.369,
            0.356,
            0x925537,
            16,
        );
        b.surface(0);
        b.spar(hub + out * 0.064, hub + out * 0.126, 0.368, 0.343, JADE, 16);
        b.spar(hub + out * 0.12, hub + out * 0.142, 0.325, 0.32, IRON, 16);
        b.band(hub + out * 0.143, -Y, Z * -side, 0.30, 0.313, 0., TAU, GOLD);

        for j in 0..d.paddles {
            let a = j as f32 * d.pitch();
            let n = radial(a);
            let t = v(0., a.sin(), a.cos());
            if j % 2 == 0 {
                b.surface(8);
                b.exposure(0.21, 0.19, 0.46);
                let foot = hub + n * 0.32;
                let tip = hub + n * (r * 0.76);
                b.slab((foot + tip) * 0.5, X * 0.117, t * 0.158, tip - foot, OAK);
                // Paired forked braces carry thrust into adjacent rim joints.
                for h in [-1., 1.] {
                    let heel = hub + n * (r * 0.40) + t * (0.043 * h);
                    let end = hub + radial(a + 0.239 * h) * (r * 0.72);
                    b.beam(heel, end, 0.071, 0x7c402c);
                }
                b.surface(0);
                b.slab(hub + n * (r * 0.404), X * 0.154, t * 0.193, n * 0.084, IRON);
                b.slab(
                    hub + n * (r * 0.413),
                    X * 0.16,
                    t * 0.195,
                    n * 0.016,
                    COPPER,
                );
                let stud = hub + out * 0.14 + n * 0.273;
                b.spar(stud, stud + out * 0.025, 0.034, 0.028, GOLD, 6);
            }

            let oak = [0xa7623d, 0x965039, 0xb56842, 0x9b5a38][j % 4];
            // The outer iron lip receives most wear. Cut butt joints at
            // the spoke centre so each sector is independently replaceable.
            for h in [0., 0.5] {
                let a0 = a + h * d.pitch();
                let a1 = a0 + 0.5 * d.pitch();
                let flank = hub + out * 0.083;
                let back = hub - out * 0.083;
                let lower = radial(a0);
                let upper = radial(a1);
                let inner = 0.689 * r;
                let outer = 0.801 * r;
                b.surface(8);
                b.exposure(0.24, 0.16, 0.18);
                let quad = |q| {
                    [
                        q + lower * inner,
                        q + lower * outer,
                        q + upper * outer,
                        q + upper * inner,
                    ]
                };
                let front = quad(flank);
                let rear = quad(back);
                b.face(&front, &[tint(oak, 0.76), oak, oak, tint(oak, 0.82)], out);
                b.face(&rear, &[tint(oak, 0.74)], -out);
                b.face(&[front[0], front[3], rear[3], rear[0]], &[0x563125], -lower);
                b.face(&[front[1], front[2], rear[2], rear[1]], &[0x784630], lower);

                b.surface(0);
                for (radius, width, color) in
                    [(inner + 0.005, 0.027, COPPER), (outer - 0.066, 0.062, JADE)]
                {
                    b.face(
                        &[
                            flank + out * 0.002 + lower * radius,
                            flank + out * 0.002 + lower * (radius + width),
                            flank + out * 0.002 + upper * (radius + width),
                            flank + out * 0.002 + upper * radius,
                        ],
                        &[color],
                        out,
                    );
                }
            }
            // Blackened straps, hammered head and copper washer bridge
            // each joint. The exposed ring reads from either bank.
            let joint = hub + n * (0.75 * r) + out * 0.089;
            b.slab(joint, X * 0.023, t * 0.095, n * (0.134 * r), IRON);
            b.spar(joint, joint + out * 0.029, 0.044, 0.038, COPPER, 8);
            b.spar(
                joint + out * 0.028,
                joint + out * 0.046,
                0.022,
                0.02,
                GOLD,
                5,
            );
        }
    }
    for j in 0..d.paddles {
        let a = j as f32 * d.pitch();
        let n = radial(a);
        let tangent = v(0., a.sin(), a.cos());
        let plank = [0x99634a, 0xab6844, 0x8e573b, 0xa76a49][j % 4];
        for (start, end, dye, damp) in [
            (0.76, 0.863, plank, 0.39),
            (0.866, 0.981, tint(plank, 0.80), 0.75),
        ] {
            b.surface(4);
            b.exposure(0.10, damp, 0.35);
            b.slab(
                n * ((start + end) * 0.5 * r),
                X * (2. * span),
                n * ((end - start) * r),
                tangent * 0.057,
                dye,
            );
        }
        b.surface(0);
        b.slab(
            n * (0.99 * r),
            X * (2. * span),
            n * (0.019 * r),
            tangent * 0.074,
            JADE,
        );
        b.slab(
            n * (0.998 * r),
            X * (2. * span),
            n * (0.003 * r),
            tangent * 0.076,
            0xd89e60,
        );
        for side in [-1., 1.] {
            let end = X * side * (span - 0.054);
            b.slab(
                end + n * (0.889 * r),
                X * 0.049,
                n * (0.205 * r),
                tangent * 0.076,
                IRON,
            );
            b.slab(
                end + n * (0.914 * r),
                X * 0.055,
                n * 0.031,
                tangent * 0.087,
                COPPER,
            );
        }
    }
    b
}
