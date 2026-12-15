//! Tendrils hanging through the seams of the old viaduct. The roots point
//! back toward the gap in the first turn, leaving the route open below.
use super::paint::*;
use bevy::prelude::Vec3;
use wire::{Layout, height, stream};
const BARK: u32 = 0x3a3133;
const SAGE: u32 = 0x92a76d;
const OLD: u32 = 0x645649;

fn hanging(b: &mut Paint, d: &mut Dice, from: Vec3, length: f32) {
    let curl = d.between(0.04, 0.21);
    let sign = if d.r() > 0.5 { 1. } else { -1. };
    let n = (length * 5.5).ceil() as usize;
    let mut a = from;
    for j in 1..=n {
        let t = j as f32 / n as f32;
        let q = from - Y * length * t + X * ((t * 6.).sin() * curl * sign) - Z * (0.14 * t);
        b.face(
            &[a - X * 0.012, a + X * 0.012, q + X * 0.007, q - X * 0.007],
            &[0x474333],
            -Z,
        );
        let side = if j % 2 == 0 { 1. } else { -1. };
        let mid = a + v(side * 0.12, -0.118, -0.04);
        let tip = mid + v(side * 0.05, -0.24, 0.027) * (1. - t * 0.58);
        let w = v(0.068 * side, 0.056, -0.022);
        let color = d.pick(&[0x597456, 0x3c5c4b, 0x78955a, 0x426749, 0x93a167]);
        b.face(
            &[a, mid + w, tip, mid - w],
            &[0x35482b, color, SAGE, color],
            -Z,
        );
        a = q;
    }
}

fn root(sill: f32, b: &mut Paint, d: &mut Dice, a: Vec3, via: Vec3, end: Vec3, r: f32) {
    let mut prev = a;
    for j in 1..=9 {
        let t = j as f32 / 9.;
        let q = a.lerp(via, t).lerp(via.lerp(end, t), t);
        let thick = r * (1.05 - t * 0.96);
        b.spar(
            prev,
            q,
            thick + r * 0.13,
            thick,
            if j % 3 == 1 { 0x4e4140 } else { BARK },
            7,
        );
        let rib = (-Z + 0.55 * X * (6. * t).sin()).normalize();
        b.spar(
            prev + rib * (thick + r * 0.13),
            q + rib * thick,
            thick * 0.22,
            thick * 0.18,
            OLD,
            4,
        );
        if j % 3 == 1 && q.y > sill + 5. {
            let l = d.between(0.37, 2.6);
            hanging(b, d, q, l);
        }
        prev = q;
    }
}

pub(super) fn build(m: &Layout) -> Paint {
    let mut b = Paint::default();
    let mut d = Dice(stream(m.seed, 7471));
    let sill = wire::works_bed(m.seed);
    let side = m.bend.signum();
    let bare = v(-side * 1.21, height(m.seed, 16.43) - 0.07, 16.43);
    // Layer broken, dark slate fins into the wall behind the strangler.
    for i in -4..=5 {
        let x = i as f32 * 0.44;
        let fin = 8.7;
        let a = v(x, height(m.seed, 16.55) - 0.06 + fin * 0.5, 16.55);
        b.block(
            a,
            v(0.426, fin, d.between(0.11, 0.28)),
            d.pick(&[0x243139, 0x202d36, 0x374245, 0x364348]),
        );
    }
    for i in 0..11 {
        let t = i as f32 * 0.1;
        let q = bare + v(side * (t - 0.5) * 1.45, -0.17, -0.03);
        root(
            sill,
            &mut b,
            &mut d,
            q,
            bare + v(side * (1. - t) * 1.59, 2.35, -0.64),
            bare + v(side * (t * 6. - 2.), 5.9 + t * 2., -0.5),
            0.27,
        );
    }
    for j in 0..6 {
        let z = 9.8 + j as f32 * 1.2;
        let dir = if j % 2 == 0 { 1. } else { -1. };
        let p = v(dir * 1.97, 4.27 + height(m.seed, z), z);
        root(
            sill,
            &mut b,
            &mut d,
            p,
            p + v(-dir * 2.1, 2.35, 0.03),
            p + v(-dir * 4.22, 0.79, 0.53),
            0.26,
        );
        for _ in 0..4 {
            let a = p + v(-dir * d.between(0.02, 1.17), 0.69, d.between(-0.23, 0.2));
            let length = d.between(0.69, 2.44);
            hanging(&mut b, &mut d, a, length);
        }
    }
    for j in 0..30 {
        let x = d.between(-2., m.bend.abs() + 1.96) * side;
        let y = d.between(6.4, 8.1);
        let l = d.between(1.6, 4.72);
        let hook = v(x, sill + y, 15.73 + j as f32 * 0.013);
        hanging(&mut b, &mut d, hook, l);
    }
    for _ in 0..80 {
        let z = d.between(8.1, 15.7);
        let dir = if d.r() < 0.5 { 1. } else { -1. };
        let q = v(dir * d.between(1.52, 1.94), height(m.seed, z) - 0.02, z);
        if dir == side && z > 12.3 {
            continue;
        }
        for i in 0..7 {
            let angle = i as f32 * 2.4;
            let u = v(angle.cos(), 0., angle.sin());
            let h = d.between(0.23, 0.88);
            let mid = q + (Y * 0.79 + u * 0.36) * h;
            let tip = q + (Y * 0.57 + u * 0.78) * h;
            let w = u.cross(Y) * 0.079;
            b.face(
                &[q, mid + w, tip, mid - w],
                &[0x253835, 0x4b7651, SAGE, 0x496f49],
                Y,
            );
        }
        if d.r() < 0.18 {
            let top = q + Y * d.between(0.16, 0.42);
            b.spar(q, top, 0.024, 0.011, 0xaaa479, 5);
            b.oval(top, v(0.084, 0.044, 0.084), 0xa78975, 6);
        }
    }
    // Branches and curled leaves collect in the two damp gutters and wash
    // into the first bend. Let the dried veins catch light from the slit.
    let mut debris = Dice(stream(m.seed, 0x72696c6c));
    for s in [-1., 1.] {
        for i in 0..13 {
            let z = debris.between(8.3, 15.7);
            if s == side && z > 12.3 {
                continue;
            }
            let reach = debris.between(0.38, 1.35);
            let mut old = v(s * 1.98, height(m.seed, z) + 0.16, z);
            for j in 1..=7 {
                let t = j as f32 / 7.;
                let mut a = old;
                a.x = s * (1.98 - reach * t);
                a.z += debris.between(-0.13, 0.18);
                a.y = height(m.seed, a.z) + 0.022 + 0.042 * (t * 7. + i as f32).sin().abs();
                let radius = 0.067 * (1. - t) + 0.012;
                b.spar(old, a, radius + 0.017, radius, BARK, 6);
                old = a;
            }
        }
        for _ in 0..400 {
            let z = debris.between(8., 16.4);
            let x = s * (1.93 - 1.95 * debris.r().powi(3));
            if s == side && z > 12.3 && debris.r() < 0.81 {
                continue;
            }
            let a = v(x, height(m.seed, z) + debris.between(0.009, 0.02), z);
            let angle = debris.r() * std::f32::consts::TAU;
            let along = v(angle.cos(), 0., angle.sin()) * debris.between(0.061, 0.21);
            let across = along.cross(Y) * 0.23;
            let on_floor = |q: Vec3| a + q + Y * (height(m.seed, z + q.z) - height(m.seed, z));
            let tip = on_floor(along) + Y * debris.between(0., 0.046);
            let mid = on_floor(along * 0.43);
            let color = debris.pick(&[0x59623d, 0x9d7243, 0x784739, 0x585434, 0xa47c41]);
            for dir in [-1., 1.] {
                let edge = on_floor(along * 0.53 + across * dir) + Y * 0.011;
                b.face(
                    &[a, edge, tip, mid],
                    &[BARK, tint(color, 1. + 0.23 * dir), OLD, color],
                    Y,
                );
            }
        }
    }
    b
}
