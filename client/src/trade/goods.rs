//! A merchant's case has four stacks in each of two rows. Take the top
//! parcel first. The slot to the right stays open after the last sale.
use super::*;
use wire::commerce::Economy;

const BRASS: u32 = 0xe2ac57;
const TAR: u32 = 0x433037;
const BOX: Vec3 = v(0.353, 0., 0.027);
pub(super) const IMPACT: Vec3 = v(BOX.x, 0.097, -BOX.z);

pub(super) fn slot(i: u8) -> Transform {
    let x = -0.332 + f32::from(i % 4) * 0.16;
    let z = if i % 8 < 4 { -0.083 } else { 0.083 };
    let y = f32::from(i / 8) * 0.102;
    Transform::from_xyz(x, y, -z)
        .with_rotation(Quat::from_rotation_y(0.049 * (f32::from(i) * 2.4).sin()))
}

fn foot(station: &Station, x: f32, z: f32) -> Vec3 {
    let table = station.seller * station.rack;
    let q = table.transform_point(v(x, 0., -z));
    let support = if station.port.hull.is_some() {
        0.
    } else {
        port::floor(station.seed, p(q.x, -q.z))
    };
    v(x, support - q.y - 0.008, z)
}

fn pannier(b: &mut Paint, trim: u32) {
    // The rounded carrying frame hangs from the two top battens.
    b.block(-Y * 0.182, v(0.86, 0.26, 0.355), 0x663e2e);
    for side in [-1., 1.] {
        for i in -5..=5 {
            let x = i as f32 * 0.077;
            let a = v(x, -0.312, 0.185 * side);
            b.beam(a, a + Y * 0.255, 0.021, 0xd49b52);
        }
        for j in 0..7 {
            let y = -0.289 + j as f32 * 0.035;
            let reed = [0xb4723c, 0xe1a862, 0xbd8745][j % 3];
            b.block(v(0., y, side * 0.18), v(0.85, 0.022, 0.022), reed);
            b.block(v(side * 0.43, y, 0.), v(0.025, 0.022, 0.36), reed);
        }
        let x = side * 0.241;
        let shoulder = v(x, -0.23, -0.305);
        b.beam(v(x, -0.024, -0.18), shoulder, 0.037, TAR);
        b.beam(shoulder, v(x, -0.326, -0.17), 0.037, 0x8b4f30);
        b.block(shoulder - Z * 0.018, v(0.046, 0.04, 0.014), BRASS);
    }
    let roll = v(0., -0.27, 0.23);
    b.spar(roll - X * 0.36, roll + X * 0.36, 0.067, 0.059, trim, 9);
    for x in [-0.24, 0.24] {
        let strap = roll + X * x;
        b.spar(strap - X * 0.018, strap + X * 0.018, 0.071, 0.071, TAR, 9);
    }
}

pub(super) fn rack(station: &Station, palette: [u32; 3]) -> Paint {
    let [dye, linen, dark] = palette;
    let mut b = Paint::default();
    let mobile = station.port.channel == Channel::Rover;
    b.surface(4);
    for x in [-0.382, 0.382] {
        let inset = if station.port.hull.is_some() {
            0.089
        } else {
            0.139
        };
        for z in [-inset, inset] {
            let lo = foot(station, x, z);
            let hi = v(x, -0.041, if mobile { -z } else { z });
            b.beam(lo, hi, if mobile { 0.032 } else { 0.053 }, 0x82462c);
        }
        b.block(v(x, -0.09, 0.), v(0.061, 0.073, 0.418), dark);
    }
    for i in 0..4 {
        b.block(
            v(0., -0.029, i as f32 * 0.108 - 0.162),
            v(0.974, 0.05, 0.105),
            [0xad683d, 0xc17c51, 0xa76442, 0xbe7744][i],
        );
    }
    b.surface(0);
    if mobile {
        pannier(&mut b, dye);
    } else {
        b.block(v(0., -0.136, 0.145), v(0.77, 0.152, 0.042), dark);
        // A stitched valance hangs free of the shelf and the buyer's feet.
        for i in 0..9 {
            let q = v(i as f32 * 0.103 - 0.412, -0.045, 0.209);
            let color = if i % 3 == 1 { linen } else { dye };
            b.face(
                &[
                    q - X * 0.051,
                    q + X * 0.051,
                    q + v(0.051, -0.14, 0.009),
                    q + v(0., -0.185, 0.019),
                    q + v(-0.051, -0.14, 0.009),
                ],
                &[color, color, tint(color, 0.8), color],
                Z,
            );
        }
    }
    b.block(-X * 0.092 - Y * 0.002, v(0.671, 0.004, 0.362), linen);
    for z in [-0.19, 0.19] {
        b.block(v(-0.091, 0.022, z), v(0.692, 0.05, 0.019), 0xba7648);
    }
    for x in [-0.428, 0.246] {
        b.block(v(x, 0.024, 0.), v(0.019, 0.053, 0.361), 0xe2a463);
    }
    // A dark slit between two hinged leaves receives the falling coin.
    b.block(BOX + Y * 0.061, v(0.181, 0.13, 0.284), dark);
    for sign in [-1., 1.] {
        b.block(BOX + v(0., 0.139, sign * 0.076), v(0.19, 0.026, 0.132), dye);
        let band = BOX + X * sign * 0.069;
        b.block(band + Y * 0.155, v(0.014, 0.011, 0.287), BRASS);
        b.block(band + v(0., 0.08, 0.145), v(0.014, 0.157, 0.009), BRASS);
    }
    b.block(BOX + v(0., 0.071, 0.146), v(0.046, 0.054, 0.012), BRASS);
    b.block(BOX + v(0., 0.07, 0.153), v(0.009, 0.024, 0.004), TAR);
    b
}

pub(super) fn coin() -> Paint {
    let mut b = Paint::default();
    b.spar(-Z * 0.004, Z * 0.004, 0.026, 0.026, BRASS, 10);
    b.spar(Z * 0.004, Z * 0.006, 0.017, 0.016, 0xffdb87, 8);
    b
}

pub(super) fn falling(age: f32) -> Vec3 {
    v(IMPACT.x, 0.292 - 4.905 * age * age, IMPACT.z)
}

pub(super) fn payment(age: f32) -> Option<Transform> {
    (age < PAYMENT_SECONDS).then(|| Transform::from_translation(falling(age)))
}

pub(super) fn parcel(port: &Port, palette: [u32; 3]) -> Paint {
    let mut b = Paint::default();
    let [dye, linen, _] = palette;
    b.block(Y * 0.034, v(0.137, 0.068, 0.132), 0xd69e67);
    let top = Y * 0.068;
    if port.channel == Channel::Boat || port.abandoned {
        for x in [-0.031, 0.031] {
            let q = top + X * x;
            b.spar(q, q + Y * 0.021, 0.031, 0.027, 0xffd390, 7);
        }
    } else {
        match port.economy {
            Economy::Fishing => {
                b.oval(top + Y * 0.009, v(0.057, 0.018, 0.027), 0x91bcbf, 6);
                b.face(
                    &[
                        top + v(-0.024, 0.021, 0.),
                        top + v(-0.066, 0.021, -0.029),
                        top + v(-0.066, 0.021, 0.029),
                    ],
                    &[0x546e8a],
                    Y,
                );
            }
            Economy::Farming => b.spar(top, top + Y * 0.021, 0.058, 0.053, 0xe9b564, 9),
            Economy::Mixed => b.oval(top, v(0.06, 0.026, 0.058), 0xe19743, 7),
        }
    }
    for x in [-0.069, 0.069] {
        b.block(v(x, 0.035, 0.), v(0.005, 0.067, 0.13), linen);
    }
    for z in [-0.067, 0.067] {
        b.block(v(0., 0.034, z), v(0.017, 0.068, 0.005), dye);
    }
    for sign in [-1., 1.] {
        b.beam(
            v(0., 0.068, sign * 0.067),
            v(0., 0.096, sign * 0.011),
            0.009,
            dye,
        );
    }
    b.block(v(0., 0.096, 0.), v(0.024, 0.01, 0.021), BRASS);
    b
}
