use super::*;
use ship::{DRAFT, HALF, RAIL, RAIL_TOP, STATIONS};

const KEEL: f32 = harbor::SEA - harbor::DECK - DRAFT;

// At the turn of the bilge the bottom sweeps both up and in. Above the
// sole, the rail follows the very stations used to close the deck floor.
fn skin((z, beam): (f32, f32), s: f32, level: usize) -> Vec3 {
    let sheer = 0.24 + 0.18 * (z / HALF.z).powi(4);
    let (height, span, length) = [
        (KEEL, 0.035, 0.86),
        (-1.71, 0.51, 0.90),
        (-1.27, 0.815, 0.944),
        (-0.89, 0.935, 0.966),
        (-0.69, 0.973, 0.983),
        (-0.44, 0.986, 0.995),
        (-0.374, 0.994, 0.997),
        (-0.12, 1., 1.),
        (-0.04, 1., 1.),
        (sheer, 1., 1.),
    ][level];
    v(s * span * beam, height, z * length)
}

fn shell(b: &mut Paint, d: &mut Dice) {
    let colors = [
        0x3c2422, 0x6c3623, 0x974b27, 0x956443, BOTTLE, IVORY, BLUE, GOLD, BOTTLE,
    ];
    for pair in STATIONS.windows(2) {
        let (a, c) = (pair[0], pair[1]);
        b.surface(0);
        b.face(
            &[
                skin(a, -1., 0),
                skin(a, 1., 0),
                skin(c, 1., 0),
                skin(c, -1., 0),
            ],
            &[PITCH],
            -Y,
        );
        b.face(
            &[
                v(-a.1, -0.027, a.0),
                v(a.1, -0.027, a.0),
                v(c.1, -0.027, c.0),
                v(-c.1, -0.027, c.0),
            ],
            &[PITCH],
            Y,
        );
        for side in [-1., 1.] {
            b.surface(8);
            for (i, &color) in colors.iter().enumerate() {
                let paint = tint(color, d.between(0.94, 1.04));
                b.exposure(0.26, if i < 5 { 0.92 } else { 0.26 }, 0.13);
                b.face(
                    &[
                        skin(a, side, i),
                        skin(a, side, i + 1),
                        skin(c, side, i + 1),
                        skin(c, side, i),
                    ],
                    &[
                        tint(paint, 0.82),
                        paint,
                        tint(paint, 1.02),
                        tint(paint, 0.85),
                    ],
                    X * side,
                );
            }
        }
    }
    // The transom closes the hull. Only the upper deck of the bow opens.
    b.surface(4);
    for sign in [-1., 1.] {
        let station = if sign < 0. {
            STATIONS[0]
        } else {
            STATIONS[STATIONS.len() - 1]
        };
        for (i, &color) in colors.iter().enumerate() {
            let top = |s| {
                let q = skin(station, s, i + 1);
                if i == 8 && sign > 0. {
                    v(q.x, -0.026, q.z)
                } else {
                    q
                }
            };
            b.face(
                &[
                    skin(station, -1., i),
                    skin(station, 1., i),
                    top(1.),
                    top(-1.),
                ],
                &[color],
                Z * sign,
            );
        }
    }
}

fn planking(b: &mut Paint, d: &mut Dice) {
    b.surface(4);
    for row in 0..84 {
        let lo = -HALF.z + row as f32 * 0.25;
        let hi = lo + if row == 83 { 0.16 } else { 0.244 };
        let (a, c) = (ship::beam(lo) - 0.025, ship::beam(hi) - 0.025);
        let wood = tint(0xc58a58, d.between(0.84, 1.08));
        for side in [-1., 1.] {
            let edge = tint(wood, d.between(0.69, 0.83));
            b.exposure(0.16, 0.26, 0.36);
            b.face(
                &[
                    v(0., 0., lo),
                    v(a * side, 0., lo),
                    v(c * side, 0., hi),
                    v(0., 0., hi),
                ],
                &[wood, edge, edge, tint(wood, 1.04)],
                Y,
            );
            let q = v(side * (a - 0.255), 0.002, lo + 0.119);
            b.face(
                &[q - X * 0.021, q + Z * 0.018, q + X * 0.021, q - Z * 0.018],
                &[PITCH],
                Y,
            );
            let mark = v(
                d.between(0.34, 0.63) * side * a,
                0.002,
                lo + d.between(0.035, 0.2),
            );
            b.face(
                &[
                    mark - X * 0.24,
                    mark + Z * 0.018,
                    mark + X * d.between(0.21, 0.43),
                ],
                &[wood, tint(wood, 0.7), wood],
                Y,
            );
        }
    }
}

fn post(b: &mut Paint, q: Vec3) {
    b.surface(8);
    b.spar(q, q + Y * 0.89, 0.077, 0.06, WOOD, 6);
    b.surface(0);
    for y in [0.34, 0.78] {
        b.spar(q + Y * y, q + Y * (y + 0.055), 0.079, 0.076, BRONZE, 6);
    }
}

fn waist(b: &mut Paint, a: Vec3, c: Vec3, inside: Vec3) {
    let line = (c - a) * v(1., 0., 1.);
    let normal = inside.normalize();
    let from = a * v(1., 0., 1.) + normal * (RAIL * 0.5);
    let to = from + line;
    b.surface(8);
    let fa = from + Y * a.y;
    let fc = to + Y * c.y;
    let inset = normal * (RAIL * 0.5);
    b.face(
        &[from + inset, to + inset, fc + inset, fa + inset],
        &[PITCH, PITCH, BLUE, BOTTLE],
        normal,
    );
    b.beam(fa, fc, RAIL, 0x93472e);
    b.beam(fa + inset, fc + inset, 0.021, GOLD);
    let high = Y * (RAIL_TOP - 0.054);
    b.beam(from + high, to + high, 0.108, TEAK);
    b.beam(
        from + high - inset * 0.67,
        to + high - inset * 0.67,
        0.045,
        IVORY,
    );
    let n = (line.length() / 1.45).ceil() as usize;
    for j in 0..n {
        let q = from + line * (j as f32 / n as f32);
        post(b, q);
        rope(
            b,
            q + Y * 0.656,
            q + line / n as f32 + Y * 0.656,
            0.051,
            0.032,
            LINE,
        );
    }
}

pub(super) fn build(b: &mut Paint, d: &mut Dice) {
    shell(b, d);
    planking(b, d);
    for s in [-1., 1.] {
        for pair in STATIONS.windows(2) {
            waist(b, skin(pair[0], s, 9), skin(pair[1], s, 9), -X * s);
        }
        let end = v(s * (ship::GANGWAY_HALF + RAIL * 0.5), 0., HALF.z - 0.08);
        post(b, end);
        // Flared copper chocks and ivory cheeks frame the launch crossing.
        b.spar(end + Y * 0.77, end + Y * 0.947, 0.083, 0.092, GOLD, 8);
        for (z, r) in [(-5.6, 0.18), (0.4, 0.15), (7.1, 0.13)] {
            let cheek = v(s * (ship::beam(z) + 0.044), 0.022, z);
            b.spar(cheek, cheek - X * s * 0.082, r, r, PITCH, 12);
            ring(b, cheek + X * s * 0.004, Y, Z, r, 0.033, 12, GOLD);
        }
    }
    waist(b, skin(STATIONS[0], -1., 9), skin(STATIONS[0], 1., 9), Z);
    // Last plank lands exactly at the stern face. No raised sill at the seam.
    b.surface(0);
    b.block(
        v(0., -0.014, HALF.z - 0.045),
        v(2. * ship::GANGWAY_HALF, 0.028, 0.09),
        BRONZE,
    );
}
