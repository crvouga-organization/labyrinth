//! Posts and stave tub share their footprints with travel and collision.
//! The open gables leave the working aisle clear from both ends.
use super::*;
use std::f32::consts::TAU;
use survey::{MANGER_GRAMS, MANGER_HEIGHT, MANGER_RADIUS, POST_RADIUS};

fn ground(seed: u64, q: P) -> Vec3 {
    v(q.x, region::height(seed, q.x, q.z), q.z)
}

fn tub(b: &mut Paint, floor: Vec3, trim: u32) {
    let r = MANGER_RADIUS;
    let h = MANGER_HEIGHT;
    b.spar(
        floor - Y * 0.06,
        floor + Y * 0.13,
        r * 0.8,
        r * 0.8,
        DARK,
        16,
    );
    for j in 0..16 {
        let a = j as f32 * TAU / 16.;
        let radial = v(a.cos(), 0., a.sin());
        let start = floor + radial * (r - 0.107) - Y * 0.03;
        let end = floor + radial * (r - 0.021) + Y * h;
        let span = radial.cross(Y);
        b.slab(
            (start + end) * 0.5,
            end - start,
            span * 0.143,
            span.cross(end - start).normalize() * 0.039,
            [0xb87b47, 0xcb8e51, 0x985b3e][j % 3],
        );
        for (height, radius, c) in [(0.105, r - 0.054, DARK), (h - 0.061, r - 0.004, trim)] {
            let band = floor + radial * radius + Y * height;
            b.slab(band, Y * 0.039, span * radius * 0.40, radial * 0.01, c);
        }
    }
    b.band(floor + Y * h, X, Z, r - 0.047, r, 0., TAU, 0xe4b678);
}

pub(super) fn build(seed: u64) -> Paint {
    let f = husbandry::site(seed);
    let island = biome::island(seed);
    let [primary, trim, dark] = island.palette();
    let mut b = Paint::default();
    let mut rng = Dice(stream(seed, 0x5354414c4c));
    let posts = survey::posts(f.shelter, f.outward);
    let y = survey::eave(seed, f.shelter, f.outward);
    let center = v(f.shelter.x, y, f.shelter.z);
    let z = v(f.outward.x, 0., f.outward.z);
    let x = v(f.outward.z, 0., -f.outward.x);
    let timber = tint(0x975735, 1.13 - 0.26 * island.moisture);
    for q in posts {
        let base = ground(seed, q);
        let cap = v(q.x, y, q.z);
        b.spar(
            base - Y * 0.16,
            base + Y * 0.23,
            POST_RADIUS,
            POST_RADIUS,
            dark,
            7,
        );
        b.spar(base + Y * 0.19, cap, POST_RADIUS, 0.089, timber, 8);
        b.spar(cap - Y * 0.19, cap - Y * 0.1, 0.105, 0.105, primary, 8);
        let inner = (center - cap).dot(z).signum();
        b.beam(cap - Y * 0.39, cap + z * inner * 0.46, 0.085, timber);
    }
    let pitch = 1.07 + 0.19 * island.moisture;
    let ridge = center + Y * pitch;
    b.beam(ridge - z * 2.31, ridge + z * 2.31, 0.15, dark);
    for side in [-1., 1.] {
        let sill = center + x * side * 1.4;
        b.beam(sill - z * 2.24, sill + z * 2.24, 0.163, timber);
        let gable = center + z * side * 2.;
        b.beam(gable - x * 1.48, gable + x * 1.48, 0.135, primary);
        b.beam(gable, gable + Y * pitch, 0.103, timber);
        for hand in [-1., 1.] {
            b.beam(gable + hand * x * 0.91, gable + Y * 0.62, 0.077, timber);
            let face = gable + side * z * 0.072;
            b.beam(face + hand * x * 0.19, face + hand * x * 0.72, 0.028, trim);
        }
        let run = x * side * 1.73 - Y * (pitch * 1.14);
        let normal = (Y * 1.73 + x * side * pitch * 1.14).normalize();
        for i in -2..=2 {
            let from = ridge + z * i as f32;
            b.beam(from, from + run, 0.1, timber);
        }
        b.slab(
            ridge + run * 0.5 + normal * 0.064,
            z * 4.52,
            run,
            normal * 0.074,
            dark,
        );
        // Overlapping courses, sun-bleached reed ends and a heavily
        // weathered lower edge. Vigorous woodland supplies split shakes.
        let [trees, marsh, _] = island.shares;
        let roof = if trees >= marsh { 0x855442 } else { 0xac783f };
        for j in 0..6 {
            let start = ridge + run * (j as f32 / 6.) + normal * 0.127;
            for k in 0..14 {
                let a = start + z * ((k as f32 - 6.5) * 0.33);
                let fall = run * rng.between(0.185, 0.203) + normal * 0.037;
                let c = tint(roof, rng.between(0.85, 1.14));
                b.slab(a + fall * 0.5, z * 0.328, fall, normal * 0.046, c);
                if trees < marsh {
                    let end = a + fall;
                    b.spar(
                        end,
                        end + fall * rng.between(0.07, 0.2),
                        0.026,
                        0.01,
                        tint(c, 1.21),
                        4,
                    );
                }
            }
        }
    }
    let cap = ridge + Y * 0.17;
    b.spar(cap - z * 2.42, cap + z * 2.42, 0.122, 0.14, primary, 9);
    for i in -2..=2 {
        let q = cap + z * i as f32 * 1.09;
        b.spar(q - z * 0.035, q + z * 0.035, 0.145, 0.145, trim, 9);
    }
    // The lying strip is opposite the tub. Short broken stalks lie on
    // the surveyed slope rather than sharing a plane with the eaves.
    let right = p(f.outward.z, -f.outward.x);
    for i in 0..COUNT {
        let bed = survey::bed(f.shelter, f.outward, i);
        for _ in 0..55 {
            let q = bed + right * rng.between(-0.41, 0.41) + f.outward * rng.between(-0.34, 0.34);
            let d = right * rng.between(0.07, 0.17) + f.outward * rng.between(-0.09, 0.09);
            let a = ground(seed, q - d) + Y * 0.012;
            let c = ground(seed, q + d) + Y * rng.between(0.014, 0.058);
            let w = (c - a).cross(Y).normalize() * rng.between(0.008, 0.025);
            let color = rng.pick(&[0x956a36, 0xd1a14e, 0xb98444, 0xd3ae68]);
            b.face(&[a, c + w, c - w], &[tint(color, 0.66), color, color], Y);
        }
    }
    tub(
        &mut b,
        ground(seed, survey::manger(f.shelter, f.outward)),
        primary,
    );
    b
}

/// A single moving surface in the tub, measured from its raised floor.
#[derive(Component)]
pub(crate) struct Heap(Vec3);

impl Heap {
    pub(super) fn level(&self, grams: u16, tr: &mut Transform, show: &mut Visibility) {
        let q = self.0 + Y * feed_height(grams);
        if tr.translation != q {
            tr.translation = q;
        }
        let value = if grams == 0 {
            Visibility::Hidden
        } else {
            Visibility::Inherited
        };
        if *show != value {
            *show = value;
        }
    }
}

pub(super) fn feed_height(grams: u16) -> f32 {
    0.13 + 0.36 * f32::from(grams.min(MANGER_GRAMS)) / f32::from(MANGER_GRAMS)
}

pub(super) fn fill(
    commands: &mut Commands,
    meshes: &mut Assets<Mesh>,
    surface: &Handle<Surface>,
    seed: u64,
) {
    let f = husbandry::site(seed);
    let q = survey::manger(f.shelter, f.outward);
    let mut b = Paint::default();
    b.oval(Vec3::ZERO, v(0.279, 0.07, 0.279), 0xb59740, 12);
    let mut rng = Dice(stream(seed, 0x484159));
    for _ in 0..54 {
        let a = TAU * rng.r();
        let h = v(a.cos(), 0., a.sin());
        let root = h * rng.between(0., 0.23) + Y * 0.026;
        let across = h.cross(Y);
        let top = root + across * rng.between(-0.105, 0.105) + Y * rng.between(0.04, 0.1);
        b.face(
            &[root - h * 0.021, root + h * 0.021, top],
            &[0xb69b4b, 0x817735, 0xf1ce78],
            Y,
        );
    }
    commands.spawn((
        District,
        Heap(at(q, region::height(seed, q.x, q.z))),
        Mesh3d(meshes.add(b.mesh())),
        MeshMaterial3d(surface.clone()),
        Visibility::Hidden,
    ));
}
