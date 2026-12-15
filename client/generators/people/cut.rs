//! Loft cross-sections and sweep curved seams in local +Z. Keep one vertex
//! at each lattice point so skin weights, normals and paint cross every seam.
use super::*;

#[derive(Clone, Copy)]
pub struct Mix(Joint, Joint, f32);
pub fn on(a: Joint) -> Mix {
    Mix(a, a, 0.)
}
pub fn between(a: Joint, b: Joint, t: f32) -> Mix {
    let u = t.clamp(0., 1.);
    Mix(a, b, u * u * (3. - 2. * u))
}
pub fn paint(a: u32, b: u32, amount: f32) -> u32 {
    let t = amount.clamp(0., 1.);
    let ch = |s: u32| {
        let channel = |c: u32| ((c >> s) & 255) as f32;
        (((1. - t) * channel(a) + t * channel(b)).round() as u32) << s
    };
    ch(16) | ch(8) | ch(0)
}
pub fn arc(a: Vec3, b: Vec3, c: Vec3, t: f32) -> Vec3 {
    a.lerp(b, t).lerp(b.lerp(c, t), t)
}
pub fn profile(row: &[(f32, f32, f32, f32, u32)], i: usize, a: f32) -> (Vec3, u32) {
    let (y, w, d, z, c) = row[i];
    let (s, l) = a.sin_cos();
    (v(w * s, y, d * l + z), c)
}

pub struct Block(pub Skin);
impl Block {
    pub fn new(style: Cut) -> Self {
        let mut pivots = [[0.; 3]; JOINTS];
        pivots[Hip as usize] = [0., 0.89, 0.];
        pivots[Chest as usize] = [0., 1.06, 0.];
        pivots[Head as usize] = [0., 1.425, 0.];
        pivots[Blink as usize] = [0., 1.543, -0.117];
        pivots[Mouth as usize] = [0., 1.472, -0.125];
        pivots[Scarf as usize] = [0.056, 1.364, 0.113];
        pivots[Tip as usize] = [0.09, 1.186, 0.185];
        pivots[Load as usize] = [0., 1.005, -0.39];
        pivots[Goods as usize] = pivots[Load as usize];
        for (i, side) in SIDE.into_iter().enumerate() {
            pivots[[BrowL, BrowR][i] as usize] = [side * 0.054, 1.575, -0.115];
            pivots[[IrisL, IrisR][i] as usize] = [side * 0.053, 1.546, -0.125];
            let shoulder = side * 0.21 * style.build;
            for (bone, y) in ARMS[i].into_iter().zip([1.338, 1.045, 0.76]) {
                pivots[bone as usize] = [shoulder, y, 0.];
            }
            for (bone, y) in LEGS[i].into_iter().zip([0.89, 0.476, 0.078]) {
                pivots[bone as usize] = [side * 0.097 * style.build, y, 0.];
            }
        }
        // The right hand keeps the load. Only the balancing hand needs
        // to open. All four fingers share one axis through the knuckles.
        pivots[FingersL as usize] =
            (Vec3::from(pivots[HandL as usize]) + v(-0.022, -0.024, 0.)).to_array();
        Self(Skin {
            mesh: Paint::default(),
            joints: vec![],
            weights: vec![],
            bind: pivots,
            scale: style.height,
            // Fit volume follows the width and square-root depth used by
            // the coat loft rather than a second arbitrary weight curve.
            mass_kg: 65. * style.build * style.build.sqrt() * style.height,
            handles: [[0.; 3]; 2],
        })
    }

    pub fn pivot(&self, j: Joint) -> Vec3 {
        Vec3::from(self.0.bind[j as usize]) * v(1., 1., -1.)
    }

    /// Draw a parameterized patch with consistent winding. Closed seams
    /// share both the stored vertex and the finite-difference normal.
    pub fn patch(
        &mut self,
        sides: usize,
        rows: usize,
        closed: bool,
        f: impl Fn(f32, usize) -> (Vec3, u32, Mix),
    ) {
        let cols = sides + usize::from(!closed);
        let mut vertices = Vec::with_capacity(cols * rows);
        for j in 0..rows {
            vertices.extend((0..cols).map(|i| f(i as f32 / sides as f32, j)));
        }
        let base = self.0.mesh.len() as u32;
        let index = |i: usize, j: usize| j * cols + i;
        for j in 0..rows {
            for i in 0..cols {
                let (pos, color, Mix(a, b, t)) = vertices[index(i, j)];
                let next = if closed {
                    (i + 1) % cols
                } else {
                    (i + 1).min(cols - 1)
                };
                let prev = if closed {
                    (i + cols - 1) % cols
                } else {
                    i.saturating_sub(1)
                };
                let across = vertices[index(next, j)].0 - vertices[index(prev, j)].0;
                let down = vertices[index(i, (j + 1).min(rows - 1))].0
                    - vertices[index(i, j.saturating_sub(1))].0;
                let n = across.cross(down).normalize_or_zero();
                assert!(n != Vec3::ZERO, "collapsed skin section {a:?} at {pos:?}");
                self.0.mesh.point(pos, n, color);
                self.0.joints.push([a as u16, b as u16, 0, 0]);
                self.0.weights.push([1. - t, t, 0., 0.]);
                if i < sides && j + 1 < rows {
                    // Flip triangle winding for the survey-to-Bevy reflection.
                    let a = base + index(i, j) as u32;
                    let b = base + index(next, j) as u32;
                    let k = cols as u32;
                    self.0.mesh.indices.extend([a, a + k, b, b, a + k, b + k]);
                }
            }
        }
    }

    pub fn loft(
        &mut self,
        pivot: Vec3,
        joint: Mix,
        sides: usize,
        rings: &[(f32, f32, f32, f32, u32)],
    ) {
        self.patch(sides, rings.len(), true, |u, j| {
            let (q, c) = profile(rings, j, u * TAU);
            (pivot + q, c, joint)
        });
    }

    pub fn stroke(
        &mut self,
        j: Joint,
        sides: usize,
        length: usize,
        f: impl Fn(f32) -> (Vec3, f32, u32),
    ) {
        self.sweep(sides, length, |_| on(j), f);
    }

    pub fn sweep(
        &mut self,
        sides: usize,
        length: usize,
        weights: impl Fn(f32) -> Mix,
        f: impl Fn(f32) -> (Vec3, f32, u32),
    ) {
        let points: Vec<_> = (0..=length).map(|i| f(i as f32 / length as f32)).collect();
        let mut axis = (points[1].0 - points[0].0)
            .normalize()
            .any_orthonormal_vector();
        let mut basis = vec![];
        for i in 0..=length {
            let along = (points[(i + 1).min(length)].0 - points[i.saturating_sub(1)].0).normalize();
            let across = axis.cross(along).normalize();
            axis = along.cross(across);
            basis.push((axis, across));
        }
        self.patch(sides, length + 1, true, |u, i| {
            let (a, b) = basis[i];
            let (s, c) = (u * TAU).sin_cos();
            let (p, r, dye) = points[i];
            (
                p + (a * s + b * c) * r,
                dye,
                weights(i as f32 / length as f32),
            )
        });
    }

    pub fn seam(&mut self, j: Joint, path: [Vec3; 3], radius: f32, c: u32) {
        self.stroke(j, 4, 5, |t| {
            (
                arc(path[0], path[1], path[2], t),
                radius * (0.24 + 0.76 * (t * PI).sin()),
                c,
            )
        });
    }

    pub fn bead(&mut self, j: Joint, p: Vec3, r: Vec3, col: u32, n: usize) {
        let vertical = n / 2;
        self.patch(n, vertical + 1, true, |u, i| {
            let (s, c) = (TAU * u).sin_cos();
            let (h, w) = (3.08 * (i as f32 / vertical as f32 - 0.5)).sin_cos();
            (p + r * v(w * s, h, w * c), tint(col, 0.9 + 0.1 * h), on(j))
        });
    }
}
