//! A brass tongue runs out of the pan, up the face of the return and
//! through the scale. The walking surface stays flush with its bearing.
use super::*;

pub(super) fn build(b: &mut Paint, t: Tower, s: Site) {
    let dx = s.plate - s.gate.center;
    let pan = v(dx.x, PAN_TOP, dx.z);
    let n = Z * (dx.z.signum() * -1.);
    let tail = pan - n * (RUN + ROLL);
    let head = pan + n * (STOP + ROLL);

    b.surface(4);
    b.exposure(0.4, 0.58, 0.49);
    let sleepers = ((RUN + ROLL - PAN) / 0.48).ceil() as usize;
    let step = (RUN + ROLL - PAN) / sleepers as f32;
    for i in 0..sleepers {
        let mid = tail + n * ((i as f32 + 0.5) * step);
        b.block(
            mid - Y * 0.084,
            v((ROLL + 0.06) * 2., 0.16, step - 0.02),
            [0x70513a, 0x81583c, 0x583f31][i % 3],
        );
    }
    b.surface(1);
    b.exposure(0.25, 0.62, 0.6);
    b.block(pan - Y * 0.085, v(2. * PAN, 0.16, 2. * PAN), 0x626553);
    b.surface(0);
    for i in 0..4 {
        let x = [X, Z, -X, -Z][i];
        let z = Y.cross(x);
        let along = x * (2. * PAN - 0.17);
        b.slab(
            pan + z * (PAN - 0.085) - Y * 0.023,
            along,
            Y * 0.043,
            z * 0.17,
            SEA,
        );
        b.slab(pan + z * (PAN - 0.13), along, Y * 0.004, z * 0.031, PENNY);
        let k = pan + (x + z) * (PAN - 0.15);
        b.face(&[k, k - x * 0.61, k - z * 0.61], &[SALT, IRON, SEA], Y);
        b.spar(k, k + Y * 0.007, 0.104, 0.072, PENNY, 8);
    }
    // A chase in the stone pan makes the entire weighing surface legible
    // even after the carriage covers its centre.
    b.band(pan - Y * 0.003, X, -Z, 1.06, 1.30, 0., TAU, INK);
    b.band(pan - Y * 0.001, X, -Z, 1.16, 1.26, 0., TAU, PENNY);
    for i in 0..18 {
        let t = i as f32 * TAU / 18.;
        let r = X * t.cos() - Z * t.sin();
        let u = Y.cross(r);
        b.face(
            &[
                pan + r * 1.10 - u * 0.094,
                pan + r * 1.10 + u * 0.094,
                pan + r * 0.77 + u * 0.14,
            ],
            &[PENNY, LIP, SEA],
            Y,
        );
    }
    for side in [-1., 1.] {
        let rail = X * (side * (ROLL - 0.145));
        let mid = (head + tail) * 0.5 + rail;
        let length = head.distance(tail);
        b.block(mid - Y * 0.019, v(0.16, 0.044, length), IRON);
        b.block(mid + Y * 0.005, v(0.071, 0.007, length), 0xf1bc72);
        for end in [head, tail] {
            let pad = end + rail;
            b.block(pad - Y * 0.01, v(0.23, 0.036, 0.12), RED);
            b.spar(pad + Y * 0.008, pad + Y * 0.017, 0.058, 0.04, LIP, 6);
        }
    }

    let hub = t.gauge(s);
    let ground = v(pan.x, pan.y, hub.z + 0.14);
    let root = pan + n * PAN;
    b.block(
        (root + ground) * 0.5 - Y * 0.018,
        v(0.34, 0.043, root.distance(ground)),
        SEA,
    );
    let corner = t.wheel(s.gate) + X * (t.side * (R + 0.51));
    let bend = v(ground.x, 3.30, ground.z);
    let elbow = v(corner.x, bend.y, bend.z);
    // Twin oak stays hang from the horizontal transmitter. Keep the
    // forged pipe centred on the pan even when the dial is offset.
    let cap = v(hub.x, bend.y, bend.z);
    for side in [-1., 1.] {
        let top = cap + X * (side * 0.38);
        let toe = top - Y * (bend.y - hub.y + 0.62);
        b.surface(8);
        b.exposure(0.18, 0.28, 0.26);
        b.beam(top + Z * 0.115, toe + Z * 0.115, 0.19, 0x714534);
        b.surface(0);
        b.block(top, v(0.167, 0.247, 0.239), SEA);
        b.spar(top - Z * 0.11, top - Z * 0.17, 0.064, 0.047, LIP, 7);
    }
    b.spar(cap, cap - Y * 0.87, 0.072, 0.072, RED, 8);
    b.spar(cap - Y * 0.56, cap - Y * 0.76, 0.102, 0.127, PENNY, 8);
    // Sheathed rods disappear beneath the pan. Their change of direction
    // at each bearing is echoed on the suspended stone cage.
    for (a, h) in [
        (root, ground),
        (ground, bend),
        (bend, elbow),
        (elbow, corner),
    ] {
        let horizontal = (h.y - a.y).abs() < 0.1;
        let shift = if horizontal && a.y < 0.1 {
            -Y * 0.035
        } else {
            Vec3::ZERO
        };
        b.spar(a + shift, h + shift, 0.069, 0.069, RED, 8);
        for t in [0.14, 0.86] {
            let p = a.lerp(h, t) + shift;
            let lip = (h - a).normalize() * 0.043;
            b.spar(p - lip, p + lip, 0.10, 0.10, PENNY, 8);
        }
    }
    for a in [bend, elbow] {
        b.spar(a + Z * 0.13, a - Z * 0.13, 0.184, 0.16, SEA, 9);
        b.spar(a - Z * 0.13, a - Z * 0.20, 0.086, 0.067, PENNY, 6);
    }
    bronze::scale(b, hub);
}

pub(super) fn ballast() -> Paint {
    let mut b = Paint::default();
    let end = 2. * ROLL;
    let h = ROLL - 0.05;
    let row = |y: f32, r: f32| {
        let k = r - 0.081;
        [
            (-k, -r),
            (k, -r),
            (r, -k),
            (r, k),
            (k, r),
            (-k, r),
            (-r, k),
            (-r, -k),
        ]
        .map(|(x, z)| v(x, y, z))
    };
    b.surface(1);
    b.exposure(0.15, 0.44, 0.6);
    let rings = [
        row(0.067, h - 0.03),
        row(0.15, h),
        row(end - 0.12, h),
        row(end, h - 0.078),
    ];
    for (j, pair) in rings.windows(2).enumerate() {
        for i in 0..8 {
            let k = (i + 1) % 8;
            let ps = [pair[0][i], pair[0][k], pair[1][k], pair[1][i]];
            let c = [0x674c37, 0xb9915b, 0xe0bd84][j];
            b.face(
                &ps,
                &[tint(c, 0.76), tint(c, 0.71), tint(c, 0.94), c],
                ps[2] - Y * ROLL,
            );
        }
    }
    b.face(&rings[3], &[0xe9c587, 0xd0a765, 0xf9dfac], Y);
    b.surface(0);
    b.block(v(0., 0.057, 0.), v(1.04, 0.112, 1.04), IRON);
    for side in [-1., 1.] {
        b.block(
            v((ROLL - 0.145) * side, 0.03, 0.),
            v(0.17, 0.06, 1.095),
            RED,
        );
    }
    for n in [X, -X, Z, -Z] {
        let u = Y.cross(n);
        let q = Y * ROLL + n * h;
        for s in [-1., 1.] {
            b.slab(q + Y * (0.358 * s), u * 0.97, Y * 0.115, n * 0.055, SEA);
            let a = q + u * (0.355 * s) + n * 0.014;
            b.slab(a, u * 0.066, Y * 0.93, n * 0.035, RED);
            for t in [-1., 1.] {
                let pin = a + Y * (0.358 * t) + n * 0.017;
                b.spar(pin, pin + n * 0.014, 0.041, 0.026, PENNY, 6);
            }
        }
        b.spar(q, q + n * 0.019, 0.299, 0.285, IRON, 12);
        bronze::rose(&mut b, q + n * 0.02, u, Y, 0.27);
    }
    b
}
