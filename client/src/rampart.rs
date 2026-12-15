//! The enclosing works. Fit the same stone sections to the surveyed solids
//! on both sides. The four lift houses have different broken skylines, and
//! the missing ray on each seal points to its gate on a map of the valley.
use super::paint::*;
use bevy::prelude::Vec3;
use wire::{
    Block, Layout,
    valley::{self, LIFT, PORTALS, Portal},
};

const JOINT: u32 = 0x16242b;
const IRON: u32 = 0x314147;
const SHALE: u32 = 0x576363;
const CHALK: u32 = 0x90958a;
const PATINA: u32 = 0x547569;
const BRASS: u32 = 0xc48747;

pub(super) fn build(m: &Layout) -> Paint {
    let mut b = Paint::default();
    for r in valley::walls(m.seed) {
        stone(&mut b, r);
    }
    for (i, gate) in valley::gates(m.seed).iter().enumerate() {
        frame(&mut b, i, gate);
    }
    b
}

fn stone(b: &mut Paint, r: &Block) {
    let o = v(r.center.x, 0., r.center.z);
    let (across, normal, w, d) = if r.half.x > r.half.z {
        (X, Z, r.half.x, r.half.z)
    } else {
        (Z, X, r.half.z, r.half.x)
    };
    // The survey overlaps consecutive endpoints by six metres. Keep that
    // joint solid, but recess the returns 8 mm and taper the broad faces by
    // height so adjacent courses never flash between coplanar colours.
    let u = across * (w - 0.008);
    let z = normal * (d - r.top * 0.0004);
    let top = o + Y * r.top;
    let foot = o - Y * 48.;
    // Sun-bleached crowns above deep blue cuts. Keep the outer maze to
    // five quads per pier, even where the closest lane is out of sight.
    let pale = tint(CHALK, (0.67 + r.top * 0.003).clamp(0.65, 1.13));
    b.face(
        &[top - u - z, top + u - z, top + u + z, top - u + z],
        &[pale],
        Y,
    );
    for side in [-1., 1.] {
        let end = u * side;
        b.face(
            &[foot + end - z, foot + end + z, top + end + z, top + end - z],
            &[JOINT, JOINT, IRON, IRON],
            end,
        );
        let n = normal * side;
        let front = z * side;
        b.face(
            &[
                foot + front - u,
                foot + front + u,
                top + front + u,
                top + front - u,
            ],
            &[JOINT, JOINT, pale, pale],
            n,
        );
        // The valley side is faced with overhanging, stepped castings.
        // Keep every projection above the player's reach.
        let delta = r.center - valley::CENTRE;
        let facing = if n.x != 0. {
            (delta.x + n.x * valley::HALF.x).abs() <= d + 4. && delta.z.abs() <= valley::HALF.z + w
        } else {
            (delta.z + n.z * valley::HALF.z).abs() <= d + 4. && delta.x.abs() <= valley::HALF.x + w
        };
        if facing && w > 3. {
            casting(b, o + front, across, n, w, r.top);
        }
    }
}

fn casting(b: &mut Paint, q: Vec3, x: Vec3, n: Vec3, w: f32, h: f32) {
    let width = x * (w - 3.15);
    let pale = tint(CHALK, (h * 0.011).clamp(0.75, 1.04));
    let shoulder = q + Y * (h * 0.43) + n * 0.51;
    let toe = q + Y * 8. + n * 0.04;
    let lip = q + Y * (h - 2.8) + n * 1.53;
    let crown = q + Y * h;
    for (a, c, low, high) in [
        (toe, shoulder, 0x364448, SHALE),
        (shoulder, lip, 0x45565b, pale),
        (lip, crown, pale, CHALK),
    ] {
        b.face(
            &[a - width, a + width, c + width, c - width],
            &[tint(low, 0.78), low, high, tint(high, 0.78)],
            n,
        );
        for end in [-width, width] {
            let back = |p: Vec3| p - n * (p - q).dot(n) - n * 0.04;
            b.face(
                &[a + end, c + end, back(c) + end, back(a) + end],
                &[IRON, SHALE, IRON, JOINT],
                end,
            );
        }
    }
    // Only a drainage break interrupts the monolith. Taper the mineral
    // stains and surviving creepers from the same broken gutter. Inspired
    // by Dorsey et al., https://graphics.stanford.edu/papers/flow/
    let gutter = width * ((h * 0.028 - 2.25).clamp(-0.73, 0.73));
    let root = lip + gutter + n * 0.055;
    let water = shoulder - lip;
    let breadth = w.min(11.);
    // Salts and damp collect in a dark skirt beneath the same drain.
    let foot = q + gutter + n * 0.026;
    let band = x * (breadth * 0.23);
    b.face(
        &[
            foot - band - Y * 20.,
            foot + band - Y * 20.,
            foot + band * 0.49 + Y * 7.9,
            foot - band * 0.62 + Y * 7.9,
        ],
        &[JOINT, IRON, 0x414f47, 0x2b393b],
        n,
    );
    for (start, span, length, color) in [
        (-0.24, 0.13, 0.44, 0x475754),
        (-0.11, 0.23, 0.97, 0x344447),
        (0.12, 0.07, 0.62, 0x47564e),
        (0.21, 0.025, 0.35, 0x636e5d),
    ] {
        let a = root + x * (start * breadth);
        let span = x * (span * breadth);
        b.face(
            &[
                a,
                a + span,
                a + span * 0.83 + water * length,
                a + span * 0.34 + water * (length * 0.81),
            ],
            &[color, color, SHALE, 0x4b5554],
            n,
        );
    }
    for (offset, reach, cover) in [(-0.14, 0.15, 0.1), (0.01, 0.31, 0.14), (0.15, 0.19, 0.05)] {
        let a = root + x * (offset * breadth) + n * 0.18;
        let c = a + water * reach + x * 0.21;
        let side = x * (cover * breadth);
        b.face(
            &[a - side, a + side, c + side * 0.45, c - side * 0.53],
            &[0x778040, 0x626c39, 0x2f4538, 0x35442a],
            n,
        );
        b.face(
            &[c - side * 0.53, c + side * 0.45, c - Y * (cover * h * 0.46)],
            &[0x35442a, 0x2f4538, 0x53633a],
            n,
        );
    }
}

// Both faces of the machinery share one compass. The deep sockets around
// the lifting slab leave its bottom edge visible all the way to the stop.
fn axes(p: &Portal) -> (Vec3, Vec3) {
    let n = v(p.outward.x, 0., p.outward.z);
    (Y.cross(n), n)
}

fn jamb_depth(i: usize) -> f32 {
    if i == 0 { 1.06 } else { 2.82 }
}

// The lantern hangs just forward of a crossbar joining the two gauge posts.
// Even in the narrow gallery the back of the cage clears the moving relief.
pub(super) fn lamp_center(i: usize, face: f32) -> Vec3 {
    let p = PORTALS[i];
    let n = axes(&p).1 * face;
    v(p.center.x, p.base + LIFT + 0.42, p.center.z) + n * (jamb_depth(i) + 0.29)
}

fn lantern(b: &mut Paint, i: usize, face: f32) {
    let (x, z) = axes(&PORTALS[i]);
    let n = z * face;
    let c = lamp_center(i, face);
    b.slab(
        c + Y * 0.42 - n * 0.29,
        x * (2. * PORTALS[i].half_width + 0.32),
        Y * 0.26,
        n * 0.34,
        IRON,
    );
    b.spar(c + Y * 0.19, c + Y * 0.38, 0.49, 0.22, PATINA, 8);
    b.spar(c - Y * 0.24, c + Y * 0.19, 0.24, 0.36, 0xffd88a, 8);
    b.spar(c - Y * 0.32, c - Y * 0.23, 0.22, 0.31, BRASS, 8);
    for rib in [x, -x, n, -n] {
        b.beam(
            c - Y * 0.24 + rib * 0.26,
            c + Y * 0.2 + rib * 0.38,
            0.047,
            JOINT,
        );
    }
}

fn frame(b: &mut Paint, i: usize, p: &Portal) {
    let (x, z) = axes(p);
    let o = v(p.center.x, p.base, p.center.z);
    let w = p.half_width;
    if i >= PORTALS.len() {
        // Recessed cheeks fit inside the six-metre wall. The slot between
        // them receives the full raised shutter without a tower or beacon.
        let top = LIFT * 2. + 1.12;
        let bottom = LIFT + 0.08;
        for n in [z, -z] {
            b.slab(
                o + Y * ((top + bottom) * 0.5) + n * 1.89,
                x * (2. * w),
                Y * (top - bottom),
                n * 1.94,
                IRON,
            );
            for side in [-1., 1.] {
                let foot = o + x * (side * (w + 0.125)) + n * 3.01;
                b.slab(foot + Y * 3., x * 0.24, Y * 6., n * 0.16, JOINT);
            }
        }
        b.slab(
            o + Y * (top + 0.18),
            x * (2. * w),
            Y * 0.36,
            z * 5.72,
            SHALE,
        );
        return;
    }
    // The north lift slots into the old root-bound throat.
    if i != 0 {
        let (left, right, head) = [
            (0., 0., 0.),
            (122., 94., 48.),
            (91., 101., 75.),
            (76., 126., 32.),
        ][i];
        let depth = z * 7.2;
        for (s, h) in [(-1., left), (1., right)] {
            let pier = o + x * (s * (w + 3.1));
            b.slab(
                pier + Y * ((h + 6.) * 0.5),
                x * 6.2,
                Y * (h - 6.),
                depth,
                SHALE,
            );
            b.slab(
                pier + x * (s * 1.3) + Y * (h - 2.),
                x * 3.56,
                Y * 14.,
                z * 6.92,
                IRON,
            );
        }
        b.slab(
            o + Y * (head + 11.) * 0.5,
            x * (2. * w),
            Y * (head - 11.),
            depth,
            IRON,
        );
        for n in [z, -z] {
            // A continuous throat above the opening receives the lift.
            b.slab(o + n * 2.3 + Y * 8.5, x * (2. * w), Y * 5., n * 2.6, JOINT);
            for (s, h) in [(-1., left), (1., right)] {
                let q = o + n * 3.6 + x * (s * (w + 2.13));
                let apex = q + Y * (h - 2.2);
                let knee = q + Y * 13. + n * 2.83;
                let u = x * 1.74;
                b.face(
                    &[knee - u, knee + u, apex + u, apex - u],
                    &[IRON, SHALE, CHALK, SHALE],
                    n,
                );
                for end in [-u, u] {
                    b.face(
                        &[knee + end, apex + end, q + end + Y * 6.],
                        &[IRON, SHALE, JOINT],
                        end,
                    );
                }
                b.slab(q + Y * 9.3 + n, x * 4.32, Y * 6.8, n * 3., SHALE);
                b.slab(q + Y * 7.5 + n * 2.52, x * 0.57, Y * 2.95, n * 0.21, PATINA);
            }
            b.slab(
                o + n * 4.17 + Y * 8.,
                x * (2. * w + 2.2),
                Y * 4.18,
                n * 1.7,
                SHALE,
            );
            b.slab(
                o + n * 4.91 + Y * 10.31,
                x * (2. * w + 6.2),
                Y * 0.68,
                n * 1.6,
                IRON,
            );
            seal(b, o + n * 5.04 + Y * 8., x, n, 1.73, i);
        }
    }
    for side in [-1., 1.] {
        lantern(b, i, side);
        for n in [z, -z] {
            let a = o + n * jamb_depth(i) + x * (side * (w + 0.16));
            b.slab(a + Y * 2.99, x * 0.32, Y * 6.06, n * 0.46, JOINT);
            b.slab(
                a + Y * 2.98 + n * 0.235,
                x * 0.098,
                Y * 5.94,
                n * 0.036,
                BRASS,
            );
            for h in [0.22, 1.22, 2.22, 3.22, 4.22, 5.22] {
                let at = a + Y * h + n * 0.258;
                let half = x * 0.14;
                let up = Y * 0.072;
                b.face(
                    &[at - half, at + half, at + half + up, at - half + up],
                    &[JOINT, JOINT, CHALK, PATINA],
                    n,
                );
            }
        }
    }
}

// Broken bronze sun in a dark, faceted well. Reuse its outline on the
// stone header, so the crossing is identifiable with the gate raised.
fn seal(b: &mut Paint, center: Vec3, x: Vec3, n: Vec3, r: f32, gate: usize) {
    const RIM: [(f32, f32); 8] = [
        (0., 1.),
        (0.71, 0.71),
        (1., 0.),
        (0.71, -0.71),
        (0., -1.),
        (-0.71, -0.71),
        (-1., 0.),
        (-0.71, 0.71),
    ];
    let point = |j: usize| {
        let (dx, dy) = RIM[j % 8];
        (x * dx + Y * dy) * r
    };
    let center = center + n * 0.004;
    for j in 0..8 {
        let (a, c) = (point(j), point(j + 1));
        let rim = center + n * 0.014;
        b.face(&[center, center + a, center + c], &[JOINT, IRON, JOINT], n);
        b.face(
            &[
                center + a * 0.79,
                center + c * 0.79,
                rim + c * 0.94,
                rim + a * 0.94,
            ],
            &[PATINA, IRON, BRASS, PATINA],
            n,
        );
        if j != gate * 2 {
            let tip = rim + a * 0.74;
            let shaft = rim + a * 0.32;
            let flare = (point(j + 2)) * 0.14;
            b.face(
                &[tip, shaft + flare, rim + n * 0.008, shaft - flare],
                &[BRASS, 0xe2b976, PATINA, 0x925838],
                n,
            );
        }
    }
}

pub(super) fn door(index: usize, gate: &Portal) -> Paint {
    let mut b = Paint::default();
    let (x, z) = axes(gate);
    let w = gate.half_width - 0.01;
    let outer = index >= PORTALS.len();
    let metal = if outer { 0x765642 } else { BRASS };
    let height = LIFT + 1.;
    b.slab(Y * (height * 0.5), x * (w * 2.), Y * height, z * 1.4, JOINT);
    for n in [z, -z] {
        for side in [-1., 1.] {
            let u = x * side;
            let rail = n * 0.75 + u * (w - 0.15);
            b.slab(
                rail + Y * (height * 0.5),
                x * 0.25,
                Y * height,
                n * 0.1,
                if outer { IRON } else { PATINA },
            );
            let breadth = w - 0.34;
            let plate = n * 0.735 + u * (0.03 + breadth * 0.5);
            for (a, c, color) in [
                (0.27, 1.12, IRON),
                (1.15, 3.71, SHALE),
                (3.74, height, IRON),
            ] {
                b.slab(
                    plate + Y * ((a + c) * 0.5),
                    x * breadth,
                    Y * (c - a),
                    n * 0.07,
                    color,
                );
            }
            for y in [0.47, 1.36, 3.47, 4.02] {
                let p = rail - u * 0.36 + Y * y;
                b.spar(p, p + n * 0.05, 0.091, 0.072, metal, 6);
                if outer {
                    // A thin run of oxide hangs from the actual ironwork.
                    let stain = p + n * 0.027;
                    let tip = stain - Y * (y * 0.34);
                    b.face(
                        &[stain - u * 0.062, stain + u * 0.048, tip],
                        &[metal, metal, IRON],
                        n,
                    );
                }
            }
        }
        b.slab(n * 0.75 + Y * 0.12, x * (w * 2.), Y * 0.24, n * 0.1, IRON);
        b.slab(
            n * 0.764 + Y * 0.28,
            x * (w * 2.),
            Y * 0.045,
            n * 0.066,
            metal,
        );
        if !outer {
            seal(&mut b, n * 0.772 + Y * 2.43, x, n, w.min(2.) * 0.62, index);
        }
    }
    b
}

#[cfg(test)]
mod tests {
    use super::*;
    use bevy::prelude::Mesh;

    fn surveyed_gates() -> impl Iterator<Item = (usize, Portal)> {
        (0..valley::PAGES as u64).flat_map(|seed| {
            valley::gates(seed)
                .into_iter()
                .enumerate()
                .filter(move |(i, _)| seed == 0 || *i >= PORTALS.len())
        })
    }

    #[test]
    fn raised_and_lowered_relief_fits_each_physical_slab() {
        for (i, p) in surveyed_gates() {
            let (x, z) = axes(&p);
            let mesh = door(i, &p).mesh();
            let vertices = mesh
                .attribute(Mesh::ATTRIBUTE_POSITION)
                .unwrap()
                .as_float3()
                .unwrap();
            let mut low = LIFT;
            let mut high = 0.0_f32;
            for &[u, y, depth] in vertices {
                let a = v(u, y, -depth);
                assert!(a.dot(x).abs() <= p.half_width - 0.0099);
                assert!(a.dot(z).abs() <= 0.8001);
                low = low.min(y);
                high = high.max(y);
            }
            assert!(low.abs() < 0.0001 && (high - LIFT - 1.).abs() < 0.0001);
            assert!(vertices.len() <= 1700);
        }
    }

    #[test]
    fn enclosing_stone_budget() {
        for seed in [7, 14, 31] {
            let mesh = build(&Layout {
                seed,
                ..Layout::default()
            })
            .mesh();
            let triangles = mesh.indices().unwrap().len() / 3;
            assert!(
                triangles <= 30_000,
                "seed {seed} has {triangles} stone triangles"
            );
        }
    }

    #[test]
    fn gate_frames_leave_the_swept_volume_empty() {
        for (i, p) in surveyed_gates() {
            let mut house = Paint::default();
            frame(&mut house, i, &p);
            let mesh = house.mesh();
            for &[x, y, depth] in mesh
                .attribute(Mesh::ATTRIBUTE_POSITION)
                .unwrap()
                .as_float3()
                .unwrap()
            {
                let (offset, side) = p.offset(wire::p(x, -depth));
                assert!(
                    side >= p.half_width - 0.001
                        || (y >= p.base + LIFT
                            && (offset.abs() > 0.8 || y >= p.base + LIFT * 2. + 1.))
                );
            }
        }
    }
}
