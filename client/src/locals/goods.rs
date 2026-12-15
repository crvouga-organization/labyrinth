use super::*;

// The origin of each load is the carrying palm. The spout also serves as
// the emission point for the gardener's pour.
pub(super) const SPOUT: Vec3 = Vec3::new(0.052, -0.041, 0.431);

pub(super) fn load(b: &mut Paint, trade: Trade) {
    match trade {
        Gardener => can(b),
        Courier => basket(b),
        Potter => jar(b),
        Miller => sack(b),
    }
}

fn can(b: &mut Paint) {
    let q = Z * 0.071;
    shell(
        b,
        q,
        &[
            (-0.361, 0.129, 0.154, BLUE),
            (-0.338, 0.134, 0.162, JADE),
            (-0.182, 0.127, 0.156, 0x64bbb0),
            (-0.156, 0.13, 0.16, 0xd98934),
            (-0.142, 0.121, 0.15, BLUE),
            (-0.138, 0.081, 0.107, BLUE),
        ],
    );
    let elbow = v(0., 0., 0.163);
    let heel = v(0., -0.058, -0.113);
    for (a, z) in [
        (q - Y * 0.166 - Z * 0.14, heel),
        (heel, -Z * 0.065),
        (-Z * 0.065, elbow),
        (elbow, q - Y * 0.169 + Z * 0.142),
    ] {
        b.spar(a, z, 0.018, 0.018, BLUE, 7);
    }
    b.spar(-Z * 0.056, Z * 0.099, 0.025, 0.025, COPPER, 8);
    let base = v(0.011, -0.271, 0.157);
    let dir = (SPOUT - base).normalize();
    b.spar(base, SPOUT - dir * 0.052, 0.059, 0.027, JADE, 9);
    b.spar(
        SPOUT - dir * 0.065,
        SPOUT - dir * 0.013,
        0.027,
        0.066,
        GOLD,
        10,
    );
    b.spar(SPOUT - dir * 0.013, SPOUT, 0.066, 0.065, BLUE, 10);
    let u = dir.cross(X).normalize();
    let w = u.cross(dir);
    for i in 0..6 {
        let (s, c) = (i as f32 * TAU / 6.).sin_cos();
        b.oval(
            SPOUT + (u * c + w * s) * 0.039,
            Vec3::splat(0.009),
            0x75c8bf,
            5,
        );
    }
    for s in SIDES {
        let badge = q + v(s * 0.129, -0.262, 0.);
        b.band(badge, Z, Y, 0.038, 0.056, -1., PI + 1., CREAM);
        b.oval(badge, Vec3::splat(0.017), GOLD, 6);
    }
}

fn basket(b: &mut Paint) {
    shell(
        b,
        Vec3::ZERO,
        &[
            (-0.346, 0.121, 0.153, WOOD),
            (-0.321, 0.136, 0.165, 0xda883b),
            (-0.276, 0.147, 0.18, 0xffc678),
            (-0.257, 0.151, 0.186, 0xce753b),
            (-0.207, 0.167, 0.199, DARK),
            (-0.19, 0.176, 0.202, GOLD),
            (-0.164, 0.179, 0.204, WOOD),
        ],
    );
    for i in 0..14 {
        let (s, c) = (i as f32 * TAU / 14.).sin_cos();
        let a = v(s * 0.133, -0.325, c * 0.163);
        b.beam(a, v(s * 0.172, -0.196, c * 0.199), 0.012, 0xffbd6c);
    }
    for s in SIDES {
        let corner = v(s * 0.111, -0.029, 0.);
        b.spar(v(s * 0.17, -0.203, 0.), corner, 0.018, 0.017, WOOD, 7);
        b.spar(corner, Vec3::ZERO, 0.017, 0.017, COPPER, 7);
        // Rolled dispatches with a red binding and an ink-dark hollow.
        let p = v(s * 0.078, -0.143, -0.083);
        let tip = p + v(s * 0.032, 0.191 + s * 0.038, -0.069);
        let dir = (tip - p).normalize();
        b.spar(p, tip, 0.046, 0.044, LINEN, 9);
        b.spar(p + dir * 0.061, p + dir * 0.093, 0.049, 0.049, ROSE, 9);
        b.spar(tip, tip + dir * 0.004, 0.029, 0.029, WOOD, 9);
    }
    b.oval(v(0.062, -0.138, 0.104), Vec3::splat(0.068), ROSE, 8);
    b.oval(v(-0.065, -0.145, 0.114), Vec3::splat(0.056), LEAF, 8);
}

fn jar(b: &mut Paint) {
    let q = v(-0.146, 0.045, 0.);
    shell(
        b,
        q,
        &[
            (-0.178, 0.094, 0.094, COPPER),
            (-0.151, 0.102, 0.102, 0xe57437),
            (-0.063, 0.17, 0.17, CREAM),
            (-0.041, 0.179, 0.179, 0x19736e),
            (0.055, 0.181, 0.181, CREAM),
            (0.078, 0.167, 0.167, 0xf08343),
            (0.142, 0.094, 0.094, 0xb34a2c),
            (0.186, 0.081, 0.081, GOLD),
            (0.211, 0.103, 0.103, 0x632d32),
        ],
    );
    b.band(q + Y * 0.213, X, -Z, 0.073, 0.102, 0., TAU, LINEN);
    for i in 0..12 {
        let (s, c) = (i as f32 * TAU / 12.).sin_cos();
        let r = v(s, 0., c);
        let p = q + Y * 0.008 + r * 0.177;
        fold(
            b,
            p - Y * 0.036,
            p,
            p + Y * 0.036,
            v(c, 0., -s) * 0.029,
            r * 0.006,
            GOLD,
        );
    }
    for s in SIDES {
        let a = q + v(s * 0.097, 0.127, 0.);
        let top = q + v(s * 0.201, 0.161, 0.);
        let end = q + v(s * 0.167, 0.022, 0.);
        b.spar(a, top, 0.026, 0.022, COPPER, 7);
        b.spar(top, end, 0.022, 0.027, COPPER, 7);
    }
}

fn sack(b: &mut Paint) {
    // A load of meal slung back over one shoulder, gathered at the fist.
    let q = v(0.031, 0.091, -0.286);
    shell(
        b,
        q,
        &[
            (-0.228, 0.14, 0.119, 0xb47946),
            (-0.157, 0.18, 0.189, 0xeab975),
            (-0.082, 0.197, 0.212, 0xaa4733),
            (-0.05, 0.197, 0.211, 0xffda91),
            (0.118, 0.178, 0.201, 0xeab975),
            (0.196, 0.127, 0.169, 0xcf9d63),
            (0.22, 0.065, 0.131, 0xcf9d63),
        ],
    );
    b.spar(q - Y * 0.038, Vec3::ZERO, 0.141, 0.044, 0xeab975, 9);
    let knot = v(0., 0.053, 0.03);
    b.spar(-Z * 0.058, knot, 0.066, 0.042, ROSE, 8);
    for s in SIDES {
        b.spar(
            knot,
            knot + v(s * 0.039, 0.051, 0.025),
            0.026,
            0.043,
            0xffda91,
            6,
        );
        b.beam(knot, knot + v(s * 0.063, -0.094, 0.04), 0.016, ROSE);
    }
    let seal = q - Z * 0.206;
    b.band(seal, X, -Y, 0.057, 0.079, -1., PI + 1., ROSE);
    b.oval(seal, Vec3::splat(0.031), ROSE, 8);
}
