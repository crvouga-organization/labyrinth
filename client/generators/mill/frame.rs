//! Splayed piles terminate on the bank survey. Their stone toes are
//! independent of the axle fit, so moving the stream bed moves the feet.
use super::*;

fn supports(d: Drive) -> [Vec3; 2] {
    let x = (d.half_span + format::WHEEL_HALF.x) * 0.5;
    [X * x, -X * x]
}

pub(super) fn feet(seed: u64, d: Drive) -> Paint {
    let mut b = Paint::default();
    let world = v(d.center.x, d.axle, d.center.z);
    for base in supports(d) {
        for side in [-1., 1.] {
            let leg = base + Z * (side * d.radius * 0.54);
            let mut bed = f32::INFINITY;
            let mut bank = f32::NEG_INFINITY;
            for x in [-0.123, 0.123] {
                for z in [-0.288, 0.288] {
                    let q = d.center + wire::p(leg.x + x, leg.z + z);
                    let y = wire::terrain::town::height(seed, q) - d.axle;
                    bed = bed.min(y);
                    bank = bank.max(y);
                }
            }
            // The longer lower block is founded below the low corner.
            // The projecting top stone carries a beam and socket above
            // ordinary water level, washed dark on its lower arris.
            let q = world + leg;
            let tide = wire::inlet::stage(seed, d.center + wire::p(leg.x, leg.z))
                .expect("wheel stands over the surveyed channel")
                - d.axle;
            let foot = bed - 0.105;
            let cap = (tide + 0.143).max(bank + 0.175).min(-0.702);
            assert!(
                cap > foot + 0.143,
                "wheel support intersects bank on page {seed}"
            );
            b.surface(9);
            b.exposure(0.45, 0.88, 0.15);
            b.block(
                q + Y * ((foot + cap - 0.134) * 0.5),
                v(0.247, cap - 0.134 - foot, 0.53),
                0x625e51,
            );
            b.exposure(0.16, 0.52, 0.31);
            b.block(q + Y * (cap - 0.069), v(0.27, 0.138, 0.582), 0xb6a283);
            b.surface(8);
            b.exposure(0.21, 0.38, 0.15);
            let top = world + base - Y * 0.31 + Z * (side * 0.109);
            let end = q + Y * (cap - 0.017);
            b.beam(end, top, 0.191, 0x814c32);
            b.beam(
                end - Z * (side * 0.139),
                world + base - Y * 0.365 + Z * (side * 0.56),
                0.083,
                0x6c3f2c,
            );
            b.surface(0);
            b.block(end + Y * 0.03, v(0.22, 0.078, 0.446), IRON);
            b.block(end + Y * 0.066, v(0.225, 0.019, 0.441), JADE);
        }
    }
    b
}

pub(super) fn bearings(d: Drive, shaft: wire::Block) -> Paint {
    let mut b = Paint::default();
    for q in supports(d) {
        let out = X * q.x.signum();
        b.surface(4);
        b.exposure(0.32, 0.14, 0.32);
        b.block(q - Y * 0.338, v(0.221, 0.179, 1.377), 0x7a432a);
        b.surface(0);
        for s in [-1., 1.] {
            let clamp = q + Z * (s * 0.487);
            b.block(clamp - Y * 0.341, v(0.233, 0.193, 0.087), IRON);
            b.spar(clamp - Y * 0.25, clamp - Y * 0.198, 0.045, 0.04, COPPER, 6);
            b.block(q + Z * (s * 0.25) - Y * 0.067, v(0.22, 0.414, 0.092), JADE);
        }
        b.spar(q - out * 0.107, q + out * 0.083, 0.325, 0.325, JADE, 16);
        b.spar(q + out * 0.082, q + out * 0.124, 0.323, 0.303, IRON, 16);
        b.band(
            q + out * 0.125,
            -Y,
            Z * -q.x.signum(),
            0.267,
            0.289,
            0.,
            std::f32::consts::TAU,
            GOLD,
        );
        b.spar(q + Y * 0.301, q + Y * 0.396, 0.078, 0.052, COPPER, 8);
        b.spar(q + Y * 0.388, q + Y * 0.418, 0.066, 0.066, GOLD, 8);
    }
    // Bronze escutcheon and bolt pattern carry the transmission into
    // the wall. The house itself belongs to the settlement kit.
    let face = -X * (shaft.half.x * 2. + format::WHEEL_HALF.x);
    b.surface(0);
    b.spar(face, face + X * 0.071, 0.566, 0.46, IRON, 12);
    b.spar(face + X * 0.07, face + X * 0.153, 0.458, 0.39, JADE, 12);
    b.spar(face + X * 0.15, face + X * 0.192, 0.397, 0.363, COPPER, 12);
    for i in 0..8 {
        let a = std::f32::consts::TAU * i as f32 / 8.;
        let q = face + v(0.185, a.cos() * 0.318, a.sin() * 0.318);
        b.spar(q, q + X * 0.048, 0.032, 0.023, GOLD, 6);
    }
    b
}
