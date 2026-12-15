//! The same nine folded vanes appear on the shoe, pan and lifted grille.
//! Alternating oxide and burnished crests give the relief a strong read
//! from the foot of the rails, even on the unlit side of a course.
use super::*;

pub(super) fn rose(b: &mut Paint, q: Vec3, u: Vec3, w: Vec3, r: f32) {
    medallion(b, q, u, w, r, r * 0.063);
}

// The same casting is set flush under the runners. The fold survives as
// an inlay on the walking surface and stands proud on the shutter.
pub(super) fn medallion(b: &mut Paint, q: Vec3, u: Vec3, w: Vec3, r: f32, relief: f32) {
    let n = u.cross(w);
    let at = |a: f32, d: f32| q + (u * a.cos() + w * a.sin()) * (r * d);
    b.surface(0);
    b.band(q, u, w, r * 0.85, r, 0., TAU, RED);
    b.surface(BURNISHED);
    b.band(q + n * 0.002, u, w, r * 0.87, r * 0.976, 0., TAU, LIP);
    for i in 0..9 {
        let a = i as f32 * TAU / 9.;
        let heel = at(a, 0.15);
        let left = at(a + 0.082, 0.61);
        let tip = at(a + 0.39, 0.93);
        let right = at(a + 0.717, 0.61);
        let fold = at(a + 0.49, 0.63) + n * relief;
        b.face(&[heel, left, fold], &[PENNY, PENNY, LIP], n);
        b.face(&[fold, left, tip], &[LIP, 0xffedb6, LIP], n);
        b.face(&[heel, fold, right], &[SEA, INK, SEA], n);
        b.face(&[right, fold, tip], &[SEA, SALT, SALT], n);
    }
    b.spar(q, q + n * relief, r * 0.205, r * 0.154, LIP, 9);
    b.surface(0);
}

pub(super) fn wheel() -> Paint {
    let mut b = Paint::default();
    let point = |a: f32| v(a.cos(), a.sin(), 0.);
    for i in 0..8 {
        let t = i as f32 * TAU / 8.;
        let c = if i == 0 { LIP } else { PENNY };
        let a = point(t) * 0.13;
        let h = point(t + 0.19) * (R - 0.06);
        b.beam(a, h, 0.085, c);
        b.spar(h, h - Z * 0.102, 0.044, 0.029, SALT, 6);
    }
    // The line occupies the groove between two proud bronze flanges.
    for i in 0..20 {
        let a = point(i as f32 * TAU / 20.);
        let h = point((i + 1) as f32 * TAU / 20.);
        let z = Z * 0.092;
        let [p, q, r, s] = [a * R - z, h * R - z, h * R + z, a * R + z];
        b.face(&[p, q, r, s], &[PENNY, FIBRE, RED, SEA], a + h);
        b.face(
            &[p - a * 0.09, q - h * 0.09, r - h * 0.09, s - a * 0.09],
            &[INK],
            -a - h,
        );
    }
    for side in [-1., 1.] {
        let q = Z * (0.092 * side);
        b.band(q, X, Y * side, R - 0.102, R + 0.016, 0., TAU, SEA);
        b.band(q * 1.05, X, Y * side, R - 0.05, R - 0.009, 0., TAU, PENNY);
    }
    b.spar(Z * 0.13, -Z * 0.14, 0.18, 0.15, RED, 9);
    rose(&mut b, -Z * 0.145, X, -Y, 0.144);
    b
}

pub(super) fn pawl(t: Tower) -> Paint {
    let mut b = Paint::default();
    let arm = X * t.side;
    let hook = Y * if t.spur { -1. } else { 1. };
    let nose = arm * DOG_ARM;
    b.beam(Vec3::ZERO, nose, 0.135, RED);
    b.slab(nose, arm * 0.18, hook * 0.2, Z * (2. * DEPTH * 0.27), PENNY);
    b.beam(nose, nose + Z * (t.depth + 0.17), TOOTH, IRON);
    b.spar(Z * 0.09, -Z * 0.11, 0.153, 0.14, PENNY, 8);
    b.spar(-Z * 0.11, -Z * 0.17, 0.074, 0.057, LIP, 6);
    b.beam(-arm * 0.21, -arm * 0.01, 0.096, IRON);
    b.block(-arm * 0.23, v(0.16, 0.22, 0.19), SEA);
    b
}

pub(super) fn scale(b: &mut Paint, q: Vec3) {
    b.surface(0);
    let on = |angle: f32| v(-angle.sin(), angle.cos(), 0.);
    b.spar(q + Z * 0.22, q + Z * 0.06, DIAL, DIAL - 0.05, SEA, 22);
    b.spar(q + Z * 0.059, q + Z * 0.048, 0.685, 0.68, INK, 22);
    let band = |b: &mut Paint, low: f32, high: f32, r: f32, c: u32| {
        b.band(
            q + Z * 0.04,
            Y,
            -X,
            r,
            0.657,
            deflection(low),
            deflection(high),
            c,
        );
    };
    b.surface(BURNISHED);
    band(b, 0., PRELOAD_KG, 0.58, 0x9e603e);
    band(b, PRELOAD_KG, PRELOAD_KG + RATE * LIFT, 0.58, SALT);
    // The tooth only engages at full travel. A broad enamel seat spans
    // the range of loads that can carry the shutter past the catch.
    band(b, PRELOAD_KG + RATE * LIFT, 160., 0.51, 0xffedb6);
    for k in 0..=11 {
        let kg = RATE * k as f32;
        let long = kg == PRELOAD_KG || kg == PRELOAD_KG + RATE * LIFT;
        let r = on(deflection(kg));
        let tip = q + r * 0.575 + Z * 0.032;
        let heel = tip - r * if long { 0.17 } else { 0.072 };
        b.beam(
            heel,
            tip,
            if long { 0.043 } else { 0.025 },
            if long { LIP } else { PENNY },
        );
    }
    b.band(q + Z * 0.038, X, -Y, 0.70, 0.732, 0., TAU, PENNY);
    let mark = q - Y * 0.465 + Z * 0.039;
    rose(b, mark, X, -Y, 0.149);
    for side in [-1., 1.] {
        for i in 0..4 {
            let u = i as f32 / 3.;
            let pin = mark + X * side * (0.232 + 0.29 * u) + Y * (0.016 + u * u * 0.24);
            b.spar(pin, pin - Z * 0.025, 0.032, 0.025, PENNY, 6);
        }
    }
    b.spar(q + Z * 0.04, q - Z * 0.045, 0.13, 0.09, IRON, 10);
}

pub(super) fn needle() -> Paint {
    let mut b = Paint::default();
    b.surface(BURNISHED);
    b.face(
        &[
            v(-0.088, 0., 0.),
            v(0., 0.645, 0.),
            v(0.088, 0., 0.),
            v(0., -0.27, 0.),
        ],
        &[PENNY, 0xfff0bf, LIP, PENNY],
        -Z,
    );
    b.spar(-Y * 0.23, -Y * 0.23 - Z * 0.045, 0.086, 0.059, PENNY, 8);
    b.spar(Vec3::ZERO, -Z * 0.084, 0.086, 0.06, LIP, 9);
    b
}
