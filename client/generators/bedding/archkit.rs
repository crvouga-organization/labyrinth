//! Rib voussoirs in the wall survey's local frame. The inner curve is a
//! parabola. At the extrados the joints splay to keep each stone in bearing.
use lab_paint::{
    Dice, Paint, Vec3, Y, Z,
    bedding::arches::{FORMS, Packed},
    tint, v,
};

fn front(b: &mut Paint, face: [Vec3; 4], s: f32, c: u32, bevel: f32) {
    let dir = Z * s;
    if bevel <= 0. {
        b.face(&face, &[c], dir);
        return;
    }
    let center = face.iter().copied().sum::<Vec3>() * 0.25;
    let lip = face.map(|p| p.lerp(center, 0.165) + dir * bevel);
    for (k, k2) in [(0, 1), (1, 2), (2, 3), (3, 0)] {
        let col = tint(c, [0.78, 0.91, 1.12, 0.93][k]);
        b.face(&[face[k], face[k2], lip[k2], lip[k]], &[col], dir);
    }
    b.face(&lip, &[tint(c, 0.93), c, tint(c, 1.04), c], dir);
}

// A small lozenge carved into the proud central stone. The strap wraps
// beneath the key. Runoff darkens the cut, with verdigris in sheltered joints.
fn shoe(b: &mut Paint, z: f32, half: f32, wet: f32) {
    let bronze = if wet > 0.24 { 0x4a8272 } else { 0xb78245 };
    b.surface(13);
    b.exposure(0.16, wet, 0.22);
    b.block(
        v(0., 1.010, 0.),
        v(half * 1.10, 0.072, 2. * z + 0.17),
        bronze,
    );
    for s in [-1., 1.] {
        let axis = Z * s;
        let base = v(0., 1.177, 0.) + axis * (z + 0.04);
        let edge = [
            v(0., -0.191, 0.),
            v(half * 0.9, 0., 0.),
            v(0., 0.195, 0.),
            v(-half * 0.9, 0., 0.),
        ];
        for i in 0..4 {
            let (a, d) = (edge[i], edge[(i + 1) % 4]);
            let lip = base + axis * 0.095;
            b.face(
                &[base + a, base + d, lip + d * 0.73, lip + a * 0.73],
                &[bronze],
                axis,
            );
            b.face(
                &[lip + a * 0.73, lip + d * 0.73, lip + axis * 0.033],
                &[0x755038, 0xa5723b, 0xf9d87a],
                axis,
            );
        }
    }
}

fn mesh(form: usize, near: bool) -> Paint {
    let mut b = Paint::default();
    let stone = form / 3;
    let n = 9 + 2 * (form % 3);
    let wet = 0.29 * stone as f32;
    let mut d = Dice(0x7661_756c_7473 + form as u64);
    let (face, foot, crust) = [
        (0xc9a66b, 0x9a7c51, 0xe3c582),
        (0xb2986d, 0x7b7152, 0xc1b474),
        (0xa89061, 0x666a53, 0x9da66b),
    ][stone];
    b.surface(9);
    let depth = 0.895;
    let key = depth + 0.173;
    // Every visible joint has shared bearings. Varying face setbacks and
    // splayed cuts leave recesses without punching daylight through the arch.
    let cut = |i: usize| {
        let u = 2. * i as f32 / n as f32 - 1.;
        let x = u * (1.12 - 0.12 * u * u);
        let a = x + 0.093 * (x * std::f32::consts::PI).sin();
        let crown = if x.abs() < 0.14 { 0.12 } else { 0. };
        [v(x, 1. - x * x, 0.), v(a, 1.31 + crown - a * a, 0.)]
    };
    for i in 0..n {
        let crown = i == n / 2;
        let lip = d.between(0.026, 0.096);
        let bevel = if !near {
            0.
        } else if crown {
            key - depth
        } else {
            lip
        };
        let tone = if crown {
            0xe3bd6f
        } else {
            tint(face, d.between(0.90, 1.09))
        };
        let ([a, l], [c, r]) = (cut(i), cut(i + 1));
        let offset = Z * depth;
        b.exposure(0.50, wet * 0.35, 0.03);
        b.face(
            &[a - offset, c - offset, c + offset, a + offset],
            &[foot],
            -Y,
        );
        b.exposure(0.04, wet, 0.44);
        b.face(
            &[l - offset, r - offset, r + offset, l + offset],
            &[crust],
            Y,
        );
        for s in [-1., 1.] {
            b.exposure(0.09, wet, 0.04);
            front(&mut b, [a, c, r, l].map(|v| v + s * offset), s, tone, bevel);
        }
    }
    for s in [-1., 1.] {
        // The narrow triangular ledge distributes thrust over the bearing.
        let a = v(s, -0.20, 0.);
        let c = v(0.866 * s, 0.286, 0.);
        let d = v(s, 0.286, 0.);
        let flank = Z * 1.12;
        b.exposure(0.32, wet, 0.12);
        b.face(
            &[a - flank, c - flank, c + flank, a + flank],
            &[foot],
            v(-s, -1., 0.),
        );
        for n in [-flank, flank] {
            b.face(&[a + n, c + n, d + n], &[face], n);
        }
        b.face(&[c - flank, c + flank, d + flank, d - flank], &[crust], Y);
        if near {
            b.block(v(0.924 * s, 0.248, 0.), v(0.152, 0.088, 2.42), crust);
        }
    }
    if near {
        shoe(&mut b, key, cut(n / 2 + 1)[0].x, wet);
    }
    b
}

pub(super) fn inventory() -> Vec<[Packed; 2]> {
    (0..FORMS)
        .map(|k| {
            [true, false].map(|near| {
                let mut b = mesh(k, near);
                let data = std::mem::take(&mut b.detail);
                (b, data)
            })
        })
        .collect()
}
