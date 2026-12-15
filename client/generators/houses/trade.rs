//! Household work determines what opens, projects or needs a support.
//! Stock is part of the static study. It has no independent game state.
use super::kit::Point;
use super::{
    BRASS, CHAR, CUT, HEMP, House, IRON, OAK, PITCH, Trade, front,
    kit::{PLATE, RADIUS as R, TIE},
    mesh::*,
    walls::lime,
};

pub fn shop(b: &mut Mesh, h: House, span: [f32; 2]) {
    let x = (span[0] + span[1]) * 0.5;
    let w = (span[1] - span[0]) * 0.39;
    let [l, r] = [x - w, x + w];
    let lo = 0.89;
    let hi = 2.23;
    let outer = R + 0.52;
    let top = |u: f32, t: f32| [u, hi + 0.079 - t * 0.13, R - 0.044 + t * 0.564];
    let n = [0., 1., 0.23];
    if b.distant {
        lime(b, h, span, [super::walls::SOLE, TIE]);
        b.panel([l, r], [lo, hi], R + 0.011, [0x58402f, CHAR], PLAIN);
        let q = [top(l, 0.), top(r, 0.), top(r, 1.), top(l, 1.)];
        b.face(q, h.paint, n, WOOD);
        b.face(q, wash(h.paint, 0.69), scale(n, -1.), WOOD);
        b.trim(
            [x, hi - 0.068, outer],
            [2. * w + 0.148, 0.088, 0.069],
            PITCH,
            WOOD,
        );
        b.trim(
            [x, lo + 0.031, R + 0.27],
            [2. * w + 0.137, 0.096, 0.075],
            CUT,
            WOOD,
        );
        b.face(
            [[l, lo, R], [r, lo, R], [r, lo, R + 0.3], [l, lo, R + 0.3]],
            OAK,
            Y,
            WOOD,
        );
        return;
    }
    front::opening(b, h, span, [l, r], [lo, hi], R - 0.63);
    // The hinged lower shutter folds out to become the stall board. Set
    // the stock in the recess and keep its front arris close to the wall.
    b.block([x, lo, R - 0.17], [2. * w + 0.12, 0.084, 0.91], OAK, WOOD);
    b.trim(
        [x, lo + 0.031, R + 0.27],
        [2. * w + 0.137, 0.096, 0.075],
        CUT,
        WOOD,
    );
    for i in 0..6 {
        let a = l - 0.047 + (r - l + 0.094) * i as f32 / 6.;
        let c = a + (r - l + 0.094) / 6.;
        let q = [top(a, 0.), top(c, 0.), top(c, 1.), top(a, 1.)];
        let col = wash(h.paint, 0.83 + 0.22 * draw(h.seed, 0x630 + i));
        b.poly(q, [PITCH, PITCH, col, wash(col, 1.08)], n, WOOD);
        b.face(
            q.map(|p| sub(p, scale(Y, 0.043))),
            wash(col, 0.74),
            scale(n, -1.),
            WOOD,
        );
    }
    b.block(
        [x, hi - 0.068, outer],
        [2. * w + 0.148, 0.088, 0.069],
        PITCH,
        WOOD,
    );
    for u in [l - 0.031, r + 0.031] {
        b.trim(
            [u, (lo + hi) * 0.5, R + 0.027],
            [0.087, hi - lo, 0.121],
            PITCH,
            POST,
        );
        b.beam(
            [u, lo - 0.34, R + 0.016],
            [u, lo - 0.026, R + 0.227],
            0.079,
            OAK,
            WOOD,
        );
        b.beam(
            [u, hi - 0.58, R + 0.059],
            [u, hi - 0.081, outer - 0.043],
            0.056,
            CUT,
            WOOD,
        );
        b.beam(top(u, 0.), top(u, 1.), 0.078, OAK, WOOD);
    }
    // A worn edge and a narrow shelf farther back in the opening.
    b.panel(
        [l + 0.163, r - 0.12],
        [lo + 0.044, lo + 0.067],
        R + 0.312,
        [HEMP, CUT],
        WOOD,
    );
    b.trim([x, 1.56, R - 0.511], [w * 2., 0.061, 0.228], OAK, WOOD);
    match h.trade {
        Trade::Fish | Trade::Smoke => {
            let smoked = h.trade == Trade::Smoke;
            b.block(
                [x, lo + 0.079, R - 0.024],
                [1.25, 0.071, 0.48],
                0x675441,
                WOOD,
            );
            for i in -2..=2 {
                let x = x + i as f32 * 0.222;
                fish(b, [x, lo + 0.13, R + 0.03], smoked);
            }
            // The curing rail hangs from both jambs, not the roof in mid-air.
            b.trim(
                [x, hi - 0.127, R - 0.101],
                [2. * w + 0.04, 0.067, 0.092],
                OAK,
                WOOD,
            );
            for i in 0..if smoked { 6 } else { 3 } {
                let u = l + 0.139 + 0.205 * i as f32;
                let tip = hi - 0.473 - draw(h.seed, 154 + i) * 0.19;
                b.stroke(
                    [u, hi - 0.12, R - 0.045],
                    [u, hi - 0.263, R - 0.045],
                    0.016,
                    HEMP,
                    Z,
                    PLAIN,
                );
                let c = if smoked { 0xc4753e } else { 0xa4b3a4 };
                b.poly(
                    [
                        [u, tip, R - 0.063],
                        [u - 0.071, tip + 0.12, R - 0.038],
                        [u, hi - 0.25, R - 0.043],
                        [u + 0.065, tip + 0.109, R - 0.081],
                    ],
                    [OAK, c, 0x636c61, wash(c, 0.6)],
                    Z,
                    PLAIN,
                );
            }
        }
        Trade::Sail => {
            for i in 0..4 {
                let y = 0.98 + 0.104 * i as f32;
                let c = [0xb75f3b, 0x446961, 0xd7b47a, 0xe7cc96][i];
                b.block(
                    [x - 0.124 + i as f32 * 0.023, y, R - 0.088],
                    [0.828, 0.098, 0.51],
                    c,
                    CLOTH,
                );
                b.panel(
                    [x - 0.37, x - 0.323],
                    [y - 0.05, y + 0.05],
                    R + 0.171,
                    [PITCH, HEMP],
                    CLOTH,
                );
            }
            hanging(b, x + 0.453, 0.29, R - 0.15, hi, 0.91);
        }
        Trade::Cooper => {
            tub(b, x - 0.235, lo + 0.042, R - 0.056, 0.291);
            tub(b, x + 0.318, lo + 0.042, R + 0.085, 0.164);
        }
        Trade::Inn => {
            for i in 0..4 {
                let u = l + 0.219 + i as f32 * 0.295;
                let scale = 0.105 + draw(h.seed, 0x730 + i) * 0.043;
                crock(
                    b,
                    u,
                    lo + 0.044,
                    R + 0.05,
                    scale,
                    if i == 0 { 0x347571 } else { 0xa95333 },
                );
            }
        }
        _ => unreachable!(),
    }
}

fn fish(b: &mut Mesh, [x, y, z]: Point, smoked: bool) {
    let silver = if smoked { 0xe3a95f } else { 0xc4cfb5 };
    let blue = if smoked { 0x78452e } else { 0x395969 };
    let head = [x, y + 0.051, z + 0.171];
    let tail = [x - 0.048, y + 0.038, z - 0.154];
    let back = [x, y + 0.119, z + 0.041];
    for s in [-1., 1.] {
        let a = [x + s * 0.069, y + 0.023, z + 0.029];
        let flank = scale(X, s);
        b.poly([head, a, back], [silver, silver, blue], flank, PLAIN);
        b.poly([a, tail, back], [silver, blue, blue], flank, PLAIN);
        b.poly(
            [head, a, [x, y - 0.017, z]],
            [silver, blue, 0x6e5941],
            flank,
            PLAIN,
        );
        b.poly(
            [a, tail, [x, y - 0.017, z]],
            [silver, blue, 0x6e5941],
            flank,
            PLAIN,
        );
    }
    b.face(
        [
            tail,
            [x - 0.126, y + 0.018, z - 0.235],
            [x + 0.018, y + 0.018, z - 0.233],
        ],
        blue,
        Y,
        PLAIN,
    );
}

fn tub(b: &mut Mesh, x: f32, y: f32, z: f32, r: f32) {
    let at = |i: i32, t: f32, w: f32| {
        let a = i as f32 * std::f32::consts::TAU / 10.;
        [x + w * r * a.sin(), y + t * r * 1.43, z + w * r * a.cos()]
    };
    for i in 0..10 {
        let a = at(i, 0., 0.78);
        let n = sub(a, [x, y, z]);
        let c = wash(CUT, 0.81 + 0.13 * (i % 3) as f32);
        b.poly(
            [a, at(i + 1, 0., 0.78), at(i + 1, 1., 1.), at(i, 1., 1.)],
            [PITCH, OAK, c, wash(c, 1.14)],
            n,
            POST,
        );
        b.face(
            [at(i, 1., 1.), at(i + 1, 1., 1.), [x, y + r * 1.43, z]],
            CHAR,
            Y,
            END,
        );
        for t in [0.19, 0.81] {
            let radius = 0.81 + t * 0.22;
            b.face(
                [
                    at(i, t, radius),
                    at(i + 1, t, radius),
                    at(i + 1, t + 0.10, radius + 0.022),
                    at(i, t + 0.10, radius + 0.022),
                ],
                IRON,
                n,
                PLAIN,
            );
        }
    }
}

fn crock(b: &mut Mesh, x: f32, y: f32, z: f32, r: f32, c: u32) {
    let ring = |i: i32, t: f32, w: f32| {
        let a = i as f32 * std::f32::consts::TAU / 7.;
        [x + w * r * a.sin(), y + t * r, z + w * r * a.cos()]
    };
    for i in 0..7 {
        let n = sub(ring(i, 0., 1.), [x, y, z]);
        for (a, u, bottom, top) in [
            (0., 1.28, 0.73, 1.),
            (1.28, 1.71, 1., 0.49),
            (1.71, 2., 0.49, 0.53),
        ] {
            b.poly(
                [
                    ring(i, a, bottom),
                    ring(i + 1, a, bottom),
                    ring(i + 1, u, top),
                    ring(i, u, top),
                ],
                [wash(c, 0.66), wash(c, 0.89), c, wash(c, 1.19)],
                n,
                PLAIN,
            );
        }
        b.face(
            [ring(i, 2., 0.53), ring(i + 1, 2., 0.53), [x, y + 2. * r, z]],
            CHAR,
            Y,
            PLAIN,
        );
    }
}

pub fn loft(b: &mut Mesh, h: House, [l, r]: [f32; 2]) {
    let x = if h.trade == Trade::Inn { 0.37 } else { -0.622 };
    let w = if h.trade == Trade::Inn { 1.246 } else { 0.661 };
    // A deep upper hatch with a projected sill, cheeks and brackets carried
    // by the principal posts. Deck boards do not run through the opening.
    let z = R + 0.229;
    let lo = TIE + 0.14;
    let hi = PLATE - 0.13;
    lime(b, h, [l, r], [TIE, PLATE]);
    b.panel(
        [l, r],
        [TIE + 0.02, PLATE - 0.02],
        z - 0.052,
        [
            if h.trade == Trade::Inn && b.distant {
                h.paint
            } else {
                OAK
            },
            PITCH,
        ],
        WOOD,
    );
    for i in 0..if b.distant { 0 } else { 7 } {
        let y = TIE + 0.032 + i as f32 * 0.166;
        let c = wash(
            if h.trade == Trade::Inn { h.paint } else { OAK },
            0.82 + draw(h.seed, 447 + i) * 0.37,
        );
        for [u, v] in [[l, x - w], [x + w, r]] {
            b.panel([u, v], [y, y + 0.158], z, [c, wash(c, 0.67)], WOOD);
        }
    }
    b.panel(
        [x - w, x + w],
        [lo, hi],
        z - 0.031,
        [0x382921, 0x172125],
        PLAIN,
    );
    for (u, k) in [(l, 1.), (r, -1.)] {
        b.face(
            [[u, TIE, R], [u, TIE, z], [u, PLATE, z], [u, PLATE, R]],
            PITCH,
            scale(X, -k),
            POST,
        );
        if !b.distant {
            b.beam(
                [u + k * 0.079, TIE + 0.06, R + 0.061],
                [u + k * 0.079, TIE + 0.06, z + 0.042],
                0.118,
                OAK,
                WOOD,
            );
        }
    }
    b.block(
        [(l + r) * 0.5, lo - 0.067, R + 0.136],
        [r - l, 0.14, 0.366],
        PITCH,
        WOOD,
    );
    if b.distant {
        if h.trade == Trade::Inn {
            b.panel(
                [x - w, x + w],
                [lo + 0.055, hi - 0.07],
                z,
                [0x303f41, 0x738581],
                PLAIN,
            );
        } else if h.trade != Trade::Sail {
            b.block(
                [x - 0.21, hi + 0.01, z + 0.134],
                [0.113, 0.113, 0.45],
                OAK,
                WOOD,
            );
        }
        return;
    }
    for u in [x - w, x + w] {
        b.trim(
            [u, (lo + hi) * 0.5, z - 0.013],
            [0.096, hi - lo, 0.146],
            CUT,
            POST,
        );
    }
    b.trim([x, hi, z - 0.011], [w * 2. + 0.16, 0.088, 0.125], OAK, WOOD);
    if h.trade == Trade::Inn {
        for i in -3..=3 {
            let u = x + 0.331 * i as f32;
            b.panel(
                [u - 0.134, u + 0.134],
                [lo + 0.065, hi - 0.065],
                z - 0.015,
                [GLAZE, 0x8f9b8c],
                PLAIN,
            );
        }
        b.trim(
            [x, (hi + lo) * 0.5, z + 0.015],
            [2. * w, 0.042, 0.092],
            PITCH,
            WOOD,
        );
        return;
    }
    // A hatch door slid aside on its track.
    let shutter = x + w * 0.57;
    for j in 0..4 {
        let u = shutter - 0.221 + 0.119 * j as f32;
        b.panel(
            [u, u + 0.112],
            [lo, hi],
            z + 0.014,
            [h.paint, wash(h.paint, 0.74)],
            POST,
        );
    }
    b.stroke(
        [shutter - 0.19, lo + 0.086, z + 0.02],
        [shutter + 0.22, hi - 0.085, z + 0.02],
        0.082,
        PITCH,
        Z,
        WOOD,
    );
    if h.trade == Trade::Sail {
        hanging(b, x - 0.12, 0.719, z + 0.104, hi, 0.847);
    } else {
        let pivot = [x - 0.21, hi + 0.01, z - 0.091];
        let tip = add(pivot, [0., 0., 0.45]);
        b.beam(pivot, tip, 0.113, OAK, WOOD);
        b.beam(
            sub(pivot, [0., 0.289, 0.]),
            sub(tip, [0., 0., 0.067]),
            0.063,
            OAK,
            WOOD,
        );
        let end = add(tip, [0., -0.164, -0.063]);
        b.block(end, [0.126, 0.233, 0.109], BRASS, PLAIN);
        b.stroke(end, sub(end, [0., 0.823, 0.]), 0.034, HEMP, Z, PLAIN);
        if h.trade == Trade::NetLoft {
            net(b, x, z + 0.081);
        } else {
            // Loaded sling tucked above the mill door.
            let x = x - 0.21;
            let y = lo + 0.11;
            let z = end[2];
            b.poly(
                [
                    [x - 0.213, y, z],
                    [x + 0.191, y, z],
                    [x + 0.103, y + 0.39, z],
                    [x - 0.111, y + 0.39, z],
                ],
                [0x8b6846, 0xb49162, 0xdab675, 0xffdfa1],
                Z,
                CLOTH,
            );
            for k in [-1., 1.] {
                b.stroke([x + k * 0.153, y, z + 0.009], end, 0.024, HEMP, Z, PLAIN);
            }
        }
    }
}

const GLAZE: u32 = 0x41585c;

fn hanging(b: &mut Mesh, x: f32, w: f32, z: f32, top: f32, length: f32) {
    let p = |i: i32, t: f32| {
        let u = i as f32 / 8.;
        [
            x + (u - 0.5) * w,
            top - t * length * (0.95 + u * 0.07),
            z + 0.041 * (i % 2) as f32 + 0.06 * t * t,
        ]
    };
    b.beam(
        [x - w * 0.57, top, z],
        [x + w * 0.57, top, z],
        0.051,
        OAK,
        WOOD,
    );
    for i in 0..8 {
        for (a, c, color) in [
            (0., 0.81, 0xe2c084),
            (0.81, 0.88, 0x9c4734),
            (0.88, 1., 0xc9a972),
        ] {
            let tint = if i % 2 == 0 { wash(color, 0.71) } else { color };
            b.poly(
                [p(i, a), p(i + 1, a), p(i + 1, c), p(i, c)],
                [wash(tint, 0.85), wash(color, 0.84), color, tint],
                Z,
                CLOTH,
            );
        }
    }
}

fn net(b: &mut Mesh, x: f32, z: f32) {
    // A drying net sags between two real pegs. Both diagonal twines follow
    // the same surface so every intersection and cork stays on the line.
    let at = |u: f32, t: f32| {
        let bow = 4. * u * (1. - u);
        [
            x + (u - 0.5) * (1.54 - 0.14 * t),
            3.29 - 0.162 * bow - t * (0.611 + 0.14 * u),
            z + 0.036 * bow + 0.071 * t,
        ]
    };
    for u in [0., 1.] {
        let peg = at(u, 0.);
        b.beam(
            sub(peg, [0., 0., 0.16]),
            add(peg, [0., 0., 0.046]),
            0.069,
            CUT,
            WOOD,
        );
    }
    for i in 0..9 {
        let u = i as f32 / 9.;
        let v = (i + 1) as f32 / 9.;
        b.stroke(at(u, 0.), at(v, 0.), 0.025, HEMP, Z, PLAIN);
        b.stroke(at(u, 1.), at(v, 1.), 0.024, 0x665947, Z, PLAIN);
        if i % 2 == 0 {
            let p = at((u + v) * 0.5, 0.);
            b.block(
                p,
                [0.085, 0.121, 0.069],
                if i == 2 { 0xb75538 } else { 0xd9b584 },
                WOOD,
            );
        }
        for row in 0..3 {
            let a = row as f32 / 3.;
            let c = (row + 1) as f32 / 3.;
            b.stroke(at(u, a), at(v, c), 0.015, 0x978059, Z, PLAIN);
            b.stroke(at(v, a), at(u, c), 0.015, 0x786d56, Z, PLAIN);
        }
    }
}
