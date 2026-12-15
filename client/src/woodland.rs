//! A shared silhouette for each fitted growth form. Individual forks and
//! rooted undergrowth are confined to close tiles. All motion stays in wind.
use super::paint::*;
use std::f32::consts::TAU;
use wire::{
    grove::{Crown, Form, Species},
    p, region, stream,
};

mod leaves;
mod rainforest;
mod wood;
use leaves::Spray;
use rainforest::Rain;
use wood::Limb;
#[cfg(test)]
mod tests;

fn radial(angle: f32) -> Vec3 {
    let (s, c) = angle.sin_cos();
    v(c, 0., s)
}

/// Survey +Z maps to Bevy -Z, so a positive eighth-turn in the grove
/// becomes a positive rotation around Bevy Y. Keep a little variation
/// within the selected opening, independent of the amount of detail.
pub(super) fn instance(seed: u64) -> (u16, f32) {
    let crown = Crown::from_seed(seed);
    let yaw = crown.turn as f32 * (TAU / 8.)
        + Dice(stream(Crown::identity(seed), 0x796177)).between(-0.23, 0.23);
    (crown.model, yaw)
}

/// Shared by all distant instances with this key. Unit height, pivot at
/// the foot of the stem. Rotation, ground and uniform scale come from the row.
pub(super) fn model(world: u64, key: u16, quality: u8) -> Paint {
    let form = Form::new(key);
    let site = Crown {
        model: key,
        turn: 0,
        years: if form.mature { 60 } else { 20 },
        light: 0.82,
        water: 0.5,
        sweep: form.sweep,
        buds: form.branches,
    };
    let mut b = Paint::default();
    Tree::new(
        site,
        0,
        Vec3::ZERO,
        1.,
        0.,
        quality.min(1),
        Rain::sample(world, None),
    )
    .draw(&mut b);
    b
}

pub(super) fn tree(b: &mut Paint, seed: u64, base: Vec3, height: f32, quality: u8) {
    let rain = Rain::sample(
        Crown::page(seed),
        (quality >= 2).then_some(p(base.x, base.z)),
    );
    placed(b, seed, base, height, quality, rain);
}

fn placed(b: &mut Paint, seed: u64, base: Vec3, height: f32, quality: u8, rain: Rain) {
    let (_, yaw) = instance(seed);
    let tree = Tree::new(
        Crown::from_seed(seed),
        seed,
        base,
        height,
        yaw,
        quality.min(3),
        rain,
    );
    let first = b.len();
    tree.draw(b);
    // Tessellate in model space even at close range. Otherwise the arbitrary
    // perpendicular used for a bark ring can change when the tree rotates.
    let (s, c) = yaw.sin_cos();
    for [x, y, z] in &mut b.points[first..] {
        (*x, *y, *z) = (
            base.x + c * *x + s * *z,
            base.y + *y,
            -base.z - s * *x + c * *z,
        );
    }
    for [x, _, z] in &mut b.normals[first..] {
        (*x, *z) = (c * *x + s * *z, -s * *x + c * *z);
    }
    if quality >= 2 {
        wood::roots(b, &tree, tree.radius());
    }
}

struct Habit {
    bark: u32,
    dark: u32,
    leaf: u32,
    fresh: u32,
    reach: f32,
    spread: f32,
    rise: f32,
    hang: f32,
    taper: f32,
}

impl Habit {
    fn new(kind: Species) -> Self {
        let (bark, dark, leaf, fresh, reach, spread, rise, hang, taper) = match kind {
            // Broad old forks with a shelf of copper-green new growth.
            Species::Oak => (
                0x714c3d, 0x20453a, 0x598142, 0xb9bd59, 0.315, 0.187, 0.157, 0.17, 0.36,
            ),
            // Low, hanging banks of pewter green along the wet runs.
            Species::Willow => (
                0x695044, 0x1e4743, 0x4c815e, 0x9cbc72, 0.27, 0.179, 0.14, 0.87, 0.32,
            ),
            // Pale upright boles and separate, light-catching sprays.
            Species::Birch => (
                0xc1b49a, 0x254c41, 0x709249, 0xd1c871, 0.17, 0.133, 0.168, 0.42, 0.46,
            ),
            // Windswept evergreen with descending tiers and a clear leader.
            Species::Pine => (
                0x805643, 0x193c3d, 0x396854, 0x89a05b, 0.247, 0.151, 0.113, 0.27, 0.72,
            ),
        };
        Self {
            bark,
            dark,
            leaf,
            fresh,
            reach,
            spread,
            rise,
            hang,
            taper,
        }
    }
}

struct Tree {
    site: Crown,
    form: Form,
    c: Habit,
    rain: Rain,
    id: u64,
    page: u64,
    shape: u64,
    base: Vec3,
    h: f32,
    yaw: f32,
    lod: u8,
}

impl Tree {
    fn new(site: Crown, seed: u64, base: Vec3, h: f32, yaw: f32, lod: u8, rain: Rain) -> Self {
        let form = Form::new(site.model);
        let mut c = Habit::new(form.species);
        let rain = rain.apply(&mut c, form.species);
        if !form.mature {
            c.reach *= 0.81;
            c.spread *= 0.91;
        }
        if lod >= 2 {
            c.leaf = tint(c.leaf, 0.85 + 0.19 * site.light);
            c.fresh = tint(c.fresh, 0.91 + 0.14 * site.light);
            c.bark = tint(c.bark, 1.08 - site.water * 0.16);
        }
        Self {
            site,
            form,
            c,
            rain,
            id: Crown::identity(seed),
            page: Crown::page(seed),
            shape: stream(0x74726565, site.model as u64),
            base,
            h,
            yaw,
            lod,
        }
    }

    fn ground(&self, q: Vec3) -> Vec3 {
        q.with_y(region::height(self.page, q.x, q.z))
    }

    fn radius(&self) -> f32 {
        region::Tree {
            pos: p(self.base.x, self.base.z),
            height: self.h,
            seed: self.id,
        }
        .radius()
    }

    fn draw(&self, b: &mut Paint) {
        let (h, base, lod) = (self.h, Vec3::ZERO, self.lod as usize);
        let radius = self.radius();
        let front = X;
        let sweep = if lod < 2 {
            self.form.sweep
        } else {
            self.form.sweep * 0.83 + self.site.sweep * 0.17
        };
        let wind = front * (h * (0.018 + sweep * 0.123));
        let aside = front.cross(Y) * (h * if self.form.mature { 0.079 } else { 0.042 });
        let cap = self.c.rise * h;
        let tip = base + Y * (h - cap) + wind;
        // Keep the lower 32% upright over Rapier's actual cylindrical body.
        let neck = base + Y * (h * 0.32) + front * radius * (0.11 + sweep * 0.15);
        let leader = Limb([
            neck,
            neck + Y * h * 0.19 - aside * 0.58,
            tip - Y * h * 0.13 + aside,
            tip,
        ]);
        let segments = [1, 2, 4, 7][lod];
        b.surface(10);
        wood::trunk(b, self, leader, radius, segments);
        b.surface(0);
        let mut arms: [Option<Limb>; 8] = [None; 8];
        let mut tips = [None; 8];
        let steps = [1, 1, 3, 6][lod];
        // Grow the carrying limbs first. A short lateral can take off from
        // an adjacent older one instead of every shoot meeting the trunk.
        for strength in (1..=3).rev() {
            for (i, &branch) in self.form.branches.iter().enumerate() {
                if branch != strength {
                    continue;
                }
                let seed = stream(self.shape, 30 + i as u64);
                let mut d = Dice(seed);
                let out = radial((i as f32 + d.between(-0.23, 0.23)) * TAU / 8.);
                let order = (3 * i + (self.shape as usize & 7)) % 8;
                let level = (order as f32 + d.between(0.09, 0.91)) / 8.;
                let joint = 0.03 + 0.69 * level;
                let mut start = leader.joint(joint, segments);
                if strength == 1 {
                    if let Some(parent) = arms[(i + 7) % 8].or(arms[(i + 1) % 8]) {
                        start = parent.joint(0.41, steps);
                    }
                }
                let vigour = 0.46 + 0.19 * strength as f32;
                let reach = self.c.reach * (1. - level * self.c.taper) * vigour;
                let lift = match self.form.species {
                    Species::Oak => 0.52 + level * 0.27,
                    Species::Willow => 0.51 + level * 0.22,
                    Species::Birch => 0.45 + level * 0.348,
                    Species::Pine => 0.41 + level * 0.38,
                } + d.between(-0.04, 0.056);
                let end = base + (Y * lift + out * reach) * h + wind * (0.41 + level * 0.69);
                let delta = end - start;
                let curve = out.cross(Y) * h * d.between(-0.084, 0.082);
                let limb = Limb([
                    start,
                    start + delta * 0.28 + curve - Y * h * d.between(0.018, 0.053),
                    end - delta * 0.21 - curve * 0.67 - Y * h * 0.054,
                    end,
                ]);
                arms[i] = Some(limb);
                let thick = radius * (0.29 + 0.13 * strength as f32 - 0.18 * level);
                if lod > 0 {
                    limb.bark(
                        b,
                        [thick, thick * 0.17],
                        steps,
                        [3, 3, 4, 6][lod],
                        self.c.bark,
                    );
                }
                let patch = Spray {
                    tip: end,
                    out,
                    span: self.c.spread * h * (0.73 + 0.28 * vigour) * d.between(0.87, 1.08),
                    rise: cap * d.between(0.73, 1.01),
                    hang: self.c.hang * (1.15 - 0.37 * level),
                    light: 0.37 + 0.58 * level,
                };
                if lod == 0 {
                    tips[i] = Some(patch);
                } else {
                    let bud = self.site.buds[(i + self.site.turn as usize) % 8];
                    self.branch(b, limb, steps, patch, thick, seed, bud);
                }
            }
        }
        let crown = Spray {
            tip,
            out: front,
            span: self.c.spread
                * h
                * if self.form.species == Species::Pine {
                    0.67
                } else {
                    1.24
                },
            rise: cap,
            hang: self.c.hang * 0.53,
            light: 1.,
        };
        if lod == 0 {
            leaves::distant(b, self, crown, tips);
        } else {
            self.branch(b, leader, segments, crown, radius * 0.5, self.shape, 3);
        }
    }

    #[allow(clippy::too_many_arguments)]
    fn branch(
        &self,
        b: &mut Paint,
        limb: Limb,
        steps: usize,
        patch: Spray,
        thick: f32,
        seed: u64,
        bud: u8,
    ) {
        let c = self.lod >= 2;
        let broad = c && self.rain.shoot(seed, self);
        patch.paint(b, self, stream(seed, 8), false, broad);
        let vigour = if c { 0.84 + 0.074 * bud as f32 } else { 1. };
        let count = if self.lod == 3 && bud >= 2 { 3 } else { 2 };
        for i in 0..count {
            let mut d = Dice(stream(seed, 41 + i));
            let side = patch.out.cross(Y) * [-1., 1., 0.][i as usize];
            let root = limb.joint(0.43 + i as f32 * 0.19, steps);
            let out = (side * d.between(0.69, 1.04) + patch.out * if i == 2 { -1. } else { 0.46 })
                .normalize();
            let tip = patch.tip + (out * vigour - patch.out * 0.53) * patch.span * 0.75
                - Y * patch.rise * d.between(0.04, 0.44);
            if c {
                let twig = Limb([
                    root,
                    root.lerp(tip, 0.43) + side * patch.span * 0.28,
                    tip - out * patch.span * 0.19 - Y * patch.rise * 0.49,
                    tip,
                ]);
                let (sections, sides) = if self.lod == 3 { (4, 4) } else { (1, 3) };
                twig.bark(
                    b,
                    [thick * 0.39, thick * 0.11],
                    sections,
                    sides,
                    self.c.bark,
                );
            }
            Spray {
                tip,
                out,
                span: patch.span * d.between(0.51, 0.74) * vigour,
                rise: patch.rise * d.between(0.46, 0.79),
                hang: patch.hang * 1.17,
                light: patch.light * vigour,
            }
            .paint(b, self, stream(seed, 80 + i), true, broad);
        }
        if broad && self.form.mature && bud > 0 {
            rainforest::fork(b, self, limb, steps, patch, seed);
        }
    }
}
