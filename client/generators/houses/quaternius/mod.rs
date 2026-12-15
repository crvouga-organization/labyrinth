//! Exterior cuts from Quaternius' Medieval Village MegaKit Standard.
//! The signed mm records (see import.py) are workshop inputs only.
use super::{
    CUT, GLASS, House, IRON, OAK, PITCH,
    kit::{Point, RADIUS as R},
    mesh::*,
};

fn metres(pair: &[u8]) -> f32 {
    i16::from_le_bytes([pair[0], pair[1]]) as f32 / 1000.
}

fn quads(data: &[u8]) -> impl Iterator<Item = (u8, [Point; 4])> {
    let (faces, tail) = data.as_chunks::<25>();
    assert!(tail.is_empty());
    faces.iter().map(|face| {
        let points =
            std::array::from_fn(|i| std::array::from_fn(|j| metres(&face[1 + i * 6 + j * 2..])));
        (face[0], points)
    })
}

fn profile(data: &[u8; 20]) -> [[f32; 2]; 5] {
    std::array::from_fn(|i| [metres(&data[i * 4..]), metres(&data[i * 4 + 2..])])
}

pub fn ridge() -> [[f32; 2]; 5] {
    profile(include_bytes!("ridge.bin"))
}

// The five warped boards land on the two original sloping struts. Register
// the strut feet on the jambs and keep the drip just beyond the counter.
pub fn awning(b: &mut Mesh, h: House, x: f32, jamb: f32, hi: f32) -> Point {
    let frame = |u: f32| x + jamb * u / 0.589;
    let board = |u: f32| x + (jamb + 0.084) * (u - 0.047) / 0.709;
    let level = |y: f32| hi + 0.084 + (y - 2.5) * 0.48;
    let outer = R + 0.50;
    if b.distant {
        let at = |u, y, z| [board(u), level(y), z];
        let p = [
            at(-0.661, 2.51, R),
            at(0.756, 2.51, R),
            at(0.756, 2.18, outer + 0.04),
            at(-0.661, 2.18, outer + 0.04),
        ];
        b.face(p, h.paint, Y, WOOD);
        b.face(p, wash(h.paint, 0.69), scale(Y, -1.), WOOD);
    } else {
        for (plank, points) in quads(include_bytes!("awning.bin")) {
            let brace = plank == 0;
            let p = points.map(|[u, y, z]| {
                if brace {
                    [frame(u), level(y), R + 0.072 + 0.50 * z]
                } else {
                    [board(u), level(y), R + 0.012 + (z - 0.158) * 0.565]
                }
            });
            let n = cross(sub(p[1], p[0]), sub(p[2], p[0]));
            let end = points.iter().all(|q| q[2] > 1.);
            let colors = points.map(|[u, _, z]| {
                if brace {
                    mix(OAK, PITCH, z.clamp(0., 1.))
                } else if end {
                    mix(h.paint, CUT, 0.48)
                } else {
                    let tint = mix(h.paint, CUT, 0.12 + u * 0.12);
                    wash(tint, if n[1] < 0. { 0.68 } else { 0.73 + z * 0.32 })
                }
            });
            b.poly(p, colors, n, if end { END } else { WOOD });
        }
    }
    // The batten catches the struts and closes the underside of the lap.
    let batten = [x, hi - 0.104, outer];
    let size = [2. * jamb + 0.118, 0.075, 0.064];
    if b.distant {
        b.trim(batten, size, PITCH, WOOD);
    } else {
        b.block(batten, size, PITCH, WOOD);
    }
    add(batten, scale(Z, size[2] * 0.5))
}

// A cut bracket beneath the stall board. Extrude only the exposed sides
// and the sculpted belly. The other surfaces bed into wall and shelf.
pub fn knee(b: &mut Mesh, x: f32, seat: f32) {
    let curve = profile(include_bytes!("knee.bin"))
        .map(|[z, y]| [x, seat + (y + 0.143) * 0.63, R + 0.004 + z * 0.355]);
    let width = scale(X, 0.048);
    for [a, d] in curve.array_windows().copied() {
        for sign in [-1., 1.] {
            let side = |[_, y, z]: Point| [x + sign * width[0], y, z];
            b.poly(
                [a, d, [x, d[1], R], [x, a[1], R]].map(side),
                [OAK, OAK, PITCH, PITCH],
                scale(X, sign),
                WOOD,
            );
        }
        b.poly(
            [sub(a, width), add(a, width), add(d, width), sub(d, width)],
            [OAK, CUT, CUT, OAK],
            Z,
            END,
        );
    }
}

// Keep the lights and the slightly skew centre stile inside the measured
// reveal. Fit wide working windows with a pair of complete casements.
pub fn sash(b: &mut Mesh, h: House, span: [f32; 2], heights: [f32; 2], z: f32) {
    let [l, r] = span;
    let [lo, hi] = heights;
    let count = if r - l > 2. { 2 } else { 1 };
    let step = (r - l) / count as f32;
    for i in 0..count {
        let center = l + (i as f32 + 0.5) * step;
        for (glass, pts) in quads(include_bytes!("sash.bin")) {
            let p = pts.map(|[u, y, d]| {
                [
                    center + u * step / 1.067,
                    lo + (y - 1.077) * (hi - lo) / 1.329,
                    z + d,
                ]
            });
            let vertical = (p[2][1] - p[0][1]).abs() > 0.45;
            let (colors, mat) = if glass != 0 {
                // Cooler high lights and warmer reflected ground below.
                let pane = ((pts[0][0] + pts[2][0]) * 4. + 4.).round() as u64;
                let tint = draw(h.seed, 0x6100 + pane + u64::from(b.turn) * 16);
                let lower = mix(0x202f37, 0x755039, if h.damp { 0.09 } else { 0.34 });
                (
                    pts.map(|[u, y, _]| {
                        let t = (y - 1.09) / 1.27;
                        let c = mix(mix(lower, GLASS, t), 0x809b99, t * t * 0.87);
                        wash(c, 0.84 + 0.24 * tint + 0.11 * u)
                    }),
                    PLAIN,
                )
            } else {
                (
                    [mix(PITCH, h.paint, 0.19); 4],
                    if vertical { POST } else { WOOD },
                )
            };
            b.poly(p, colors, cross(sub(p[1], p[0]), sub(p[2], p[0])), mat);
        }
    }
}

// A shutter folds flat only where a full leaf can park beside the frame.
// Leave the neighbouring service opening and the corner post untouched.
pub fn shutters(b: &mut Mesh, h: House, span: [f32; 2], x: f32, w: f32, heights: [f32; 2]) {
    let [lo, hi] = heights;
    let fits = |side: f32| {
        let space = if side < 0. { x - span[0] } else { span[1] - x };
        space >= 2. * w + 0.31
    };
    for side in [-1., 1.] {
        if !fits(side) {
            continue;
        }
        let hinge = x + side * (w + 0.05);
        if b.distant {
            let tip = hinge + side * w;
            b.panel(
                [hinge.min(tip), hinge.max(tip)],
                heights,
                R + 0.023,
                [wash(h.paint, 0.69), h.paint],
                POST,
            );
            continue;
        }
        // Strap the two battens to the casing. Both leaves follow the
        // returned sill when the surveyed bank rises.
        for t in [0.251, 0.694] {
            let y = lo + (hi - lo) * t;
            b.stroke(
                [hinge, y, R + 0.092],
                [hinge + side * 0.149, y, R + 0.136],
                0.042,
                IRON,
                Z,
                PLAIN,
            );
        }
    }
    if b.distant {
        return;
    }
    for (piece, pts) in quads(include_bytes!("shutters.bin")) {
        let side = pts[0][0].signum();
        if !fits(side) {
            continue;
        }
        let p = pts.map(|[u, y, z]| {
            [
                x + side * (w + 0.074 + w * (u.abs() - 0.60) / 0.64),
                lo + (y - 1.093) * (hi - lo) / 1.424,
                R + 0.04 + z * 0.21,
            ]
        });
        let n = cross(sub(p[1], p[0]), sub(p[2], p[0]));
        let batten = piece >= 3;
        let c = if batten {
            mix(PITCH, h.paint, 0.24)
        } else {
            wash(h.paint, 0.90 + 0.10 * piece as f32)
        };
        b.poly(
            p,
            p.map(|[_, y, _]| wash(c, 0.74 + (y - lo) * 0.32)),
            n,
            if batten { WOOD } else { POST },
        );
    }
}
