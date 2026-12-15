//! The same halyard geometry bounds the painted canvas. The stays run to
//! the outer rail, keeping the boarding lanes free at carrying height.
use super::*;

fn axis(i: usize, y: f32) -> Vec3 {
    point(ship::MASTS[i].center, y) - Z * (y - 1.9).max(0.) * 0.045
}

fn sail(i: usize, along: f32, up: f32) -> Vec3 {
    let lift = if i == 0 { 2.86 } else { 3.26 };
    let throat = if i == 0 { 6.43 } else { 7.28 };
    let low = axis(i, lift) + v(0.59, 0.36, -4.31) * along;
    let high = axis(i, throat) + v(0.53, 2.24, -3.49) * along;
    let pressure = (along * PI).sin() * (up * PI).sin();
    let pleat = 0.069 * (along * TAU * 5. + up * 2.2).sin();
    let belly = pressure * (0.47 + pleat + 0.16 * i as f32);
    low.lerp(high, up) + X * belly - Y * 0.16 * pressure
}

fn ratlines(b: &mut Paint, i: usize, side: f32) {
    let mast = ship::MASTS[i];
    let top = axis(i, mast.top * 0.767);
    let mut feet = [Vec3::ZERO; 3];
    for (j, foot) in feet.iter_mut().enumerate() {
        let z = mast.center.z - 1.41 + j as f32 * 1.146;
        let pin = v(side * (ship::beam(z) - 0.078), 0.927, z);
        let joint = pin.lerp(top, 0.043);
        let direction = (joint - pin).normalize();
        *foot = joint;
        b.spar(pin, joint, 0.026, 0.026, LINE, 5);
        b.spar(
            joint - direction * 0.13,
            joint + direction * 0.1,
            0.081,
            0.075,
            WEATHERED,
            7,
        );
        b.spar(
            joint - direction * 0.058,
            joint + direction * 0.017,
            0.083,
            0.085,
            BRONZE,
            7,
        );
        b.beam(joint, top, 0.044, PITCH);
    }
    for j in 1..=15 {
        let t = 0.039 * j as f32;
        b.beam(feet[0].lerp(top, t), feet[2].lerp(top, t), 0.023, LINE);
    }
}

pub(super) fn spars(b: &mut Paint) {
    for (i, mast) in ship::MASTS.into_iter().enumerate() {
        let heel = axis(i, 0.);
        let head = axis(i, mast.top - 0.105);
        let radius = mast.half.x;
        let collar = axis(i, mast.top * 0.767);
        b.surface(8);
        b.spar(heel, axis(i, 1.9), radius * 0.82, radius * 0.72, TEAK, 12);
        b.spar(axis(i, 1.9), collar, radius * 0.72, 0.123, TEAK, 12);
        b.spar(collar, head, 0.126, 0.054, WOOD, 10);
        b.surface(0);
        b.spar(heel, heel + Y * 0.27, radius, radius, BOTTLE, 12);
        for h in [0.201, 0.51, 1.47, 2.44] {
            let q = axis(i, h);
            let r = radius * if h < 0.29 { 1. } else { 0.843 };
            b.spar(q, q + Y * 0.074, r, r, BRONZE, 12);
        }
        b.oval(head, Vec3::splat(0.105), GOLD, 8);
        // A pair of hounds carries the shrouds just below the mast truck.
        b.beam(collar - X * 1.23, collar + X * 1.23, 0.135, BOTTLE);
        b.spar(collar - Y * 0.22, collar + Y * 0.18, 0.193, 0.17, RED, 10);
        for side in [-1., 1.] {
            let end = collar + X * side * 1.2;
            b.beam(collar - Y * 0.62, end - X * side * 0.38, 0.096, WOOD);
            rope(b, head - Y * 0.34, end, 0.052, 0.036, LINE);
            ratlines(b, i, side);
            let z = if i == 0 { 6.42 } else { -8.49 };
            let pin = v(side * (ship::beam(z) - 0.073), 0.915, z);
            rope(b, head - Y * 1.09, pin, 0.13, 0.05, PITCH);
        }
        for up in [0., 1.] {
            let root = sail(i, 0., up);
            let outer = sail(i, 1., up);
            let run = (outer - root).normalize();
            b.surface(4);
            b.spar(root, outer + run * 0.21, 0.113, 0.078, WOOD, 9);
            b.surface(0);
            for t in [0.234, 0.421, 0.698, 0.945] {
                let q = root.lerp(outer, t);
                b.spar(q - run * 0.035, q + run * 0.035, 0.119, 0.119, LINE, 7);
            }
            if up > 0. {
                rope(b, head - Y * 0.46, outer, 0.107, 0.037, LINE);
                rope(b, collar, root.lerp(outer, 0.5), 0.061, 0.044, PITCH);
            }
        }
        rope(b, sail(i, 1., 0.), sail(i, 1., 1.), 0.023, 0.041, WEATHERED);
    }
    rope(b, axis(0, 11.23), axis(1, 13.08), 0.41, 0.041, LINE);
    rope(b, axis(0, 9.93), axis(1, 10.41), 0.17, 0.045, PITCH);
}

fn panel(b: &mut Paint, points: [Vec3; 4], flex: [f32; 4], colors: [u32; 4], normal: Vec3) {
    let first = b.len();
    b.face(&points, &colors, normal);
    for (c, weight) in b.colors[first..].iter_mut().zip(flex) {
        c[3] = 1. - weight;
    }
}

fn pennant(b: &mut Paint, i: usize) {
    let q = axis(i, ship::MASTS[i].top - 0.23);
    let edge = |u: f32, t: f32| {
        let swallow = 1. - 0.32 * (1. - (t * 2. - 1.).abs());
        let s = swallow * u;
        q + v(
            2.49 * s,
            -0.56 * t - 0.32 * s + 0.1 * (s * TAU).sin(),
            0.165 * (s * TAU * 1.5).sin() - 0.35 * s,
        )
    };
    for j in 0..12 {
        let a = j as f32 / 12.;
        let c = (j + 1) as f32 / 12.;
        for t in [0., 0.5] {
            let color = if j == 2 || j == 3 {
                GOLD
            } else if i == 0 {
                RED
            } else {
                JADE
            };
            panel(
                b,
                [edge(a, t), edge(a, t + 0.5), edge(c, t + 0.5), edge(c, t)],
                [a, a, c, c],
                [color, tint(color, 0.84), color, color],
                Z,
            );
        }
    }
}

pub(super) fn sails(b: &mut Paint) {
    b.surface(7);
    for i in 0..2 {
        let edge = |j: usize, k: usize| {
            let u = j as f32 / 24.;
            let t = k as f32 / 16.;
            let flex = 0.37 * (PI * u).sin().max(0.) * (PI * t).sin().max(0.);
            (sail(i, u, t), flex)
        };
        for j in 0..24 {
            for k in 0..16 {
                let quad = [
                    edge(j, k),
                    edge(j + 1, k),
                    edge(j + 1, k + 1),
                    edge(j, k + 1),
                ];
                // Narrow bolt ropes, pieced cloth and a double ochre reef band.
                let dye = if j == 0 || j == 23 || k == 0 || k == 15 {
                    if i == 0 { RED } else { BOTTLE }
                } else if k == 3 || k == 5 {
                    if i == 0 { 0xd4763c } else { 0x248076 }
                } else if k == 4 || j == 2 && k > 9 {
                    GOLD
                } else {
                    [0xf5dba1, 0xffe9bc, 0xf1cd8e, IVORY][(j / 3 + i) % 4]
                };
                let seam = tint(dye, if j % 3 == 0 { 0.837 } else { 0.98 });
                panel(
                    b,
                    quad.map(|q| q.0),
                    quad.map(|q| q.1),
                    [seam, dye, dye, seam],
                    X,
                );
            }
        }
        pennant(b, i);
    }
}
