//! Humid broadleaf growth on an existing stem. Climate and soil come
//! from the baked survey. Only the close mesh needs the individual root.
use super::*;
use wire::{P, biome};

#[derive(Clone, Copy, Default)]
pub(super) struct Rain {
    pub shelf: f32,
    roots: f32,
}

impl Rain {
    pub fn sample(world: u64, root: Option<P>) -> Self {
        let island = biome::island(world);
        if island.climate.jungle <= 0.5 {
            return Self::default();
        }
        Self::from_patch(island, root.map_or(0., |q| biome::jungle_at(world, q)))
    }

    pub fn from_patch(island: &biome::Island, roots: f32) -> Self {
        let [wood, wet, open] = island.shares;
        let forest = wood / wood.max(wet).max(open);
        Self {
            shelf: ((island.climate.jungle - 0.5) * 4.).clamp(0., 1.) * forest,
            roots,
        }
    }

    pub fn apply(self, c: &mut Habit, kind: Species) -> Self {
        if kind == Species::Pine || self.shelf == 0. {
            return Self::default();
        }
        // Keep the family pigments visible through the common blue-green
        // shade. Young exposed leaves stay warm against the darker layers.
        let wash = |a: u32, b: u32| {
            let channel = |i: u32| {
                let x = ((a >> i) & 255) as f32;
                let y = ((b >> i) & 255) as f32;
                (x + (y - x) * self.shelf * 0.82).round() as u32
            };
            channel(16) << 16 | channel(8) << 8 | channel(0)
        };
        c.dark = wash(c.dark, 0x103935);
        c.leaf = wash(c.leaf, 0x267452);
        c.fresh = wash(c.fresh, 0xa4c851);
        self
    }

    pub fn shoot(self, seed: u64, tree: &Tree) -> bool {
        if self.roots <= 0. {
            return false;
        }
        let water = (self.roots * 2.).min(1.) * (0.7 + 0.3 * tree.site.water);
        Dice(stream(tree.id ^ seed, 0x66726f6e64)).r() < water * (0.3 + 0.7 * self.shelf)
    }
}

/// Two folded halves meet at a pale midrib and fall to a single drip
/// tip. The petiole takes exactly the parent lobe's wind displacement.
pub(super) fn blade(b: &mut Paint, root: Vec3, axis: Vec3, side: Vec3, leaf: u32, lod: u8) {
    let length = axis.length();
    let mut wing = axis.cross(Y).normalize_or_zero();
    if wing == Vec3::ZERO {
        wing = side;
    }
    let vein = root + axis * 0.59 + Y * length * 0.15;
    let tip = root + axis * 1.32 - Y * length * 0.21;
    for hand in [-1., 1.] {
        let width = wing * (length * hand);
        let shoulder = root + axis * 0.52 + width * 0.41;
        let first = b.len();
        let dark = tint(leaf, 0.56);
        let rim = tint(leaf, if hand < 0. { 0.78 } else { 0.95 });
        let light = tint(leaf, 1.12);
        if lod == 3 {
            let start = root + axis * 0.22 + width * 0.27;
            let fold = root.lerp(tip, 0.70) + width * 0.29;
            b.face(
                &[vein, root, start, shoulder, fold, tip],
                &[light, dark, rim, leaf, rim, leaf],
                Y,
            );
        } else {
            b.face(&[vein, root, shoulder, tip], &[light, dark, rim, leaf], Y);
        }
        for (color, flex) in b.colors[first..]
            .iter_mut()
            .zip([0.62, 0.47, 0.66, 0.81, 0.76, 0.87])
        {
            color[3] = -flex;
        }
    }
}

/// A rosette rests on an actual limb chord. The hanging shoot uses
/// positive rigidity weights so the thin stem stays unbroken in wind.
pub(super) fn fork(b: &mut Paint, tree: &Tree, limb: Limb, steps: usize, patch: Spray, seed: u64) {
    let mut d = Dice(stream(tree.id ^ seed, 0x76696e65));
    let anchor = limb.joint(d.between(0.54, 0.8), steps);
    let (sin, cos) = tree.yaw.sin_cos();
    let q = tree.base
        + v(
            anchor.x * cos - anchor.z * sin,
            0.,
            anchor.x * sin + anchor.z * cos,
        );
    // Leave headroom over the actual slope below the fork, including
    // the trailing leaf and the vertical component of a gust.
    let room = tree.base.y + anchor.y - tree.ground(q).y - 2.65;
    if room <= 0. {
        return;
    }
    let shade = 1. - tree.site.light * patch.light;
    let size = (tree.h * 0.055).min(0.8) * (0.7 + 0.5 * shade);
    let n = if tree.lod == 3 { 5 } else { 3 };
    // At ordinary close detail this costs 3 x (2 + 2 + 2) triangles,
    // covered by the three terminal sprays replaced on this limb.
    for i in 0..n {
        let out = radial(i as f32 * 2.4 + d.between(-0.3, 0.3));
        let tip = anchor + (out * d.between(0.56, 1.) + Y * d.between(0.14, 0.69)) * size;
        let fold = anchor.lerp(tip, 0.57) + Y * size * 0.38;
        let w = out.cross(Y) * size * 0.14;
        let first = b.len();
        b.face(
            &[anchor, fold - w, tip, fold + w],
            &[tree.c.dark, tree.c.leaf, tree.c.fresh, 0x5b9543],
            Y,
        );
        for (color, rigid) in b.colors[first..].iter_mut().zip([1., 0.83, 0.57, 0.83]) {
            color[3] = rigid;
        }
    }
    let drop = room.min(tree.h * d.between(0.10, 0.24) * (0.7 + 0.5 * shade));
    if drop < 0.48 {
        return;
    }
    let side = patch.out.cross(Y);
    let mut last = anchor;
    let mut width = side * 0.027;
    let mut rigid = 1.;
    for i in 1..=n {
        let t = i as f32 / n as f32;
        let here = anchor - Y * (drop * t) + side * (size * t * (t - 0.52) * 0.61);
        let w = (side + patch.out * t) * (0.027 - 0.018 * t);
        let weight = 1. - 0.61 * t;
        let first = b.len();
        b.face(
            &[last - width, last + width, here + w, here - w],
            &[0x586037, 0x879342, 0x798c40, 0x3d5434],
            patch.out,
        );
        for (color, alpha) in b.colors[first..]
            .iter_mut()
            .zip([rigid, rigid, weight, weight])
        {
            color[3] = alpha;
        }
        let out = side * if i % 2 == 0 { -1. } else { 1. };
        let tip = here + (out * 0.45 + patch.out * 0.19 - Y * 0.18) * size;
        let fold = here.lerp(tip, 0.46) + Y * 0.07;
        let w_leaf = (Y + patch.out) * size * 0.10;
        let first = b.len();
        b.face(
            &[here, fold - w_leaf, tip, fold + w_leaf],
            &[tree.c.dark, tree.c.leaf, tree.c.fresh, 0x6d9d46],
            patch.out,
        );
        b.breeze_from(first, 1. - weight);
        last = here;
        width = w;
        rigid = weight;
    }
}
