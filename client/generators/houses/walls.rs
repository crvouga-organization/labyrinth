//! The retaining walls, level plate and all four elevations are one shell.
//! A front is cut around the door and service bays. Replies to the grade
//! happen in Fit, including the lowest load-bearing course and threshold.
use super::{
    CHAR, CUT, House, OAK, PITCH, Roof, Trade, front,
    kit::{FOOT, FRONT, JAMB, PLATE, RADIUS as R, RETURNS, TIE},
    mesh::*,
    trade,
};

pub const SOLE: f32 = 0.42;
pub const LOW: f32 = 2.78;
pub const JOINT: f32 = 1.03;

pub fn build(b: &mut Mesh, h: House) {
    for turn in 0..4 {
        b.turn = turn;
        b.frame = if turn == 0 { FRONT } else { 0 };
        let seed = wire::stream(h.seed, 0x280 + u64::from(turn));
        foundation(b, h, seed);
        if turn == 0 {
            front::entrance(b, h);
            for sign in [-1., 1.] {
                let span = if sign < 0. { [-R, -JAMB] } else { [JAMB, R] };
                if h.trade == Trade::Store && sign > 0. {
                    hatch(b, h, span, 1.66, 0.745);
                } else if h.trade == Trade::Cottage && sign < 0. {
                    // The narrow hearth bay has no window below the flue.
                    lime(b, h, span, [SOLE, TIE]);
                    if !b.distant {
                        quoins(b, h, -1., seed);
                    }
                } else if sign > 0.
                    && matches!(
                        h.trade,
                        Trade::Inn | Trade::Fish | Trade::Cooper | Trade::Sail | Trade::Smoke
                    )
                {
                    trade::shop(b, h, span);
                } else {
                    let boarded =
                        sign < 0. && matches!(h.trade, Trade::Mill | Trade::NetLoft | Trade::Store);
                    front::window(
                        b,
                        h,
                        span,
                        1.65 * sign,
                        if boarded { 0.46 } else { 0.55 },
                        boarded,
                    );
                }
                front_post(b, h, sign);
            }
        } else {
            b.frame = RETURNS[turn as usize - 1];
            returns(b, h, seed);
        }

        // The upper storey and gables span the full plate. Their joints
        // stay collinear with the lean-to even for an off-centre approach.
        b.frame = 0;
        let shed = h.roof == Roof::Shed;
        let span = if shed && turn == 0 {
            [-R, JOINT]
        } else if shed && turn == 2 {
            [-JOINT, R]
        } else {
            [-R, R]
        };
        let eave = if shed && turn == 1 { LOW } else { PLATE };
        if shed && (turn == 0 || turn == 2) {
            let wing = if turn == 0 { [JOINT, R] } else { [-R, -JOINT] };
            lime(b, h, wing, [TIE, LOW]);
            b.trim(
                [(wing[0] + wing[1]) * 0.5, LOW - 0.06, R + 0.035],
                [R - JOINT, 0.12, 0.13],
                PITCH,
                WOOD,
            );
        }

        if turn == 1 && h.trade == Trade::Mill {
            b.panel(span, [TIE, eave], R, [PITCH, CHAR], POST);
            // The shaft passes through these tarred boards. The wall tie
            // stays behind them so the paddle rims can sweep past.
            if !b.distant {
                for i in 0..24 {
                    let step = R / 12.;
                    let left = -R + i as f32 * step;
                    let c = wash(OAK, 0.82 + draw(seed, i) * 0.19);
                    b.panel(
                        [left + 0.006, left + step - 0.005],
                        [SOLE, eave],
                        R + 0.019,
                        [mix(c, CHAR, 0.63), c],
                        POST,
                    );
                }
            }
            b.trim(
                [0., eave - 0.065, R + 0.025],
                [2. * R, 0.13, 0.078],
                PITCH,
                WOOD,
            );
            continue;
        } else if turn == 0
            && matches!(
                h.trade,
                Trade::NetLoft | Trade::Mill | Trade::Inn | Trade::Sail
            )
        {
            trade::loft(b, h, span);
        } else {
            attic(b, h, span, eave, seed);
        }
        // The scarfed wall posts carry both the ceiling tie and the eave.
        b.trim([0., TIE, R + 0.03], [2. * R, 0.14, 0.15], PITCH, WOOD);
        b.trim(
            [(span[0] + span[1]) * 0.5, eave - 0.065, R + 0.05],
            [span[1] - span[0] + 0.04, 0.13, 0.17],
            OAK,
            WOOD,
        );
    }
    b.turn = 0;
    b.frame = 0;
}

fn foundation(b: &mut Mesh, h: House, seed: u64) {
    let front = b.turn == 0;
    let mortar = if h.damp { 0x514d47 } else { 0x62594c };
    let trim = R + 0.038;
    let spans = if front {
        [[-trim, -JAMB], [JAMB, trim]]
    } else {
        [[-trim, trim], [0., 0.]]
    };
    for (bay, &[lo, hi]) in spans[..if front { 2 } else { 1 }].iter().enumerate() {
        if b.distant {
            b.panel(
                [lo, hi],
                [FOOT, SOLE],
                R + 0.028,
                [0x4a4745, 0x9c8d7c],
                STONE,
            );
        } else {
            b.panel([lo, hi], [FOOT, SOLE], R + 0.028, [0x383739, mortar], STONE);
        }
        b.face(
            [
                [lo, SOLE, R],
                [hi, SOLE, R],
                [hi, SOLE, R + 0.052],
                [lo, SOLE, R + 0.052],
            ],
            0x917e67,
            Y,
            STONE,
        );
        if b.distant {
            continue;
        }
        // Roughly coursed split granite. A broken joint meets the previous
        // stone's shoulder. Repaired headers are cooler than the old bedding.
        for row in 0..7 {
            let seed = wire::stream(seed, 0x100 * bay as u64 + row);
            let step = if row == 0 { 0.30 } else { 0.34 };
            let y = SOLE
                - if row == 0 {
                    0.
                } else {
                    0.30 + 0.34 * (row - 1) as f32
                };
            // The retaining wall starts in longer footings under the
            // smaller dressed stones. The full backing still reaches FOOT.
            let count = match (front, row >= 3) {
                (true, true) => 2,
                (true, false) => 3,
                (false, true) => 5,
                (false, false) => 8,
            } + row % 2;
            let mut left = lo;
            let mut bevel = 0.;
            for j in 0..count {
                let noise = draw(seed, j);
                let right = if j + 1 == count {
                    hi
                } else {
                    lo + (hi - lo) * (j as f32 + 0.79 + noise * 0.42) / count as f32
                };
                let next = if j + 1 == count {
                    0.
                } else {
                    (draw(seed, j + 16) - 0.5) * 0.109
                };
                let depth = trim + noise * 0.011;
                let c = mix(
                    if h.damp { 0x74706a } else { 0x8d8173 },
                    if row == 0 { 0xbfa884 } else { 0xb0997e },
                    noise,
                );
                let wet = h.dampness(b.turn, (left + right) * 0.5);
                let damp = 0.91 - 0.17 * wet;
                let c = mix(c, 0x465146, wet * 0.34);
                let c = wash(c, (1. - row as f32 * 0.049).max(0.68));
                b.poly(
                    [
                        [left + bevel + 0.009, y - step + 0.014, depth],
                        [right + next - 0.008, y - step + 0.012, depth],
                        [right - 0.009, y - 0.009, depth],
                        [left + 0.008, y - 0.007, depth],
                    ],
                    [wash(c, damp), wash(c, damp), c, wash(c, 1.06)],
                    Z,
                    STONE,
                );
                if row <= 1 && noise > 0.60 {
                    b.face(
                        [
                            [right - 0.139, y - 0.009, depth + 0.002],
                            [right - 0.009, y - 0.079, depth + 0.002],
                            [right - 0.009, y - 0.009, depth + 0.002],
                        ],
                        wash(c, 0.72),
                        Z,
                        STONE,
                    );
                }
                left = right;
                bevel = next;
            }
        }
    }
    if front {
        b.panel(
            [-JAMB, JAMB],
            [FOOT, -0.016],
            R + 0.245,
            [0x3f3a36, 0x89725b],
            STONE,
        );
        for sign in [-1., 1.] {
            let u = JAMB * sign;
            b.face(
                [
                    [u, FOOT, R - 0.06],
                    [u, FOOT, R + 0.245],
                    [u, -0.005, R + 0.245],
                    [u, -0.005, R - 0.06],
                ],
                0x756456,
                scale(X, sign),
                STONE,
            );
        }
        // The central part of the worn limestone sill has lost its sharp arris.
        if b.distant {
            b.face(
                [
                    [-JAMB, 0., R - 0.2],
                    [JAMB, 0., R - 0.2],
                    [JAMB, 0., R + 0.26],
                    [-JAMB, 0., R + 0.26],
                ],
                0xb8a68e,
                Y,
                STONE,
            );
            b.panel(
                [-JAMB, JAMB],
                [-0.15, 0.],
                R + 0.26,
                [0x715e51, 0xba9f81],
                STONE,
            );
        } else {
            for i in 0..3 {
                let [l, r] = [[-JAMB, -0.39], [-0.39, 0.39], [0.39, JAMB]][i];
                let c = if i == 1 { 0xc6b597 } else { 0xad967e };
                b.poly(
                    [
                        [l, 0., R - 0.2],
                        [r, 0., R - 0.2],
                        [r, 0., R + 0.234],
                        [l, 0., R + 0.234],
                    ],
                    [wash(c, 0.60), wash(c, 0.70), c, c],
                    Y,
                    STONE,
                );
                b.face(
                    [
                        [l, 0., R + 0.234],
                        [r, 0., R + 0.234],
                        [r, -0.027, R + 0.262],
                        [l, -0.027, R + 0.262],
                    ],
                    c,
                    Z,
                    STONE,
                );
                b.panel(
                    [l, r],
                    [-0.16, -0.027],
                    R + 0.262,
                    [0x6e6153, 0x9f8972],
                    STONE,
                );
            }
        }
    }
}

pub fn lime(b: &mut Mesh, h: House, span: [f32; 2], heights: [f32; 2]) {
    let c = h.plaster;
    // Cool rebound at the plinth and shelter below projecting timber.
    let shade = |y: f32| {
        if y < 0.51 {
            0.72
        } else if y >= 3.48 {
            0.73
        } else if y >= TIE {
            0.88
        } else {
            1.
        }
    };
    let [lo, hi] = heights;
    let [l, r] = span;
    if b.distant || lo > SOLE || hi < 0.71 {
        b.panel(
            span,
            heights,
            R,
            [wash(c, shade(lo)), wash(c, shade(hi))],
            LIME,
        );
        return;
    }
    // Lime erodes above the splash course. The leak above and its lower
    // wash use a common coordinate, including when the house is mirrored.
    let strips = ((r - l) / 0.71).ceil() as u64;
    let turn = b.turn;
    let sample = |i: u64| {
        let x = l + (r - l) * i as f32 / strips as f32;
        let wet = h.dampness(turn, x);
        let key = 0x990 + turn as u64 * 128 + ((x + R) * 20.).round() as u64;
        let y = lo + (hi - lo).min(1.42) * (0.18 + 0.25 * wet + 0.11 * draw(h.seed, key));
        let base = mix(c, 0x514c41, 0.31 + wet * 0.29);
        let rise = mix(c, 0x726c56, wet * 0.27);
        ([x, lo, R], [x, y, R], [x, hi, R], base, rise)
    };
    for i in 0..strips {
        let (a, e, d, bottom, mid) = sample(i);
        let (q, f, t, other, dry) = sample(i + 1);
        let top = wash(c, shade(hi));
        b.poly([a, q, f, e], [bottom, other, dry, mid], Z, LIME);
        b.poly([e, f, t, d], [mid, dry, top, top], Z, LIME);
    }
}

fn front_post(b: &mut Mesh, h: House, s: f32) {
    // Project the face of the corner post clear of both the lime and
    // the end boards of the overhanging loft.
    let u = s * (R - 0.063);
    let eave = if h.roof == Roof::Shed && s > 0. {
        LOW
    } else {
        PLATE
    };
    b.trim(
        [u, (SOLE + eave) * 0.5, R + 0.05],
        [0.151, eave - SOLE, 0.141],
        OAK,
        POST,
    );
    if !b.distant && h.damp && s > 0. {
        // A pegged scarf replaces the rotten foot without removing the frame.
        let shoulder = 0.9 + draw(h.seed, 42) * 0.3;
        b.poly(
            [
                [u - 0.075, SOLE, R + 0.124],
                [u + 0.075, SOLE, R + 0.124],
                [u + 0.075, shoulder + 0.28, R + 0.124],
                [u - 0.075, shoulder, R + 0.124],
            ],
            [PITCH, OAK, CUT, 0x905332],
            Z,
            POST,
        );
        for (du, y) in [(-0.025, shoulder + 0.02), (0.025, shoulder + 0.22)] {
            b.panel(
                [u + du - 0.022, u + du + 0.022],
                [y - 0.021, y + 0.021],
                R + 0.127,
                [CHAR; 2],
                PLAIN,
            );
        }
    }
}

fn returns(b: &mut Mesh, h: House, seed: u64) {
    use Trade::*;
    let span = [-R, R];
    match (h.trade, b.turn) {
        // Wheel bearing frame, cladding and live mechanism belong to mill.rs.
        (Mill, 1) => {
            b.panel(span, [SOLE, TIE], R, [CHAR, PITCH], POST);
            return;
        }
        (NetLoft | Cooper | Store | Mill, 2) => hatch(b, h, span, -0.39, 1.16),
        (Smoke | Store, 1 | 3) | (Cottage, 3) => {
            lime(b, h, span, [SOLE, TIE]);
            // Screened cross-ventilation high above the smoke or stacked salt.
            for x in [-1.35, 0.62] {
                b.panel(
                    [x - 0.47, x + 0.47],
                    [1.59, 2.02],
                    R + 0.009,
                    [CHAR, PITCH],
                    PLAIN,
                );
                if !b.distant {
                    for i in 0..4 {
                        let y = 1.625 + i as f32 * 0.10;
                        b.panel(
                            [x - 0.46, x + 0.46],
                            [y, y + 0.052],
                            R + 0.018,
                            [OAK, CUT],
                            WOOD,
                        );
                    }
                }
            }
        }
        (Inn, 2) | (Home, 1) => {
            front::window(b, h, [-R, 0.28], -0.98, 0.72, false);
            front::window(b, h, [0.28, R], 1.31, 0.42, h.damp);
        }
        (Sail | Fish, 3) => front::window(b, h, span, -0.22, 1.31, false),
        (Sail | Smoke, 2) => hatch(b, h, span, 0.75, 0.73),
        _ => {
            let x = (draw(seed, 1) - 0.5) * 2.38;
            let w = if h.trade == Cottage {
                0.34
            } else {
                0.46 + draw(seed, 2) * 0.21
            };
            front::window(
                b,
                h,
                span,
                x,
                w,
                h.trade == NetLoft || (h.damp && b.turn == 3),
            );
        }
    }
    if !b.distant && matches!(h.trade, Home | Cottage | Smoke | Mill) {
        quoins(b, h, if b.turn == 3 { 1. } else { -1. }, seed);
    }
    for s in [-1., 1.] {
        let x = s * (R - 0.064);
        b.trim(
            [x, (SOLE + TIE) * 0.5, R + 0.016],
            [0.13, TIE - SOLE, 0.089],
            PITCH,
            POST,
        );
        if b.distant {
            continue;
        }
        // Rain streaks start at the exposed end of the tie, fading down.
        let d = 0.094 + draw(seed, if s > 0. { 11 } else { 12 }) * 0.29;
        b.poly(
            [
                [x - s * 0.073, TIE - 0.08, R + 0.004],
                [x - s * 0.24, TIE - 0.08, R + 0.004],
                [x - s * 0.096, TIE - d - 0.46, R + 0.004],
            ],
            [wash(h.plaster, 0.71), wash(h.plaster, 0.84), h.plaster],
            Z,
            LIME,
        );
    }
}

// The alternating long stone returns around the supporting corner.
fn quoins(b: &mut Mesh, h: House, s: f32, seed: u64) {
    let rise = (TIE - SOLE) / 6.;
    for i in 0..6 {
        let y = SOLE + rise * i as f32;
        let w = 0.34 + (i % 2) as f32 * 0.19 + draw(seed, 100 + i) * 0.081;
        let edge = s * (R - 0.049);
        let inner = edge - w * s;
        let c = mix(0x8b7d6c, h.plaster, 0.39 + 0.24 * draw(seed, 120 + i));
        b.poly(
            [
                [edge, y, R + 0.014],
                [inner, y, R + 0.014],
                [inner + 0.039 * s, y + rise - 0.009, R + 0.014],
                [edge, y + rise - 0.009, R + 0.014],
            ],
            [wash(c, 0.82), c, wash(c, 1.07), c],
            Z,
            STONE,
        );
    }
}

// Boarded goods hatch. Its raised sill keeps the drying room above spray.
fn hatch(b: &mut Mesh, h: House, span: [f32; 2], x: f32, w: f32) {
    let (lo, hi) = (0.67, 2.143);
    lime(b, h, span, [SOLE, TIE]);
    b.panel([x - w, x + w], [lo, hi], R + 0.018, [PITCH, CHAR], POST);
    let c = if h.damp { mix(h.paint, OAK, 0.31) } else { OAK };
    b.trim(
        [x, hi + 0.024, R + 0.042],
        [2. * w + 0.21, 0.116, 0.167],
        OAK,
        WOOD,
    );
    b.trim(
        [x, lo - 0.033, R + 0.049],
        [2. * w + 0.17, 0.089, 0.212],
        0xb29a77,
        STONE,
    );
    for sign in [-1., 1.] {
        let mid = x + sign * w * 0.5;
        let n = if b.distant { 1 } else { 5 };
        for i in 0..n {
            let u = mid - w * 0.5 + i as f32 * w / n as f32;
            let paint = wash(c, 0.85 + draw(h.seed, 181 + i) * 0.32);
            b.panel(
                [u + 0.008, u + w / n as f32 - 0.012],
                [lo, hi],
                R + 0.026,
                [wash(paint, 0.71), paint],
                POST,
            );
        }
        if b.distant {
            continue;
        }
        for y in [lo + 0.13, hi - 0.20] {
            b.panel(
                [mid - 0.46 * w, mid + 0.46 * w],
                [y, y + 0.079],
                R + 0.034,
                [PITCH, OAK],
                WOOD,
            );
        }
        b.stroke(
            [mid + sign * w * 0.39, lo + 0.18, R + 0.039],
            [mid - sign * w * 0.41, hi - 0.16, R + 0.039],
            0.074,
            wash(c, 1.23),
            Z,
            WOOD,
        );
    }
    b.trim([x, 1.31, R + 0.063], [w * 0.56, 0.081, 0.069], CHAR, PLAIN);
}

// Each timber bay is fitted to the remaining span, including the side shed.
fn attic(b: &mut Mesh, h: House, span: [f32; 2], top: f32, seed: u64) {
    let [l, r] = span;
    let boarded = matches!(
        h.trade,
        Trade::NetLoft | Trade::Smoke | Trade::Cooper | Trade::Store
    );
    if boarded {
        b.panel(
            span,
            [TIE, top],
            R,
            [if b.distant { 0x805842 } else { PITCH }, CHAR],
            POST,
        );
        let n = if b.distant {
            0
        } else {
            ((r - l) / 0.24).round() as u64
        };
        for i in 0..n {
            let x = l + (r - l) * i as f32 / n as f32;
            let c = wash(
                if h.damp { 0x735644 } else { 0x956544 },
                0.84 + draw(seed, i + 21) * 0.27,
            );
            b.panel(
                [x, x + (r - l) / n as f32 - 0.012],
                [TIE, top],
                R + 0.014,
                [c, wash(c, 0.66)],
                POST,
            );
        }
    } else {
        lime(b, h, span, [TIE, top]);
    }
    if top <= LOW {
        return;
    }
    if h.trade == Trade::Cottage || (b.turn % 2 == 1 && h.trade == Trade::Home) {
        // Blind hearth bays still carry the plate. Seat a pair of raking
        // struts on the tie, leaving a broader uninterrupted lime panel
        // between them. The shed has only the main span available.
        for (edge, s) in [(l, 1.), (r, -1.)] {
            let foot = edge + s * (r - l) * 0.29;
            let knee = edge + s * 0.089;
            let head = top - 0.065;
            b.stile(
                [knee, (top + TIE) * 0.5, R + 0.028],
                [0.142, top - TIE, 0.12],
                PITCH,
            );
            let a = [foot, TIE + 0.039, R + 0.032];
            let e = [knee, head, R + 0.032];
            if b.distant {
                b.stroke(a, e, 0.125, OAK, Z, WOOD);
            } else {
                b.beam(a, e, 0.122, OAK, WOOD);
                let peg = foot + 0.07 * (knee - foot);
                b.panel(
                    [peg - 0.025, peg + 0.025],
                    [TIE + 0.095, TIE + 0.145],
                    R + 0.098,
                    [PITCH, CUT],
                    END,
                );
            }
        }
        return;
    }
    let half = match h.trade {
        Trade::Sail | Trade::Inn => 0.96,
        Trade::Smoke | Trade::Store => 0.64,
        _ if b.turn == 0 => 0.74,
        _ => 0.412,
    };
    let margin = ((r - l) * 0.5 - half - 0.82).clamp(0., 1.02);
    let x = (l + r) * 0.5 + (draw(seed, 82) * 2. - 1.) * margin;
    b.panel(
        [x - half, x + half],
        [2.65, 3.35],
        R + 0.022,
        [0x252627, 0x40322d],
        PLAIN,
    );
    if b.distant {
        return;
    }
    if boarded {
        for i in 0..5 {
            let y = 2.67 + i as f32 * 0.139;
            b.panel(
                [x - half, x + half],
                [y, y + 0.084],
                R + 0.033,
                [PITCH, CUT],
                WOOD,
            );
        }
    } else {
        for i in 0..4 {
            let u = x - half + half * 0.5 * i as f32;
            b.panel(
                [u + 0.024, u + half * 0.5 - 0.023],
                [2.70, 3.30],
                R + 0.032,
                [0x263437, 0x577374],
                PLAIN,
            );
        }
    }
    b.trim(
        [x, 2.66, R + 0.065],
        [2. * half + 0.16, 0.082, 0.16],
        OAK,
        WOOD,
    );
    for s in [-1., 1.] {
        let u = x + s * (half + 0.085);
        b.stile(
            [u, (TIE + top) * 0.5, R + 0.028],
            [0.115, top - TIE, 0.106],
            PITCH,
        );
        b.stroke(
            [u + s * 0.039, 2.65, R + 0.045],
            [u + s * 0.61, top - 0.053, R + 0.045],
            0.122,
            OAK,
            Z,
            WOOD,
        );
    }
}
