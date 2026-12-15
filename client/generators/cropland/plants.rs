//! A small shared herbarium. Indices at each leaf joint and at the base
//! of the ear belong to the culm, so wind cannot tear the parts apart.
use super::format::{Model, Vertex};
use lab_paint::{Vec3, X, Y, Z, tint, v};

// Leaf construction stays in the workshop. The shared model contains
// only the finished vertices and indices needed to unpack a stand.
trait Sprout {
    fn point(&mut self, pos: Vec3, facing: Vec3, ink: u32, flex: f32) -> u8;
    fn strip(&mut self, left: u8, right: u8, a: u8, b: u8);
    fn blade(&mut self, joint: u8, bow: Vec3, tip: Vec3, width: f32, ink: u32);
}

impl Sprout for Model {
    fn point(&mut self, pos: Vec3, facing: Vec3, ink: u32, flex: f32) -> u8 {
        let i = u8::try_from(self.vertices.len()).unwrap();
        let rgb = |shift| {
            let x = ((ink >> shift) & 255u32) as f32 / 255.;
            x * x * (0.62 + 0.38 * x)
        };
        self.vertices.push(Vertex {
            point: pos.to_array(),
            normal: (Y + facing).normalize().to_array(),
            color: [rgb(16), rgb(8), rgb(0), 1. - flex],
        });
        i
    }

    fn strip(&mut self, left: u8, right: u8, a: u8, b: u8) {
        self.indices.extend([left, right, a, a, right, b]);
    }

    // Alternate highlighted margins. Each blade rises from a real node,
    // twists over a ridge and bends away from the seed head.
    fn blade(&mut self, joint: u8, bow: Vec3, tip: Vec3, width: f32, ink: u32) {
        let base = &self.vertices[joint as usize];
        let origin = Vec3::from_array(base.point);
        let dir = (tip - origin).cross(Y).normalize();
        let side = (dir - Y * 0.39) * width;
        let bend = 1. - base.color[3] + (bow.y - origin.y).abs() * 0.41;
        let a = self.point(bow - side, -dir * 0.42, tint(ink, 0.83), bend);
        let b = self.point(bow + side, dir * 0.48, tint(ink, 1.06), bend);
        let end = self.point(tip, dir * 0.24, tint(ink, 1.17), bend + 0.18);
        self.indices.extend([joint, b, a, a, b, end]);
    }
}

/// Two culms on one stooled crown. The fuller ear has two ranks of
/// spikelets ending in split awns. A shorter tiller fills the other side.
fn grain(index: usize, red: bool) -> Model {
    let mut m = Model::default();
    let (leaf, straw, seed) = if red {
        (0x758441, 0xca9c4c, 0xdd8041)
    } else {
        (0x969442, 0xdeb550, 0xf4bc55)
    };
    let k = index as f32;
    let arc = 0.13 + (k * 2.1).sin() * 0.08;
    let turn = (k * 4.2).cos();
    let left = m.point(-Z * 0.033, -Z * 0.3, 0x554321, 0.);
    let right = m.point(Z * 0.033, Z * 0.3, 0x6f622c, 0.);
    let knee = v(arc * 0.24, 0.46 + 0.05 * turn, -0.028);
    let a = m.point(knee - Z * 0.021, -Z * 0.44, leaf, 0.21);
    let b = m.point(knee + Z * 0.021, Z * 0.34, straw, 0.21);
    m.strip(left, right, a, b);
    let neck = v(arc, 0.776, 0.036 * turn);
    let c = m.point(neck - Z * 0.012, -Z * 0.45, leaf, 0.48);
    let d = m.point(neck + Z * 0.012, Z * 0.3, straw, 0.48);
    m.strip(a, b, c, d);
    let ear = Y * 0.118 + X * (arc * 0.46) + Z * (turn * 0.024);
    let pale = tint(seed, 1.27);
    let p = m.point(neck + ear * 0.65 - Z * 0.052, -Z * 0.61, seed, 0.56);
    let q = m.point(
        neck + ear * 0.91 + Z * 0.048,
        Z * 0.51,
        tint(seed, 1.09),
        0.58,
    );
    let r = m.point(neck + ear * 1.28 - X * 0.048, -X * 0.48, pale, 0.61);
    let s = m.point(neck + ear * 1.87 - Z * 0.068, -Z * 0.54, pale, 0.7);
    let t = m.point(neck + ear * 2.19 + Z * 0.04, Z * 0.22, 0xffe791, 0.74);
    m.strip(c, d, p, q);
    m.indices.extend([p, q, r, p, r, s, r, q, t, c, r, p]);

    let branch = v(-0.16 - 0.07 * turn, 0.67 + 0.05 * turn, -0.12);
    let e = m.point(branch - X * 0.014, -X * 0.56, leaf, 0.42);
    let f = m.point(branch + X * 0.014, X * 0.48, straw, 0.42);
    m.strip(left, right, e, f);
    let head = branch + v(-0.04, 0.09, -0.027);
    let u = m.point(head - X * 0.041, -X * 0.51, seed, 0.51);
    let w = m.point(head + X * 0.036, X * 0.34, tint(seed, 1.13), 0.51);
    let top = m.point(head + v(-0.071, 0.131, -0.057), -Z * 0.4, pale, 0.66);
    m.strip(e, f, u, w);
    m.indices.extend([u, w, top]);
    let spread = 0.38 + 0.06 * turn;
    m.blade(
        left,
        v(-0.21, 0.45, 0.04),
        v(-spread, 0.40, 0.26),
        0.062,
        leaf,
    );
    m.blade(
        right,
        v(0.18, 0.39, 0.17),
        v(0.37, 0.33, spread),
        0.068,
        tint(leaf, 1.1),
    );
    m.blade(
        a,
        knee + v(0.12, 0.192, -0.16),
        knee + v(0.36, 0.23 + turn * 0.12, -0.25),
        0.045,
        straw,
    );
    m
}

fn greens(index: usize) -> Model {
    let mut m = Model::default();
    let base = m.point(Vec3::ZERO, Vec3::ZERO, 0x244038, 0.);
    for i in 0..6 {
        let t = i as f32;
        let (s, c) = (2.4 * t).sin_cos();
        let dir = v(c, 0., s);
        let size = 0.51 - t * 0.051 + 0.052 * (t * 3.1 + index as f32).cos();
        let rise = 0.26 + t * 0.039;
        let middle = dir * (size * 0.69) + Y * rise;
        let end = dir * (size * 1.23) + Y * (rise + t * 0.046 - 0.09);
        let ink = [0x468453, 0x699848, 0x467e48, 0x8da841, 0x8bb754, 0xb3c752][i];
        let wing = dir.cross(Y) * (size * 0.44);
        let a = m.point(middle - wing, dir - wing, tint(ink, 0.75), 0.12);
        let b = m.point(middle + wing, dir + wing, ink, 0.12);
        let rib = m.point(middle - Y * 0.065, dir * 0.45, tint(ink, 1.23), 0.11);
        let rim = m.point(end, dir * 0.72, tint(ink, 1.13), 0.26);
        m.indices
            .extend([base, a, rib, base, rib, b, rib, a, rim, rib, rim, b]);
    }
    m
}

fn cattail(index: usize) -> Model {
    let mut m = Model::default();
    let left = m.point(-X * 0.023, -X, 0x214e3f, 0.);
    let right = m.point(X * 0.023, X, 0x485937, 0.);
    for i in 0..5 {
        let (s, c) = (i as f32 * 2.55).sin_cos();
        let dir = v(c, 0., s);
        let tall = 0.85 + 0.21 * (index as f32 + i as f32 * 2.1).cos();
        let reach = 0.95 - 0.68 * tall;
        let middle = Y * (0.7 * tall) + dir * (reach * 0.28);
        let tip = Y * tall + dir * reach;
        let ink = [0x438465, 0x729042, 0x53946b, 0x86a458, 0x70936e][i];
        m.blade(
            if i % 2 == 0 { left } else { right },
            middle,
            tip,
            0.043,
            ink,
        );
    }
    if index % 3 != 0 {
        let stem = v(0.08, 0.81, 0.05);
        let a = m.point(stem - X * 0.014, -X, 0x538153, 0.36);
        let b = m.point(stem + X * 0.014, X, 0x89a356, 0.36);
        m.strip(left, right, a, b);
        let mut prev = [a, b];
        for (y, radius, flex) in [
            (0.036, 0.038, 0.4),
            (0.204, 0.034, 0.51),
            (0.236, 0.008, 0.53),
        ] {
            let pos = stem + v(y * 0.12, y, 0.);
            let l = m.point(pos - X * radius, -X * 0.66, 0x673a29, flex);
            let r = m.point(pos + X * radius, X * 0.68, 0xb46a3d, flex);
            m.strip(prev[0], prev[1], l, r);
            prev = [l, r];
        }
    }
    m
}

fn stubble() -> Model {
    let mut m = Model::default();
    for dir in [X, Z] {
        let left = m.point(-dir * 0.033, -dir, 0x674725, 0.);
        let right = m.point(dir * 0.033, dir, 0x936b34, 0.);
        let cut = m.point(Y * 0.14 + X * 0.007, dir * 0.2, 0xebc76c, 0.);
        m.indices.extend([left, right, cut]);
    }
    m
}

// A four-colour palette at each of the pond panel's four corners. Compile
// the combinations once and follow the same diagonal as the bank survey.
fn panel(key: u16) -> Model {
    let mut m = Model::default();
    for (i, point) in [Vec3::ZERO, X, X - Z, -Z].into_iter().enumerate() {
        let ink = [0xb3c984, 0x54aca1, 0x328c92, 0x255d76][((key >> (i * 2)) & 3) as usize];
        m.point(point, Vec3::ZERO, ink, 0.);
    }
    m.indices.extend([0, 1, 2, 0, 2, 3]);
    m
}

fn glint() -> Model {
    let mut m = Model::default();
    for (point, ink) in [
        (v(-0.46, 0., 0.11), 0x30838b),
        (-X * 0.072, 0x56a3a7),
        (v(0.299, 0., -0.0715), 0x86c3c1),
        (X * 0.038, 0x30727c),
    ] {
        m.point(point, Vec3::ZERO, ink, 0.46);
    }
    m.indices.extend([0, 1, 2, 0, 2, 3]);
    m
}

pub const FORMS: u16 = 7;
pub const WHEAT: u16 = 0;
pub const RUSSET: u16 = FORMS;
pub const CABBAGE: u16 = FORMS * 2;
pub const REED: u16 = FORMS * 3;
pub const STUBBLE: u16 = FORMS * 4;
pub const GLINT: u16 = STUBBLE + 1;
pub const WATER: u16 = GLINT + 1;

pub fn kit() -> Vec<Model> {
    let forms = 0..usize::from(FORMS);
    let mut all: Vec<Model> = forms.clone().map(|i| grain(i, false)).collect();
    all.extend(forms.clone().map(|i| grain(i, true)));
    all.extend(forms.clone().map(greens));
    all.extend(forms.map(cattail));
    all.extend([stubble(), glint()]);
    assert_eq!(all.len(), usize::from(WATER));
    all.extend((0..256).map(panel));
    all
}
