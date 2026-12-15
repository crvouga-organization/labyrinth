//! Roof construction in section. The wall plates, gable closure, planked
//! underside, rafter tails, slate laps and chimney flashing share each pitch.
use super::kit::Point;
use super::{
    CHAR, CUT, House, IRON, OAK, PITCH, Roof, Trade,
    kit::{PLATE, RADIUS as R, ROOF, WING},
    mesh::*,
    quaternius,
    walls::{JOINT, LOW},
};

const VERGE: f32 = R + 0.32;
const HIP: f32 = 0.56;

#[derive(Clone, Copy)]
struct Pitch {
    edge: f32,
    heel: f32,
    peak: f32,
    top: f32,
    hip: bool,
    overhang: f32,
}
impl Pitch {
    fn x(self, t: f32) -> f32 {
        self.edge + (self.peak - self.edge) * t
    }
    fn y(self, t: f32) -> f32 {
        self.heel + (self.top - self.heel) * t
    }
    fn run(self, t: f32) -> f32 {
        if self.hip {
            VERGE - 0.99 * ((t - HIP) / (1. - HIP)).max(0.)
        } else {
            VERGE
        }
    }
    fn at(self, t: f32, u: f32) -> Point {
        [self.x(t), self.y(t), u * self.run(t)]
    }
    fn toe(self) -> f32 {
        -self.overhang / (self.peak - self.edge).abs()
    }
    fn level(self, x: f32) -> f32 {
        self.y((x - self.edge) / (self.peak - self.edge))
    }
    fn normal(self) -> Point {
        scale(X, (self.edge - self.peak).signum())
    }
}

pub fn build(b: &mut Mesh, h: House) {
    // Turn the complete bent, including the flue and ridge coping.
    b.turn = if h.roof == Roof::Eaves { 1 } else { 0 };
    let shed = h.roof == Roof::Shed;
    let hip = h.roof == Roof::HalfHip;
    let left = Pitch {
        edge: -R,
        heel: PLATE,
        peak: h.ridge,
        top: PLATE + h.rise,
        hip,
        overhang: 0.39,
    };
    let right = Pitch {
        edge: if shed { JOINT } else { R },
        overhang: if shed { 0.24 } else { 0.41 },
        ..left
    };
    let wing = Pitch {
        edge: R,
        heel: LOW,
        peak: JOINT,
        top: PLATE - 0.29,
        hip: false,
        overhang: 0.34,
    };
    let faces = [left, right, wing];
    for (i, &section) in faces[..if shed { 3 } else { 2 }].iter().enumerate() {
        b.frame = if i == 2 { WING } else { ROOF };
        cover(
            b,
            h,
            section,
            wire::stream(h.seed, 0x520 + i as u64),
            i == 2,
        );
    }
    b.frame = ROOF;
    for s in [-1., 1.] {
        let z = R * s;
        let n = scale(Z, s);
        let a = [left.edge, PLATE, z];
        let c = [right.edge, PLATE, z];
        if hip {
            let p = [left.x(HIP), left.y(HIP), z];
            let q = [right.x(HIP), right.y(HIP), z];
            b.poly(
                [a, c, q, p],
                [
                    h.plaster,
                    h.plaster,
                    wash(h.plaster, 0.72),
                    wash(h.plaster, 0.73),
                ],
                n,
                LIME,
            );
            hip_end(b, h, left, right, s);
        } else {
            b.poly(
                [a, c, [h.ridge, left.top, z]],
                [h.plaster, h.plaster, wash(h.plaster, 0.61)],
                n,
                LIME,
            );
        }
        if shed {
            b.frame = WING;
            b.poly(
                [[JOINT, LOW, z], [R, LOW, z], [JOINT, wing.top, z]],
                [h.plaster, wash(h.plaster, 0.71), wash(h.plaster, 0.59)],
                n,
                LIME,
            );
            b.frame = ROOF;
        }
        let y = if hip { left.y(HIP) } else { left.top };
        let z = s * (R + 0.043);
        if b.distant {
            b.stroke(
                [h.ridge, PLATE - 0.04, z],
                [h.ridge, y + 0.012, z],
                0.117,
                PITCH,
                n,
                POST,
            );
            continue;
        }
        b.beam(
            [h.ridge, PLATE - 0.04, z],
            [h.ridge, y + 0.012, z],
            0.117,
            PITCH,
            WOOD,
        );
        // Struts below the purlins and a deep vent from the drying loft.
        for (i, p) in [left, right].into_iter().enumerate() {
            let x = p.x(0.47);
            let y = p.y(0.47);
            b.stroke([p.x(0.29), PLATE, z], [x, y - 0.025, z], 0.12, OAK, n, WOOD);
            b.block([x, y - 0.087, z + s * 0.098], [0.14, 0.15, 0.31], OAK, WOOD);
            if i == 0 && !hip {
                let u = (p.x(0.47) + h.ridge) * 0.5;
                let y = PLATE + 0.21;
                b.face(
                    [
                        [u - 0.234, y, z],
                        [u + 0.234, y, z],
                        [u + 0.234, y + 0.469, z],
                        [u - 0.234, y + 0.469, z],
                    ],
                    CHAR,
                    n,
                    PLAIN,
                );
                for k in 0..4 {
                    let y = y + 0.04 + 0.11 * k as f32;
                    b.stroke(
                        [u - 0.222, y, z + s * 0.014],
                        [u + 0.222, y, z + s * 0.014],
                        0.053,
                        CUT,
                        n,
                        WOOD,
                    );
                }
            }
        }
    }
    if shed {
        b.frame = WING;
        b.face(
            [
                [JOINT, wing.top, -R],
                [JOINT, wing.top, R],
                [JOINT, PLATE, R],
                [JOINT, PLATE, -R],
            ],
            PITCH,
            X,
            POST,
        );
        b.frame = ROOF;
    }
    coping(b, h, left);
    if h.roof == Roof::Eaves && matches!(h.trade, Trade::Inn | Trade::Home | Trade::Fish) {
        dormer(b, h, left);
    }
    if !matches!(
        h.trade,
        Trade::NetLoft | Trade::Sail | Trade::Mill | Trade::Store
    ) {
        stack(b, h, left);
    }
    b.turn = 0;
    b.frame = 0;
}

fn cover(b: &mut Mesh, h: House, p: Pitch, key: u64, wing: bool) {
    let toe = p.toe();
    let runs = if p.hip {
        vec![(toe, HIP), (HIP, 1.)]
    } else {
        vec![(toe, 1.)]
    };
    for (start, end) in runs {
        let surface = [
            p.at(start, -1.),
            p.at(start, 1.),
            p.at(end, 1.),
            p.at(end, -1.),
        ];
        if b.distant {
            let c = h.slate;
            b.poly(
                surface.map(|q| add(q, scale(Y, 0.05))),
                [wash(c, 0.84), wash(c, 0.95), c, wash(c, 0.91)],
                Y,
                SLATE,
            );
        } else {
            b.face(surface, CHAR, Y, WOOD);
        }
        b.face(
            surface.map(|q| sub(q, scale(Y, 0.074))),
            PITCH,
            scale(Y, -1.),
            WOOD,
        );
        for s in [-1., 1.] {
            if b.distant {
                let a = add(p.at(start, s), scale(Z, s * 0.076));
                let c = add(p.at(end, s), scale(Z, s * 0.076));
                let w = scale(Y, 0.091);
                b.face(
                    [sub(a, w), sub(c, w), add(c, w), add(a, w)],
                    OAK,
                    scale(Z, s),
                    WOOD,
                );
                continue;
            }
            b.beam(p.at(start, s), p.at(end, s), 0.152, OAK, WOOD);
            let edge = scale(Z, s * 0.078);
            b.stroke(
                add(p.at(start, s), edge),
                add(p.at(end, s), edge),
                0.045,
                CUT,
                scale(Z, s),
                WOOD,
            );
        }
    }
    let a = p.at(toe, -1.);
    let c = p.at(toe, 1.);
    b.face(
        [
            sub(a, scale(Y, 0.117)),
            sub(c, scale(Y, 0.117)),
            add(c, scale(Y, 0.092)),
            add(a, scale(Y, 0.092)),
        ],
        PITCH,
        p.normal(),
        WOOD,
    );
    if b.distant {
        return;
    }
    b.stroke(
        add(a, scale(p.normal(), 0.007)),
        add(c, scale(p.normal(), 0.007)),
        0.075,
        OAK,
        p.normal(),
        WOOD,
    );
    // The tails land inside the wall. Only their exposed ends cost geometry.
    for i in -3..=3 {
        let u = i as f32 * 0.289;
        let lo = add(p.at(toe + 0.009, u), [0., -0.113, 0.]);
        let hi = add(p.at(0.028, u), [0., -0.113, 0.]);
        // Under the deck only the sides, belly and sawn end are exposed.
        let c = if i % 3 == 0 { OAK } else { PITCH };
        let w = scale(Z, 0.058);
        let top = scale(Y, 0.053);
        let bottom = scale(Y, -0.076);
        for s in [-1., 1.] {
            let d = scale(w, s);
            b.face(
                [add(lo, top), add(hi, top), add(hi, bottom), add(lo, bottom)].map(|q| add(q, d)),
                c,
                scale(Z, s),
                WOOD,
            );
        }
        b.face(
            [sub(lo, w), add(lo, w), add(hi, w), sub(hi, w)].map(|q| add(q, bottom)),
            c,
            scale(Y, -1.),
            WOOD,
        );
        b.face(
            [
                sub(add(lo, top), w),
                add(add(lo, top), w),
                add(add(lo, bottom), w),
                sub(add(lo, bottom), w),
            ],
            wash(c, 1.14),
            p.normal(),
            END,
        );
    }
    // The largest slates are at the eave. A small half lap shifts alternate
    // courses. A few contiguous newer slabs trace a single repaired leak.
    let rows = if wing { 5 } else { 9 };
    let release = draw(key, 439);
    let side = if p.edge < p.peak { 3 } else { 1 };
    let wall = (b.turn + side) % 4;
    let water = h.drip(wall).unwrap() / VERGE * if side == 3 { 1. } else { -1. };
    let cut = |i: i32| {
        if p.hip && i >= 5 {
            HIP + (1. - HIP) * (i - 5) as f32 / 4.
        } else {
            let t = if p.hip {
                i as f32 / 5.
            } else {
                i as f32 / rows as f32
            };
            let end = if p.hip { HIP } else { 1. };
            toe + (end - toe) * t * (1.19 - 0.19 * t)
        }
    };
    for row in 0..rows {
        let start = cut(row);
        let end = cut(row + 1);
        let key = wire::stream(key, 10 + row as u64);
        let count = (10. + 2. * row as f32 / rows as f32).round() as i32;
        let offset = (row % 2) as f32 * 0.5;
        let split = |i: i32| {
            if i == 0 {
                -1.
            } else if i == count {
                1.
            } else {
                (i as f32 - offset + 0.32 * (draw(key, i as u64) - 0.5)) * 2.
                    / (count as f32 - offset)
                    - 1.
            }
        };
        for i in 0..count {
            let u = split(i) + 0.0023;
            let v = split(i + 1) - 0.0023;
            let center = (u + v) * 0.5;
            let noise = draw(key, 42 + i as u64);
            let lap = 0.074 + (noise - 0.5) * 0.023;
            let overhang = if row == 0 {
                0.015 * noise / (p.edge - p.peak).abs()
            } else {
                0.
            };
            let lo = |t| add(p.at(start - overhang, t), [0., lap, 0.]);
            let hi = |t| add(p.at(end, t), [0., 0.029, 0.]);
            let leak = (center - water).abs();
            let replaced = leak < 0.20 && (row == 3 || (row == 4 && release > 0.43));
            // Wind scours the crest. Water from the repair holds along
            // the lower laps, feeding dull moss towards the splash course.
            // Use the same wall-space runoff as the stone and lime below.
            let course = row as f32 / (rows - 1) as f32;
            let along = center * VERGE * if side == 3 { 1. } else { -1. };
            let wet = h.dampness(wall, along) * (1. - course).powi(2);
            let c = wash(h.slate, 0.83 + 0.19 * noise + 0.15 * course);
            let c = if replaced {
                mix(c, 0x90a49f, 0.41)
            } else {
                mix(c, 0x4f5937, wet * 0.71)
            };
            let tip = mix(c, 0xc7ab75, wet * noise * 0.48);
            let bed = mix(c, 0x263835, wet * 0.66);
            b.poly(
                [lo(u), lo(v), hi(v), hi(u)],
                [wash(tip, 1.11), c, wash(bed, 0.77), wash(bed, 0.89)],
                Y,
                SLATE,
            );
            // One bevel on the broken drip edge. Elsewhere the common
            // sheathing closes the overlap instead of six faces per slate.
            if row == 0 || (row <= 2 && noise > 0.70) {
                let normal = p.normal();
                b.face(
                    [lo(u), lo(v), p.at(start, v), p.at(start, u)],
                    wash(c, 0.64),
                    normal,
                    SLATE,
                );
            }
        }
    }
}

fn hip_end(b: &mut Mesh, h: House, left: Pitch, right: Pitch, s: f32) {
    let n = scale(Z, s);
    let peak = left.at(1., s);
    let a = left.at(HIP, s);
    let c = right.at(HIP, s);
    let point = |t: f32, u: f32| {
        add(
            add(scale(a, (1. - t) * (1. - u)), scale(c, (1. - t) * u)),
            scale(peak, t),
        )
    };
    if b.distant {
        b.poly(
            [a, c, peak],
            [h.slate, wash(h.slate, 0.85), wash(h.slate, 0.96)],
            n,
            SLATE,
        );
        b.face([a, c, peak], PITCH, scale(n, -1.), WOOD);
        b.stroke(a, c, 0.145, OAK, n, WOOD);
        return;
    }
    b.face([a, c, peak], CHAR, n, WOOD);
    b.face([a, c, peak], PITCH, scale(n, -1.), WOOD);
    b.beam(a, c, 0.13, OAK, WOOD);
    for i in 0..4 {
        let t = i as f32 / 5.;
        let count = 6 - i;
        for j in 0..count {
            let u = j as f32 / count as f32;
            let v = (j + 1) as f32 / count as f32;
            let lap = add(scale(n, 0.06), [0., 0.035, 0.]);
            let c = wash(h.slate, 0.94 + (j % 3) as f32 * 0.063);
            b.poly(
                [
                    add(point(t, u), lap),
                    add(point(t, v), lap),
                    add(point(t + 0.2, v), scale(n, 0.019)),
                    add(point(t + 0.2, u), scale(n, 0.019)),
                ],
                [c, wash(c, 1.03), wash(c, 0.71), wash(c, 0.82)],
                n,
                SLATE,
            );
        }
    }
    b.face(
        [point(0.8, 0.), point(0.8, 1.), peak].map(|p| add(p, scale(n, 0.031))),
        h.slate,
        n,
        SLATE,
    );
    for q in [a, c] {
        b.beam(q, peak, 0.164, 0x685347, WOOD);
    }
}

fn coping(b: &mut Mesh, h: House, p: Pitch) {
    let run = p.run(1.) + 0.08;
    let c = mix(h.slate, 0x994d30, 0.30);
    // Roll the kit's tile section over the join shared by both pitches.
    // The lower edges bed into the slates. Weather reaches the crown
    // before the two sheltered shoulders.
    let shape = quaternius::ridge().map(|[x, y]| {
        [
            p.peak + (x + 0.001) * 0.535,
            p.top + (y - 0.512) * 0.846 + 0.156,
            0.,
        ]
    });
    let pieces = if b.distant { 1 } else { 7 };
    for i in 0..pieces {
        let z = -run + 2. * run * i as f32 / pieces as f32;
        let end = z + 2. * run / pieces as f32;
        let c = wash(c, 0.89 + 0.19 * draw(h.seed, 0x730 + i));
        let at = |q: Point, z: f32| [q[0], q[1], z];
        for [a, d] in shape.array_windows().copied() {
            let shade = |q: Point| wash(c, 1.04 + (q[1] - p.top) * 0.91);
            b.poly(
                [at(a, z), at(a, end), at(d, end), at(d, z)],
                [
                    wash(shade(a), 0.76),
                    shade(a),
                    shade(d),
                    wash(shade(d), 0.79),
                ],
                Y,
                SLATE,
            );
        }
    }
    for s in [-1., 1.] {
        for i in 1..4 {
            b.face(
                [shape[0], shape[i], shape[i + 1]].map(|q| add(q, scale(Z, s * run))),
                c,
                scale(Z, s),
                SLATE,
            );
        }
    }
}

// The extra light over the public room comes through a short cross gable.
// Its two valleys intersect the same slate pitch used for the main roof.
fn dormer(b: &mut Mesh, h: House, p: Pitch) {
    let inn = h.trade == Trade::Inn;
    let x = p.edge + 0.176;
    let center = if inn { -0.73 } else { 0.78 };
    let half = if inn { 0.954 } else { 0.73 };
    let floor = p.level(x);
    let top = floor + if inn { 0.83 } else { 0.69 };
    let ridge = top + 0.514;
    let back = |y: f32| p.x((y - p.heel) / (p.top - p.heel));
    let outer = |u: f32, y: f32| [x, y, center + u];
    let outward = scale(X, -1.);
    let render = if inn { h.plaster } else { OAK };
    b.poly(
        [
            outer(-half, floor),
            outer(half, floor),
            outer(half, top),
            outer(-half, top),
        ],
        [
            wash(render, 0.58),
            render,
            wash(render, 0.74),
            wash(render, 0.67),
        ],
        outward,
        LIME,
    );
    b.face(
        [outer(-half, top), outer(half, top), outer(0., ridge)],
        h.paint,
        outward,
        WOOD,
    );
    for s in [-1., 1.] {
        let side = half * s;
        let corner = outer(side, top);
        b.poly(
            [
                outer(side, floor - 0.02),
                corner,
                [back(top), top, center + side],
            ],
            [PITCH, OAK, wash(OAK, 0.62)],
            scale(Z, s),
            WOOD,
        );
        let eave = [x - 0.156, top - 0.056, center + side + s * 0.105];
        let peak = [x - 0.156, ridge, center];
        let at = |t: f32| add(scale(eave, 1. - t), scale(peak, t));
        let rows = if b.distant { 1 } else { 4 };
        for i in 0..rows {
            let a = at(i as f32 / rows as f32);
            let c = at((i + 1) as f32 / rows as f32);
            let valley = |q: Point| [back(q[1]), q[1], q[2]];
            let col = wash(h.slate, 0.95 + 0.065 * (i % 2) as f32);
            b.poly(
                [a, c, valley(c), valley(a)],
                [col, wash(col, 0.78), wash(col, 0.73), col],
                Y,
                SLATE,
            );
        }
        if !b.distant {
            b.beam(eave, peak, 0.107, OAK, WOOD);
            b.beam(
                [back(ridge), ridge, center],
                [back(top), top, center + side],
                0.104,
                IRON,
                PLAIN,
            );
        }
    }
    let mullion = if b.distant {
        1
    } else if inn {
        5
    } else {
        3
    };
    for i in 0..mullion {
        let pitch = half * 1.49 / mullion as f32;
        let a = -0.745 * half + i as f32 * pitch;
        let c = a + pitch - 0.048;
        let lo = floor + 0.173;
        let hi = top - 0.088;
        b.poly(
            [outer(a, lo), outer(c, lo), outer(c, hi), outer(a, hi)]
                .map(|q| add(q, scale(outward, 0.021))),
            [0x233438, 0x2e4045, 0x657273, 0x414f52],
            outward,
            PLAIN,
        );
    }
    if !b.distant {
        b.block(
            [x - 0.048, floor + 0.141, center],
            [0.181, 0.074, half * 1.81],
            CUT,
            WOOD,
        );
        b.beam(
            [x - 0.158, ridge, center],
            [back(ridge), ridge, center],
            0.104,
            PITCH,
            WOOD,
        );
    }
}

fn stack(b: &mut Mesh, h: House, p: Pitch) {
    // Rubble throat, sloping apron, two drip courses and a soot-black mouth.
    // The fish smoker's wider flue rises further clear of the ridge.
    let smoke = h.trade == Trade::Smoke;
    let x = p.peak - if smoke { 0.86 } else { 0.63 };
    let z = if h.trade == Trade::Inn {
        1.05
    } else {
        -1.35 + draw(h.seed, 12) * 0.58
    };
    let r = if smoke { 0.40 } else { 0.28 };
    let foot = p.level(x - r) - 0.14;
    let top = p.top + if smoke { 0.92 } else { 0.53 };
    let c = if smoke { 0x87786b } else { 0xb59c80 };
    b.block(
        [x, (foot + top) * 0.5, z],
        [r * 2., top - foot, 0.57],
        c,
        STONE,
    );
    if b.distant {
        b.block(
            [x, top + 0.03, z],
            [r * 2. + 0.138, 0.276, 0.71],
            wash(c, 0.73),
            STONE,
        );
        return;
    }
    let flashing = |u: f32, v: f32| [x + u, p.level(x + u) + 0.092, z + v];
    b.face(
        [
            flashing(-r - 0.12, -0.42),
            flashing(-r - 0.12, 0.42),
            flashing(r + 0.093, 0.42),
            flashing(r + 0.093, -0.42),
        ],
        IRON,
        Y,
        PLAIN,
    );
    for y in [top - 0.27, top] {
        b.block(
            [x, y, z],
            [r * 2. + 0.138, 0.112, 0.71],
            wash(c, 0.77),
            STONE,
        );
    }
    b.block(
        [x, top + 0.11, z],
        [r * 2. + 0.04, 0.116, 0.62],
        wash(c, 0.88),
        STONE,
    );
    b.face(
        [
            [x - r * 0.77, top + 0.17, z - 0.197],
            [x + r * 0.77, top + 0.17, z - 0.197],
            [x + r * 0.77, top + 0.17, z + 0.197],
            [x - r * 0.77, top + 0.17, z + 0.197],
        ],
        0x211f24,
        Y,
        PLAIN,
    );
    for s in [-1., 1.] {
        let x = x + r * s;
        b.poly(
            [
                [x + s * 0.003, p.level(x) + 0.073, z - 0.28],
                [x + s * 0.003, p.level(x) + 0.073, z + 0.26],
                [x + s * 0.003, top - 0.25, z + 0.11],
                [x + s * 0.003, top - 0.25, z - 0.103],
            ],
            [wash(c, 0.92), c, wash(c, 0.71), wash(c, 0.58)],
            scale(X, s),
            STONE,
        );
    }
}
