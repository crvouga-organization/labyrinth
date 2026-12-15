//! The open six-jaw cradle takes the current treasure. Across the aisle
//! reclaimed pieces sit on individual bronze feet above the ship's tally.
use super::*;
use format::{SHELF, TALLY, TROPHIES, mount};

fn cradle(b: &mut Paint) {
    let hub = point(ship::SOCKET, 0.);
    let lip = harbor::LIP;
    b.profile(
        hub,
        &[
            (0., 0.467, PITCH),
            (0.036, 0.47, BRONZE),
            (0.054, 0.457, GOLD),
            (0.074, 0.428, BRONZE),
            (0.09, 0.371, BOTTLE),
            (lip, 0.359, BOTTLE),
        ],
        24,
    );
    let seat = hub + Y * (lip + 0.002);
    b.band(seat, X, -Z, 0.247, 0.266, 0., TAU, GOLD);
    for i in 0..6 {
        let u = radial(i as f32 * TAU / 6.);
        let across = u.cross(Y);
        let toe = hub + u * 0.412;
        let jaw = hub + Y * 0.262 + u * 0.376;
        b.beam(toe, jaw, 0.079, BOTTLE);
        b.beam(toe + u * 0.037, jaw + u * 0.039, 0.023, GOLD);
        b.oval(jaw, Vec3::splat(0.051), GOLD, 8);
        b.face(
            &[
                seat + u * 0.041,
                seat + u * 0.15 + across * 0.038,
                seat + u * 0.228,
                seat + u * 0.15 - across * 0.038,
            ],
            &[BRONZE, IVORY, GOLD, GOLD],
            Y,
        );
        // The metalwork above the lip leaves room for the real cargo cage.
        assert!((jaw - hub).dot(u) - 0.051 > harbor::RADIUS);
    }
}

pub(super) fn build(b: &mut Paint) {
    cradle(b);
    let gallery = ship::GALLERY;
    let q = point(gallery.center, 0.);
    let (depth, half, top) = (gallery.half.x, gallery.half.z, gallery.top);
    b.surface(8);
    b.block(q + Y * 0.333, v(0.698, 0.666, 2. * half - 0.076), BOTTLE);
    b.block(q + Y * 0.092, v(0.726, 0.184, 2. * half), WOOD);
    b.block(q + Y * 0.657, v(2. * depth, 0.094, 2. * half), TEAK);
    b.block(
        q + Y * (top - 0.038),
        v(2. * depth, 0.076, 2. * half),
        0x8d4533,
    );
    b.block(q - X * 0.342 + Y * 1.079, v(0.055, 0.817, 2. * half), PITCH);
    b.surface(0);
    for (y, color) in [(0.205, BRONZE), (0.61, GOLD), (top - 0.084, GOLD)] {
        b.block(q + Y * y, v(2. * depth, 0.032, 2. * half), color);
    }
    let plaque = q + v(depth - 0.018, TALLY, 0.);
    b.block(plaque, v(0.037, 0.275, 1.494), BRONZE);
    b.block(plaque + X * 0.019, v(0.007, 0.231, 1.446), PITCH);
    for s in [-1., 1.] {
        for j in 0..5 {
            let center = q + v(0.35, TALLY, s * (0.89 + 0.204 * j as f32));
            b.face(
                &[
                    center - Z * 0.089,
                    center + Y * 0.115,
                    center + Z * 0.089,
                    center - Y * 0.115,
                ],
                &[BRONZE, GOLD, IVORY, BRONZE],
                X,
            );
        }
    }
    for i in 0..=TROPHIES {
        let post = q + v(0.287, 0.701, (i as f32 - 2.) * 0.926);
        b.spar(post, post + Y * 0.786, 0.039, 0.046, WEATHERED, 7);
        for h in [0.021, 0.676] {
            b.spar(post + Y * h, post + Y * (h + 0.061), 0.059, 0.059, GOLD, 8);
        }
    }
    for i in 0..TROPHIES {
        let mount = point(mount(i), SHELF);
        b.spar(mount - Y * 0.066, mount, 0.269, 0.236, BRONZE, 14);
        b.band(mount + Y * 0.001, X, -Z, 0.191, 0.23, 0., TAU, GOLD);
        let back = mount + v(-0.31, 0.334, 0.);
        b.band(back, Y, Z, 0.286, 0.305, 0., TAU, 0x985d42);
        for j in 0..7 {
            let arc = PI * j as f32 / 6.;
            let spoke = Y * arc.sin() + Z * arc.cos();
            b.beam(back + spoke * 0.29, back + spoke * 0.351, 0.016, BRONZE);
        }
    }
}

pub(super) fn seal(b: &mut Paint, station: usize) {
    let enamel = [0x316e73, 0xbf4d31, 0x375892, 0x794363, 0x63803d, 0xb17933][station];
    b.spar(-X * 0.017, Vec3::ZERO, 0.084, 0.077, GOLD, 12);
    b.spar(Vec3::ZERO, X * 0.009, 0.066, 0.066, enamel, 12);
    let q = X * 0.01;
    for k in 0..station + 3 {
        let angle = k as f32 * TAU / (station + 3) as f32;
        let tip = Y * angle.cos() + Z * angle.sin();
        let side = X.cross(tip);
        b.face(
            &[
                q,
                q + tip * 0.029 - side * 0.011,
                q + tip * 0.059,
                q + tip * 0.029 + side * 0.011,
            ],
            &[GOLD, IVORY, GOLD, IVORY],
            X,
        );
    }
}

// Inlaid strokes, in hundredths of a metre. Viewed from the gangway,
// positive survey Z runs left to right along the front of the plaque.
pub(super) fn numeral(b: &mut Paint, digit: usize) {
    let stroke: &[(i8, i8)] = match digit {
        0 => &[
            (-4, -5),
            (-4, 5),
            (-2, 8),
            (2, 8),
            (4, 5),
            (4, -5),
            (2, -8),
            (-2, -8),
            (-4, -5),
        ],
        1 => &[(-3, 5), (0, 8), (0, -8), (-3, -8), (3, -8)],
        2 => &[
            (-4, 5),
            (-2, 8),
            (2, 8),
            (4, 5),
            (4, 2),
            (-4, -7),
            (-4, -8),
            (4, -8),
            (4, -6),
        ],
        3 => &[
            (-4, 6),
            (-2, 8),
            (2, 8),
            (4, 5),
            (3, 2),
            (0, 0),
            (3, -1),
            (4, -5),
            (2, -8),
            (-2, -8),
            (-4, -6),
        ],
        4 => &[(2, -8), (2, 8), (-4, -2), (5, -2)],
        5 => &[
            (4, 8),
            (-3, 8),
            (-4, 1),
            (1, 2),
            (4, -1),
            (4, -5),
            (2, -8),
            (-2, -8),
            (-4, -6),
        ],
        6 => &[
            (3, 8),
            (0, 7),
            (-4, 2),
            (-4, -5),
            (-2, -8),
            (2, -8),
            (4, -5),
            (4, -2),
            (2, 1),
            (-1, 1),
            (-4, -2),
        ],
        7 => &[(-4, 5), (-4, 8), (4, 8), (-2, -8)],
        8 => &[
            (-4, 5),
            (-2, 8),
            (2, 8),
            (4, 5),
            (4, 3),
            (-4, -3),
            (-4, -5),
            (-2, -8),
            (2, -8),
            (4, -5),
            (4, -3),
            (-4, 3),
            (-4, 5),
        ],
        _ => &[
            (-3, -8),
            (0, -7),
            (4, -2),
            (4, 5),
            (2, 8),
            (-2, 8),
            (-4, 5),
            (-4, 2),
            (-2, -1),
            (1, -1),
            (4, 2),
        ],
    };
    let mark = |(x, y): (i8, i8)| v(0., y as f32 * 0.01, x as f32 * 0.01);
    for pair in stroke.windows(2) {
        b.beam(mark(pair[0]), mark(pair[1]), 0.018, IVORY);
    }
}
