//! A low deckhouse, tied cargo and coopered water casks. The side passages
//! around the spars stay open from the crew stations to the cabin door.
use super::*;

fn cask(b: &mut Paint, center: Vec3, height: f32, d: &mut Dice) {
    let hoop = 0x444050;
    b.surface(8);
    let wall = [
        (0., 0.366),
        (0.18, 0.415),
        (0.49, 0.458),
        (0.83, 0.41),
        (0.99, 0.363),
    ];
    for j in 0..14 {
        let a = radial(j as f32 * TAU / 14.);
        let c = radial((j + 1) as f32 * TAU / 14.);
        let color = d.pick(&[0x9e603e, 0xad7348, 0xbc7844, 0x995139]);
        for pair in wall.windows(2) {
            let (lo, r) = pair[0];
            let (hi, s) = pair[1];
            let q = center + Y * height * lo;
            let w = center + Y * height * hi;
            b.face(
                &[q + a * r, w + a * s, w + c * s, q + c * r],
                &[
                    tint(color, 0.76),
                    color,
                    tint(color, 0.91),
                    tint(color, 0.74),
                ],
                a + c,
            );
        }
    }
    b.surface(0);
    for (h, r) in [(0.12, 0.42), (0.44, 0.471), (0.77, 0.434), (0.959, 0.39)] {
        let q = center + Y * h * height;
        b.spar(q - Y * 0.029, q + Y * 0.029, r, r, hoop, 14);
    }
    let top = center + Y * (height - 0.02);
    b.spar(top, top + Y * 0.013, 0.366, 0.366, WEATHERED, 14);
    b.spar(
        top + X * 0.179,
        top + X * 0.179 + Y * 0.02,
        0.052,
        0.046,
        TEAK,
        7,
    );
}

fn crate_box(b: &mut Paint, center: Vec3, height: f32, color: u32) {
    b.surface(4);
    b.block(center + Y * height * 0.5, v(0.956, height, 1.022), color);
    for side in [-1., 1.] {
        let beam = center + X * side * 0.493;
        for rise in [0.076, height - 0.076] {
            b.block(beam + Y * rise, v(0.061, 0.122, 1.084), tint(TEAK, 1.07));
        }
        b.beam(
            beam - Z * 0.452 + Y * 0.129,
            beam + Z * 0.452 + Y * (height - 0.129),
            0.075,
            TEAK,
        );
        for end in [-1., 1.] {
            b.block(
                center + v(side * 0.451, height * 0.5, end * 0.489),
                v(0.098, height, 0.102),
                WEATHERED,
            );
        }
    }
    b.surface(0);
    for shift in [-0.307, 0.307] {
        let left = center + v(-0.526, height + 0.014, shift);
        let right = center + v(0.526, height + 0.014, -shift);
        b.beam(left, right, 0.034, LINE);
        for q in [left, right] {
            b.beam(q, q - Y * height, 0.035, LINE);
        }
    }
}

fn cabin(b: &mut Paint) {
    let house = ship::CABIN;
    let q = point(house.center, 0.);
    let (w, l) = (house.half.x, house.half.z);
    let wall = house.top - 0.38;
    b.surface(4);
    b.block(
        q + Y * wall * 0.5,
        v(2. * w - 0.24, wall, 2. * l - 0.23),
        BOTTLE,
    );
    b.block(
        q + Y * 0.117,
        v(2. * w - 0.115, 0.23, 2. * l - 0.11),
        WEATHERED,
    );
    let door = q + Z * (l - 0.103);
    for s in [-1., 1.] {
        b.surface(8);
        b.block(
            door + v(s * 0.277, 0.968, 0.018),
            v(0.534, 1.854, 0.066),
            WOOD,
        );
        b.block(
            door + v(s * 0.601, 0.972, 0.026),
            v(0.114, 1.944, 0.096),
            TEAK,
        );
        b.surface(0);
        b.oval(
            door + v(s * 0.097, 0.979, 0.066),
            v(0.042, 0.041, 0.029),
            GOLD,
            7,
        );
        for y in [0.36, 1.71] {
            b.block(door + v(s * 0.465, y, 0.058), v(0.23, 0.043, 0.025), BRONZE);
        }
        let window = |b: &mut Paint, at: Vec3, out: Vec3| {
            let right = Y.cross(out);
            b.spar(at, at + out * 0.027, 0.309, 0.309, PITCH, 12);
            let lens = at + out * 0.028;
            b.face(
                &[
                    lens - right * 0.219,
                    lens + Y * 0.22,
                    lens + right * 0.219,
                    lens - Y * 0.22,
                ],
                &[JADE, 0x81baaa, BLUE, PITCH],
                out,
            );
            ring(b, lens, right, Y, 0.297, 0.065, 12, TEAK);
            for d in [Y, right] {
                b.beam(lens - d * 0.28, lens + d * 0.28, 0.028, BRONZE);
            }
        };
        window(b, door + X * s * 1.127 + Y * 1.286, Z);
        for t in [-1., 1.] {
            window(b, q + v(s * (w - 0.119), 1.286, t * 0.64), X * s);
        }
        let rear = q - Z * (l - 0.113);
        window(b, rear + X * s * 0.712 + Y * 1.286, -Z);
        for hand in [-1., 1.] {
            let corner = q + v(s * (w - 0.142), 0., hand * (l - 0.138));
            b.spar(corner, corner + Y * wall, 0.119, 0.099, WOOD, 8);
            b.spar(corner + Y * 1.86, corner + Y * 1.934, 0.115, 0.115, GOLD, 8);
        }
        // Cambered roof, overlapping seams and a vermilion fascia.
        let top = q + Y * (house.top - 0.07);
        let run = X * s * w - Y * 0.276;
        let roof = top + run * 0.5;
        b.surface(8);
        b.slab(roof, run, Z * l * 2., Y * 0.114, RED);
        for k in -4..=4 {
            let a = top + v(0., 0.059, k as f32 * 0.364);
            b.beam(a, a + run, 0.021, BRONZE);
        }
        for hand in [-1., 1.] {
            let a = top + Z * hand * (l - 0.056);
            b.face(
                &[a, a - Y * 0.34, a + run],
                &[TEAK, WEATHERED, TEAK],
                Z * hand,
            );
            b.beam(a - Y * 0.063, a + run - Y * 0.063, 0.115, GOLD);
        }
    }
    b.surface(0);
}

pub(super) fn build(b: &mut Paint, d: &mut Dice) {
    cabin(b);
    let [cargo, water] = ship::STORES;
    for i in -1..=1 {
        let a = point(cargo.center, 0.) + Z * i as f32 * 1.126;
        crate_box(
            b,
            a,
            cargo.top - 0.032,
            d.pick(&[0x884e36, 0xa6653b, 0x915435]),
        );
        cask(
            b,
            point(water.center, 0.) + Z * i as f32 * 1.025,
            water.top,
            d,
        );
    }
    let q = point(water.center, 0.);
    for s in [-1., 1.] {
        let a = q + v(s * 0.486, 0.107, 0.);
        b.beam(a - Z * 1.48, a + Z * 1.48, 0.081, WEATHERED);
    }
}
