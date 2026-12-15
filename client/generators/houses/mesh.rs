//! Small offline mesh writer. Caps and contact faces hidden in the wall
//! never enter the kit. The same snapping is used for gallery and export.
use super::kit::{Face, Point, TRIANGLE};

pub const X: Point = [1., 0., 0.];
pub const Y: Point = [0., 1., 0.];
pub const Z: Point = [0., 0., 1.];
pub const PLAIN: u8 = 0;
pub const SLATE: u8 = 1;
pub const LIME: u8 = 2;
pub const STONE: u8 = 3;
pub const WOOD: u8 = 4;
pub const END: u8 = 5;
// House-local tag. The shell reader removes the catch on a vacant
// counter and restores PLAIN on a working one before material upload.
pub const CATCH: u8 = 6;
pub const CLOTH: u8 = 7;
pub const POST: u8 = 8;

pub fn add(a: Point, b: Point) -> Point {
    std::array::from_fn(|i| a[i] + b[i])
}
pub fn sub(a: Point, b: Point) -> Point {
    std::array::from_fn(|i| a[i] - b[i])
}
pub fn scale(v: Point, s: f32) -> Point {
    v.map(|x| x * s)
}
fn dot(a: Point, b: Point) -> f32 {
    a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
}
pub fn cross([x, y, z]: Point, [a, b, c]: Point) -> Point {
    [y * c - z * b, z * a - x * c, x * b - y * a]
}
fn unit(v: Point) -> Point {
    scale(v, 1. / dot(v, v).sqrt())
}

pub fn mix(a: u32, b: u32, t: f32) -> u32 {
    let channel = |i: u32| {
        let c = |p: u32| ((p >> i) & 255) as f32;
        (c(a) + (c(b) - c(a)) * t).clamp(0., 255.) as u32
    };
    channel(16) << 16 | channel(8) << 8 | channel(0)
}
pub fn wash(c: u32, t: f32) -> u32 {
    mix(0, c, t)
}

// Independent decisions, no order-dependent random stream.
pub fn draw(seed: u64, key: u64) -> f32 {
    (wire::stream(seed, key) >> 40) as f32 / 16_777_216.
}

#[derive(Default)]
pub struct Mesh {
    pub faces: Vec<Face>,
    pub distant: bool,
    // +Z front, +X return, -Z back, -X return.
    pub turn: u8,
    pub frame: u8,
}

impl Mesh {
    pub fn triangles(&self) -> usize {
        self.faces.iter().map(|face| face.len() - 2).sum()
    }

    pub fn poly<const N: usize>(
        &mut self,
        p: [Point; N],
        colors: [u32; N],
        normal: Point,
        material: u8,
    ) {
        assert!(N == 3 || N == 4);
        assert!(self.frame <= 0xc0 && self.frame & 0x1f == 0);
        let toward = dot(cross(sub(p[1], p[0]), sub(p[2], p[0])), normal);
        assert!(toward.abs() > 1e-8, "edge on face {p:?} {normal:?}");
        let mut f = Face {
            control: material | self.frame | if N == 3 { TRIANGLE } else { 0 },
            points: [[0.; 3]; 4],
            colors: [0; 4],
        };
        for (i, [x, y, z]) in p.into_iter().enumerate() {
            let j = if toward < 0. && i != 0 { N - i } else { i };
            let q = match self.turn {
                0 => [x, y, z],
                1 => [z, y, -x],
                2 => [-x, y, -z],
                3 => [-z, y, x],
                _ => unreachable!(),
            };
            f.points[j] = q.map(|u| {
                assert!(u.is_finite() && u.abs() < 8.);
                (u * 1000.).round() / 1000.
            });
            f.colors[j] = colors[i];
        }
        let [a, b, c, d] = f.points;
        let first = cross(sub(b, a), sub(c, a));
        let second = if N == 4 {
            cross(sub(c, a), sub(d, a))
        } else {
            first
        };
        assert!(
            dot(first, second) > 1e-13,
            "degenerate or folded face {p:?}"
        );
        self.faces.push(f);
    }

    pub fn face<const N: usize>(&mut self, p: [Point; N], c: u32, normal: Point, mat: u8) {
        self.poly(p, [c; N], normal, mat);
    }

    /// Painted elevation or board, bottom then top colour.
    pub fn panel(
        &mut self,
        [l, r]: [f32; 2],
        [b, t]: [f32; 2],
        z: f32,
        [lo, hi]: [u32; 2],
        mat: u8,
    ) {
        assert!(l < r && b < t, "bad panel {l}..{r} {b}..{t}");
        self.poly(
            [[l, b, z], [r, b, z], [r, t, z], [l, t, z]],
            [lo, lo, hi, hi],
            Z,
            mat,
        );
    }

    fn solid(&mut self, o: Point, axes: [Point; 3], c: u32, mat: u8, open_back: bool) {
        for i in 0..3 {
            let grain = match (mat, i) {
                (WOOD, 0) | (POST, 1) => END,
                _ => mat,
            };
            for sign in [-1., 1.] {
                if open_back && i == 2 && sign < 0. {
                    continue;
                }
                let n = scale(axes[i], sign);
                let center = add(o, scale(n, 0.5));
                let a = scale(axes[(i + 1) % 3], 0.5);
                let b = scale(axes[(i + 2) % 3], 0.5);
                let shade = if grain == END {
                    0.85
                } else if n[1] < 0. {
                    0.91
                } else {
                    1.
                };
                self.face(
                    [
                        sub(sub(center, a), b),
                        add(sub(center, b), a),
                        add(add(center, a), b),
                        add(sub(center, a), b),
                    ],
                    wash(c, shade),
                    n,
                    grain,
                );
            }
        }
    }

    pub fn block(&mut self, o: Point, [w, h, d]: Point, c: u32, mat: u8) {
        assert!(w > 0. && h > 0. && d > 0.);
        self.solid(o, [[w, 0., 0.], [0., h, 0.], [0., 0., d]], c, mat, false);
    }

    /// Stock let into a vertical surface.
    pub fn trim(&mut self, o: Point, [w, h, d]: Point, c: u32, mat: u8) {
        assert!(w > 0. && h > 0. && d > 0.);
        if self.distant {
            self.panel(
                [o[0] - w * 0.5, o[0] + w * 0.5],
                [o[1] - h * 0.5, o[1] + h * 0.5],
                o[2] + d * 0.5,
                [wash(c, 0.87), c],
                mat,
            );
            return;
        }
        self.solid(o, [[w, 0., 0.], [0., h, 0.], [0., 0., d]], c, mat, true);
    }

    /// Both ends are housed in rails. The cheeks turn back into the reveal.
    pub fn stile(&mut self, [x, y, z]: Point, [w, h, d]: Point, c: u32) {
        let [l, r] = [x - w * 0.5, x + w * 0.5];
        let [lo, hi] = [y - h * 0.5, y + h * 0.5];
        let [back, front] = [z - d * 0.5, z + d * 0.5];
        self.panel([l, r], [lo, hi], front, [wash(c, 0.79), c], POST);
        if !self.distant {
            for (u, s) in [(l, -1.), (r, 1.)] {
                self.poly(
                    [[u, lo, back], [u, lo, front], [u, hi, front], [u, hi, back]],
                    [wash(c, 0.66), c, c, wash(c, 0.72)],
                    scale(X, s),
                    POST,
                );
            }
        }
    }

    pub fn beam(&mut self, a: Point, b: Point, w: f32, c: u32, mat: u8) {
        let along = sub(b, a);
        let u = unit(cross(
            along,
            if unit(along)[1].abs() < 0.95 { Y } else { Z },
        ));
        self.solid(
            scale(add(a, b), 0.5),
            [along, scale(u, w), scale(unit(cross(along, u)), w)],
            c,
            mat,
            false,
        );
    }

    /// Thin grain, caulking and lashings only visible from the exposed side.
    pub fn stroke(&mut self, a: Point, b: Point, w: f32, c: u32, n: Point, mat: u8) {
        let d = scale(unit(cross(sub(b, a), n)), w * 0.5);
        self.face([sub(a, d), sub(b, d), add(b, d), add(a, d)], c, n, mat);
    }
}
