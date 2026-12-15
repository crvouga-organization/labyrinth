//! Openwork leaves a view of the far court before the slab can move.
//! Granite guides shoulder the load. The pierced panels and the pressure
//! pan share the shape of the shell found on the spillway gates.
use super::*;

pub(super) fn frame(t: Tower, p: Portal) -> Paint {
    let mut b = Paint::default();
    let w = p.half_width;
    let wheel = t.wheel(p);
    let roof = HEIGHT + LIFT;
    let full = 2. * t.depth;
    for side in [-1., 1.] {
        let x = X * side;
        let foot = x * w;
        // A stouter stepped footing gives way to the two bearing cheeks.
        // A recessed slot throughout preserves the entire door stroke.
        let mut lo = -0.5;
        for (i, (hi, width, stone)) in [
            (0.32, 1.17, 0x6e6758),
            (1.30, 1.01, 0x857557),
            (2.44, 0.92, 0x9f8457),
            (3.88, 0.87, 0xad9566),
            (4.23, 1.09, 0xcab27c),
            (5.82, 0.79, 0x927e57),
            (7.06, 0.74, 0xa5885b),
            (roof + 0.22, 0.69, 0xbaa070),
            (HEAD, 0.86, 0xc3a470),
        ]
        .into_iter()
        .enumerate()
        {
            let damp = (1_f32 - hi / 4.).clamp(0.05, 0.95);
            b.surface(1);
            b.exposure(0.12, damp, 0.33);
            let step = if i == 4 || i == 0 { 0.084 } else { 0.037 };
            let mid = foot + x * (width * 0.5) + Y * ((hi + lo) * 0.5);
            b.block(mid, v(width, hi - lo - 0.012, full + step), stone);
            lo = hi;
        }
        for face in [-1., 1.] {
            b.surface(8);
            b.exposure(0.41, 0.42, 0.10);
            let rim = foot + x * 0.079 + Z * (face * (t.depth + 0.057));
            b.block(rim + Y * (roof * 0.5), v(0.149, roof, 0.068), 0x694531);
            b.surface(0);
            for y in [0.43, 2.1, 4.13, 6.94, 8.52] {
                let bolt = rim + Y * y;
                b.block(bolt, v(0.23, 0.102, 0.084), RED);
                b.spar(bolt, bolt + Z * (face * 0.072), 0.039, 0.027, PENNY, 6);
            }
        }
        // A bearing cap on the idle side balances the rotating wheel.
        let cap = foot + x * 0.41 + Y * HEAD;
        b.surface(1);
        b.exposure(0.06, 0.22, 0.18);
        b.block(cap, v(1.17, 0.32, full + 0.19), 0xd7bc86);
        b.spar(cap + Y * 0.16, cap + Y * 0.70, 0.58, 0.29, 0xa48d62, 8);
        b.surface(0);
        b.spar(cap + Y * 0.66, cap + Y * 0.80, 0.35, 0.29, SEA, 8);
    }
    b.surface(4);
    b.exposure(0.15, 0.21, 0.25);
    for face in [-1., 1.] {
        let lintel = v(0., roof + 0.47, face * (t.depth - 0.04));
        b.block(lintel, v(2. * w + 1.62, 0.45, 0.35), 0x67442c);
        b.block(lintel + Y * 0.27, v(2. * w + 2.13, 0.108, 0.44), 0xa47143);
        for side in [-1., 1.] {
            let q = lintel + X * (side * (w + 0.25));
            b.beam(
                q - Y * 0.19,
                q - X * (side * 0.82) + Y * 0.69,
                0.17,
                0x764932,
            );
        }
    }
    b.surface(0);
    // Bronze bushings bed both ends of the shaft in the heavy return.
    b.spar(wheel - Z * 0.063, wheel + Z * 0.65, 0.088, 0.098, IRON, 10);
    b.block(
        wheel + Z * 0.23 + X * (t.side * 0.60),
        v(1.34, 0.17, 0.18),
        RED,
    );
    b.block(
        wheel + X * (t.side * (R + 0.51)) + Z * 0.14,
        v(0.206, 0.27, 0.45),
        SEA,
    );
    let dog = t.dog(p);
    b.spar(dog, dog + Z * 0.41, 0.16, 0.23, IRON, 8);
    // Distinct grooves on the inner returns catch a cold strip of light
    // through the jamb but never bridge the sliding leaf.
    for side in [-1., 1.] {
        for z in [-1., 1.] {
            let q = v(side * w, roof * 0.5, z * (DEPTH * 0.5 + 0.048));
            b.block(q, v(0.069, roof, 0.078), INK);
        }
    }
    b
}

pub(super) fn shutter(t: Tower, p: Portal) -> Paint {
    let mut b = Paint::default();
    let w = p.half_width - 0.01;
    let mid = Y * (HEIGHT * 0.5);
    // The sun through the pickets is the first invitation into the
    // district. Spacing stays below the width of a person or the vessel.
    let bays = (2. * w / 0.41).ceil() as usize;
    let span = 2. * w / bays as f32;
    b.surface(8);
    for i in 0..=bays {
        let end = i == 0 || i == bays;
        let sill = if end { 0.12 } else { 0.072 };
        let x = (-w + i as f32 * span).clamp(-w + sill, w - sill);
        b.exposure(0.15, 0.28, 0.44);
        b.block(
            mid + x * X,
            v(sill * 2., HEIGHT, 0.14),
            [0x664533, 0x81512d, 0x704426][i % 3],
        );
        for y in [0.71, HEIGHT - 0.77] {
            let center = v(x, y, 0.);
            b.spar(
                center - Y * 0.17,
                center + Y * 0.1,
                sill * 0.67,
                if end { sill } else { sill * 1.42 },
                0x95603d,
                6,
            );
        }
    }
    b.surface(4);
    for (y, h) in [(0.24, 0.48), (HEIGHT - 0.29, 0.58), (2.02, 0.14)] {
        b.exposure(0.23, if y < 1. { 0.68 } else { 0.14 }, 0.42);
        b.block(Y * y, v(2. * w, h, DEPTH * 0.51), 0x684430);
    }
    b.surface(0);
    for sign in [-1., 1.] {
        let n = Z * sign;
        for y in [0.13, 0.42, HEIGHT - 0.54, HEIGHT - 0.13] {
            let q = Y * y + n * 0.126;
            b.block(q, v(2. * w, 0.123, 0.058), if y < 1. { SEA } else { RED });
            for side in [-1., 1.] {
                let at = q + X * ((w - 0.16) * side);
                b.spar(at + n * 0.027, at + n * 0.062, 0.052, 0.042, PENNY, 6);
            }
        }
        for side in [-1., 1.] {
            let x = X * side;
            let root = mid + x * (w - 0.115) + n * 0.099;
            // Tension straps splay to meet the central hammered roundel.
            for s in [-1., 1.] {
                let a = root + Y * (s * 1.55);
                let h = mid + x * 0.48 + Y * (s * 0.46) + n * 0.099;
                let d = h - a;
                b.slab(
                    (a + h) * 0.5,
                    d,
                    d.normalize().cross(n) * 0.12,
                    n * 0.039,
                    SEA,
                );
            }
        }
        let hub = mid + n * 0.114;
        b.spar(mid + n * 0.052, hub, 0.846, 0.778, IRON, 18);
        bronze::rose(&mut b, hub + n * 0.006, X * sign, Y, 0.746);
    }
    let root = v(t.side * (p.half_width - R), SHOE, 0.);
    let pin = root - Z * (t.depth + 0.35);
    b.beam(root, pin, 0.157, IRON);
    b.spar(pin + Z * 0.12, pin - Z * 0.059, 0.102, 0.092, PENNY, 9);
    b
}

pub(super) fn weight(spur: bool) -> Paint {
    let mut b = Paint::default();
    let count = if spur { 5 } else { 2 };
    let width = if spur { 0.73 } else { 0.50 };
    let high = 0.175 * count as f32;
    b.surface(1);
    for i in 0..count {
        b.exposure(0.21, 0.18, 0.57);
        b.block(
            -Y * (0.222 + 0.175 * i as f32),
            v(width, 0.163, 0.324),
            if spur { 0x917b59 } else { 0xb99d63 },
        );
    }
    b.surface(0);
    for side in [-1., 1.] {
        let arm = X * (side * (width * 0.5 - 0.093));
        b.beam(
            arm - Y * (high + 0.14) - Z * 0.183,
            arm - Y * 0.09 - Z * 0.183,
            0.066,
            SEA,
        );
        b.beam(arm - Y * 0.12, Vec3::ZERO, 0.065, PENNY);
    }
    for y in [0.11, high + 0.17] {
        b.block(-Y * y, v(width + 0.05, 0.076, 0.42), RED);
    }
    b
}
