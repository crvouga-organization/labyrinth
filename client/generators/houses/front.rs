//! Cut real reveals. Doors, sashes and the open work bay share the same
//! backset and wall thickness. The closed door remains on the approach axis.
use super::{
    BRASS, CHAR, CUT, GLASS, House, IRON, OAK, PITCH, Trade,
    kit::{JAMB, RADIUS as R, TIE},
    mesh::*,
    quaternius,
    walls::{SOLE, lime},
};

const LEAF: f32 = R - 0.13;
const OPEN: f32 = 0.566;

pub fn entrance(b: &mut Mesh, h: House) {
    let top = 2.118;
    let arch = matches!(h.trade, Trade::Inn | Trade::Mill | Trade::Home);
    let paint = if h.trade == Trade::Mill {
        0x6a4736
    } else {
        h.paint
    };
    if b.distant {
        b.panel(
            [-JAMB, JAMB],
            [0., TIE],
            R + 0.065,
            [PITCH, if arch { 0xc2a280 } else { OAK }],
            if arch { STONE } else { POST },
        );
        b.panel(
            [-OPEN, OPEN],
            [0., top],
            R + 0.073,
            [wash(paint, 0.76), wash(paint, 0.84)],
            POST,
        );
        b.panel(
            [-OPEN, OPEN],
            [top - 0.084, top],
            R + 0.079,
            [CHAR; 2],
            WOOD,
        );
        return;
    }
    b.panel(
        [-OPEN, OPEN],
        [0., top],
        LEAF - 0.004,
        [0x201d1d, CHAR],
        PLAIN,
    );
    let stock = 2. * OPEN / 7.;
    for i in 0..7 {
        let x = -OPEN + stock * i as f32;
        let age = draw(h.seed, 0x120 + i);
        let c = wash(paint, 0.87 + age * 0.25);
        b.panel(
            [x + 0.005, x + stock - 0.006],
            [0.016, top - 0.021],
            LEAF,
            [wash(c, 0.72), c],
            POST,
        );
        // Wear starts at the dragging foot. Scratches end at uneven heights.
        b.poly(
            [
                [x + 0.008, 0.03, LEAF + 0.003],
                [x + 0.081, 0.03, LEAF + 0.003],
                [x + 0.014, 0.09 + 0.17 * age, LEAF + 0.003],
            ],
            [wash(CUT, 0.72), mix(c, CUT, 0.42), c],
            Z,
            POST,
        );
        b.panel(
            [x + 0.007, x + 0.015],
            [0.20, 2.04],
            LEAF + 0.003,
            [c, wash(c, 1.25)],
            POST,
        );
    }
    // A boarded bottom leaf admits light over the stockyard without
    // removing the lower barrier. Only the two-leaf doors have a centre rail.
    if matches!(h.trade, Trade::Mill | Trade::Cooper | Trade::NetLoft) {
        b.trim([0., 1.09, LEAF + 0.018], [1.105, 0.091, 0.056], OAK, WOOD);
        b.panel(
            [-0.552, 0.552],
            [1.14, 1.173],
            LEAF + 0.005,
            [CHAR; 2],
            PLAIN,
        );
    } else {
        // Small panes sit deep under a shaded head.
        b.trim([0., 1.69, LEAF + 0.006], [0.78, 0.37, 0.041], PITCH, WOOD);
        for i in -1..=1 {
            let u = i as f32 * 0.233;
            b.panel(
                [u - 0.093, u + 0.093],
                [1.55, 1.83],
                LEAF + 0.032,
                [GLASS, 0x779592],
                PLAIN,
            );
        }
    }
    for s in [-1., 1.] {
        let jamb = 0.5 * (JAMB + OPEN);
        let c = if arch { 0xaa9071 } else { OAK };
        let mat = if arch { STONE } else { POST };
        b.block(
            [s * jamb, top * 0.5, R - 0.016],
            [JAMB - OPEN, top, 0.336],
            c,
            mat,
        );
        if arch {
            for i in 0..6 {
                let y = i as f32 * top / 6.;
                let shade = wash(0xd1ad85, 0.79 + draw(h.seed, 0x510 + i) * 0.26);
                b.panel(
                    [s * jamb - 0.096, s * jamb + 0.096],
                    [y + 0.007, y + top / 6. - 0.009],
                    R + 0.156,
                    [wash(shade, 0.81), shade],
                    STONE,
                );
            }
        } else {
            b.panel(
                [s * jamb - 0.076, s * jamb - 0.045],
                [0.084, top - 0.11],
                R + 0.155,
                [PITCH, CUT],
                POST,
            );
        }
    }
    // Shallow segmental relieving arch. The intrados bears on the two
    // shoulders. Timber lintels belong to the sheds and open workshops.
    if arch {
        lime(b, h, [-JAMB, JAMB], [top, TIE]);
        b.panel(
            [-OPEN, OPEN],
            [top - 0.035, top + 0.055],
            R + 0.012,
            [CHAR, PITCH],
            WOOD,
        );
        let arc = |t: f32, dy: f32| {
            [
                t * (JAMB - 0.098 + dy * 0.5),
                top - 0.049 + 0.103 * (1. - t * t) + dy,
                R + 0.159,
            ]
        };
        for i in 0..9 {
            let l = -1. + i as f32 * 2. / 9.;
            let r = l + 2. / 9. - 0.012;
            let shade = wash(0xcaaa84, 0.85 + 0.23 * draw(h.seed, 0xe0 + i));
            b.poly(
                [arc(l, 0.), arc(r, 0.), arc(r, 0.176), arc(l, 0.176)],
                [wash(shade, 0.76), wash(shade, 0.89), shade, shade],
                Z,
                STONE,
            );
            b.face(
                [
                    arc(l, 0.),
                    arc(r, 0.),
                    sub(arc(r, 0.), scale(Z, 0.29)),
                    sub(arc(l, 0.), scale(Z, 0.29)),
                ],
                0x604734,
                scale(Y, -1.),
                STONE,
            );
        }
    } else {
        b.block(
            [0., top + 0.102, R - 0.021],
            [2. * JAMB, 0.292, 0.39],
            PITCH,
            WOOD,
        );
        b.panel(
            [-JAMB, JAMB],
            [top - 0.035, top + 0.119],
            R + 0.177,
            [OAK, CUT],
            WOOD,
        );
    }
    for y in [0.31, 1.38] {
        b.poly(
            [
                [-OPEN, y - 0.047, LEAF + 0.035],
                [-0.14, y - 0.019, LEAF + 0.035],
                [-0.105, y + 0.014, LEAF + 0.035],
                [-OPEN, y + 0.057, LEAF + 0.035],
            ],
            [CHAR, IRON, IRON, 0x475152],
            Z,
            PLAIN,
        );
        for x in [-0.46, -0.216] {
            b.panel(
                [x - 0.013, x + 0.013],
                [y - 0.012, y + 0.014],
                LEAF + 0.039,
                [0x545258, 0x938574],
                PLAIN,
            );
        }
    }
    // Burnished latch lip, hand rub and a forged loop clear of the reveal.
    b.panel(
        [0.326, 0.482],
        [0.842, 1.167],
        LEAF + 0.012,
        [mix(paint, CUT, 0.68), paint],
        POST,
    );
    b.trim(
        [0.408, 1.02, LEAF + 0.027],
        [0.098, 0.189, 0.052],
        IRON,
        PLAIN,
    );
    b.trim(
        [0.408, 1.062, LEAF + 0.084],
        [0.083, 0.06, 0.094],
        BRASS,
        PLAIN,
    );
    let ring = |i: i32| {
        let a = i as f32 * std::f32::consts::TAU / 8.;
        [
            0.408 + 0.065 * a.cos(),
            0.993 + 0.077 * a.sin(),
            LEAF + 0.124 - 0.018 * a.sin(),
        ]
    };
    for i in 0..8 {
        b.stroke(
            ring(i),
            ring(i + 1),
            0.022,
            if i < 4 { BRASS } else { 0x9a6235 },
            Z,
            PLAIN,
        );
    }
}

/// Leave a real opening in the wall and return the jambs into shade.
pub fn opening(
    b: &mut Mesh,
    h: House,
    span: [f32; 2],
    [l, r]: [f32; 2],
    [bottom, top]: [f32; 2],
    z: f32,
) {
    lime(b, h, [span[0], l], [SOLE, TIE]);
    lime(b, h, [r, span[1]], [SOLE, TIE]);
    lime(b, h, [l, r], [SOLE, bottom]);
    lime(b, h, [l, r], [top, TIE]);
    b.panel([l, r], [bottom, top], z, [0x372d28, 0x1b1f23], PLAIN);
    for (x, s) in [(l, 1.), (r, -1.)] {
        b.poly(
            [[x, bottom, z], [x, bottom, R], [x, top, R], [x, top, z]],
            [CHAR, 0x906947, OAK, PITCH],
            scale(X, s),
            POST,
        );
        // Runoff below the corner of the sill goes from wet umber to line.
        let stain = mix(h.plaster, 0x674b36, if h.damp { 0.56 } else { 0.34 });
        b.poly(
            [
                [x - 0.051, bottom, R + 0.004],
                [x + 0.12, bottom, R + 0.004],
                [x + 0.054 * s, SOLE + 0.013, R + 0.004],
            ],
            [stain, wash(stain, 1.10), wash(h.plaster, 0.78)],
            Z,
            LIME,
        );
    }
    for (y, s) in [(bottom, 1.), (top, -1.)] {
        b.poly(
            [[l, y, z], [r, y, z], [r, y, R], [l, y, R]],
            [PITCH, PITCH, OAK, CUT],
            scale(Y, s),
            WOOD,
        );
    }
}

pub fn window(b: &mut Mesh, h: House, span: [f32; 2], x: f32, w: f32, boarded: bool) {
    let l = x - w;
    let r = x + w;
    let lo = if b.turn == 0 { 0.97 } else { 1.14 };
    let hi = 2.038;
    if !boarded && (b.turn == 1 || (b.turn == 2 && h.trade == Trade::Cottage)) {
        quaternius::shutters(b, h, span, x, w, [lo, hi]);
    }
    if b.distant {
        lime(b, h, span, [SOLE, TIE]);
        let c = if boarded { h.paint } else { GLASS };
        b.panel(
            [l - 0.086, r + 0.086],
            [lo - 0.03, hi + 0.08],
            R + 0.008,
            [PITCH, OAK],
            POST,
        );
        b.panel(
            [l - 0.04, r + 0.04],
            [lo, hi],
            R + 0.013,
            [wash(c, 0.71), c],
            if boarded { POST } else { PLAIN },
        );
        b.panel(
            [l - 0.09, r + 0.09],
            [lo - 0.08, lo],
            R + 0.023,
            [OAK, CUT],
            WOOD,
        );
        return;
    }
    let z = R - 0.135;
    opening(b, h, span, [l, r], [lo, hi], z);
    let mid = (lo + hi) * 0.5;
    if boarded {
        for i in 0..7 {
            let u = l + (r - l) * i as f32 / 7.;
            let end = u + 2. * w / 7.;
            let c = wash(h.paint, 0.80 + 0.29 * draw(h.seed, 0x780 + i));
            b.panel(
                [u + 0.01, end - 0.003],
                [lo, hi],
                z + 0.035,
                [wash(c, 0.78), c],
                POST,
            );
        }
    } else if b.turn == 0 || w > 0.70 {
        quaternius::sash(b, h, [l, r], [lo, hi], z);
    } else {
        for i in 0..3 {
            let u = l + (r - l) * i as f32 / 3.;
            let end = u + 2. * w / 3.;
            for (y, top, c) in [(lo, mid, GLASS), (mid, hi, 0x4c6870)] {
                b.poly(
                    [
                        [u + 0.023, y + 0.022, z + 0.01],
                        [end - 0.022, y + 0.022, z + 0.01],
                        [end - 0.022, top - 0.026, z + 0.01],
                        [u + 0.023, top - 0.026, z + 0.01],
                    ],
                    [wash(c, 0.67), c, wash(c, 1.14), wash(c, 1.37)],
                    Z,
                    PLAIN,
                );
            }
        }
    }
    if boarded {
        for y in [lo + 0.138, hi - 0.138] {
            b.panel([l, r], [y, y + 0.081], z + 0.042, [PITCH, OAK], WOOD);
        }
        b.stroke(
            [l, lo + 0.151, z + 0.046],
            [r, hi - 0.118, z + 0.046],
            0.09,
            OAK,
            Z,
            WOOD,
        );
    } else if b.turn == 0 {
        // An outward-folded shutter rests against its tie-back.
        let end = if x > 0. { r + 0.053 } else { l - 0.053 };
        let s = x.signum();
        let d = if h.damp { 0.168 } else { 0.078 };
        for i in 0..3 {
            let t = i as f32 / 3.;
            let along = |v: f32, y: f32| [end + s * v * 0.29, y, R + 0.065 + d * v];
            let c = wash(h.paint, 0.95 + i as f32 * 0.067);
            b.poly(
                [
                    along(t, lo),
                    along(t + 0.32, lo),
                    along(t + 0.32, hi),
                    along(t, hi),
                ],
                [wash(c, 0.73), c, c, wash(c, 0.82)],
                Z,
                POST,
            );
        }
        for y in [lo + 0.13, hi - 0.13] {
            b.stroke(
                [end, y, R + 0.07],
                [end + s * 0.29, y, R + 0.07 + d],
                0.061,
                IRON,
                Z,
                PLAIN,
            );
        }
    }
    for (y, c) in [(lo - 0.045, CUT), (hi + 0.04, OAK)] {
        b.trim([x, y, R + 0.005], [2. * w + 0.24, 0.098, 0.32], c, WOOD);
    }
    for u in [l - 0.042, r + 0.042] {
        b.stile([u, mid, R + 0.029], [0.088, hi - lo, 0.119], PITCH);
    }
}
