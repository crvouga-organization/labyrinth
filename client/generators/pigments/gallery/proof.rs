//! Offline material proof on simple planes. Run via ../gallery.py.
use super::{
    N,
    brush::{phase, ramp},
};
use glam::{Vec3, Vec4, vec3, vec4};
use sampler::{Atlas, Clouds, finish};
use std::{fs, path::PathBuf};

mod sampler;

const PAINT: [u32; 8] = [
    0x738080, 0xbdb399, 0x9b8d77, 0x955332, 0xb87b47, 0x88684f, 0x398c80, 0x955332,
];
const WIDTH: usize = 1152;
const HEIGHT: usize = 648;
const EYE: Vec3 = vec3(0., 1.60, 0.);
const FOV: f32 = 1.17;

fn linear(c: u32) -> Vec3 {
    let rgb = vec3((c >> 16) as f32, ((c >> 8) & 255) as f32, (c & 255) as f32) / 255.;
    rgb * rgb * (0.62 + 0.38 * rgb) // Paint::point
}

fn srgb(c: Vec3) -> [u8; 3] {
    c.to_array().map(|v| {
        let sample = if v < 0.0031308 {
            v * 12.92
        } else {
            1.055 * v.powf(1. / 2.4) - 0.055
        };
        (255. * sample).round() as u8
    })
}

struct Block {
    id: usize,
    min: Vec3,
    max: Vec3,
}

fn block(id: usize, lo: [f32; 3], hi: [f32; 3]) -> Block {
    Block {
        id,
        min: Vec3::from_array(lo),
        max: Vec3::from_array(hi),
    }
}

fn scene() -> Vec<Block> {
    vec![
        block(6, [-10., -0.1, 0.], [10., 0., 4.]),
        block(2, [-10., 0., 3.26], [10., 6., 3.4]),
        block(3, [-10., 0., 3.10], [10., 1.20, 3.26]),
        block(1, [-10., 0., 2.87], [-1.39, 6., 3.1]),
        block(1, [-10., 0., 2.63], [-1.61, 0.51, 2.87]),
        block(4, [0.80, 0., 0.], [9., 0.13, 3.10]),
        block(8, [-1.45, 0., 2.71], [-1.26, 3.9, 3.02]),
        block(8, [1.01, 0.13, 2.75], [1.23, 3.9, 3.10]),
        block(8, [2.95, 0.13, 2.75], [3.13, 3.9, 3.10]),
        block(4, [-1.48, 1.18, 3.00], [3.18, 1.28, 3.24]),
        block(4, [-1.61, 2.43, 2.62], [3.61, 2.62, 3.17]),
        block(7, [1.30, 0.54, 2.82], [2.90, 2.43, 2.85]),
        block(4, [0.83, 0.68, 2.15], [4.19, 0.85, 2.34]),
        block(8, [0.87, 0.13, 2.02], [1.15, 1.01, 2.30]),
        block(5, [0.90, 0.652, 1.96], [1.12, 0.88, 2.02]),
    ]
}

// One material on an exposed ledge and in a sheltered passage. Keep
// these planes fixed across seeds for a direct comparison of the art.
fn cutting() -> Vec<Block> {
    vec![
        block(1, [-20., -0.21, 0.], [20., 0., 9.]),
        block(1, [-20., 0., 8.4], [20., 6., 9.]),
        block(1, [-20., 0., 6.5], [1.38, 2.72, 8.4]),
        block(1, [2.62, 0., 4.6], [20., 3.64, 8.4]),
        block(1, [-20., 0., 3.3], [-2.91, 3.25, 6.5]),
        block(1, [-2.91, 0., 4.2], [0.23, 1.79, 5.3]),
        block(1, [-0.83, 0., 0.82], [0.23, 0.73, 4.2]),
        block(1, [-20., 0., 1.34], [-0.83, 1.09, 2.16]),
        block(1, [1.47, 0., 1.91], [20., 1.27, 2.87]),
        block(1, [1.47, 0., 2.87], [2.62, 1.27, 4.6]),
    ]
}

// Distance and normal of the first plane touched by the ray.
fn hit(blocks: &[Block], origin: Vec3, ray: Vec3) -> Option<(usize, f32, Vec3)> {
    let inverse = ray.recip();
    let mut closest = f32::MAX;
    let mut found = None;
    for (i, b) in blocks.iter().enumerate() {
        let lo = (b.min - origin) * inverse;
        let hi = (b.max - origin) * inverse;
        let t = lo.min(hi);
        let depth = t.max_element();
        if depth > 0.001 && depth < closest && depth < lo.max(hi).min_element() {
            closest = depth;
            let axis = if t.y == depth {
                1
            } else if t.z == depth {
                2
            } else {
                0
            };
            let mut n = Vec3::ZERO;
            n[axis] = -ray[axis].signum();
            found = Some((i, depth, n));
        }
    }
    found
}

fn study(
    (atlas, clouds, blocks): (&Atlas, &Clouds, &[Block]),
    paint: Option<u32>,
    i: usize,
    p: Vec3,
    dx: Vec3,
    dy: Vec3,
    n: Vec3,
) -> [Vec3; 5] {
    let id = match blocks[i].id {
        4 if n.x.abs() > 0.5 => 5,
        8 if n.y.abs() > 0.5 => 5,
        other => other,
    };
    let mut base = linear(paint.unwrap_or(PAINT[id - 1]));
    let mut gap = 1.;
    for (j, b) in blocks.iter().enumerate() {
        if i != j {
            gap = p.distance(p.clamp(b.min, b.max)).min(gap);
        }
    }
    let mut contact = 0.81 * ramp(0.22, 0., gap);
    if id == 4 && p.y <= 0.14 {
        let board = p.z / 0.226;
        let seam = (phase(board) - 0.5).abs();
        contact = contact.max(0.93 * ramp(0.467, 0.499, seam));
        base *= 0.84 + phase(board.floor() * 0.419) * 0.27;
    }
    let pore_water = if id == 6 {
        ramp(2.34, 3.12, p.z)
    } else {
        ramp(0.64, 0., p.y)
    };
    let ink = atlas.ink(id, p, dx, dy, n);
    let wet = base * finish(ink, id <= 3, pore_water, 0.);
    let dry = base * finish(ink, id <= 3, 0., 0.);
    let old = clouds.cloud(p, dx, dy, base);

    let sky = vec3(0.44, 0.54, 0.73) * (1. + 0.21 * n.y);
    let sun = vec3(-0.70, 0.91, -0.72).normalize();
    let facing = n.dot(sun).max(0.);
    let sunlit = hit(blocks, p + n * 0.001, sun).is_none();
    let day = if sunlit {
        sky + facing * vec3(1.85, 1.44, 0.91)
    } else {
        sky
    };
    let lamp = EYE + vec3(0.14, -0.26, 0.) - p;
    let night = sky * 0.12
        + vec3(7.8, 3.8, 1.1) * (n.dot(lamp.normalize()).max(0.) / lamp.length_squared());
    let occlusion = Vec3::ONE - contact * vec3(0.63, 0.54, 0.43);
    [wet * day, wet * sky, wet * night, dry * day, old * day].map(|rgb| rgb * occlusion)
}

fn raster<const COUNT: usize>(
    blocks: &[Block],
    tilt: f32,
    sample: impl Fn(usize, Vec3, Vec3, Vec3, Vec3) -> [Vec3; COUNT],
) -> [Vec<u8>; COUNT] {
    let forward = vec3(0., tilt, 1.).normalize();
    let up = vec3(0., forward.z, -forward.y);
    let step = 2. * (0.5 * FOV).tan() / HEIGHT as f32;
    let mut views = std::array::from_fn(|_| Vec::with_capacity(WIDTH * HEIGHT * 3));
    for y in 0..HEIGHT {
        for x in 0..WIDTH {
            let u = (x as f32 + 0.5 - WIDTH as f32 / 2.) * step;
            let v = (HEIGHT as f32 / 2. - y as f32 - 0.5) * step;
            let ray = forward + Vec3::X * u + up * v;
            let (i, t, n) = hit(blocks, EYE, ray).unwrap();
            let p = EYE + t * ray;
            // Differentiate the same plane even at a silhouette.
            let differential = |axis: Vec3| t * step * (axis - ray * (axis.dot(n) / ray.dot(n)));
            let rgb = sample(i, p, differential(Vec3::X), differential(-up), n);
            for (view, color) in views.iter_mut().zip(rgb) {
                view.extend_from_slice(&srgb(color));
            }
        }
    }
    views
}

#[test]
#[ignore = "gallery.py invokes this after staging a local pack"]
fn gallery() {
    let out = PathBuf::from(std::env::var_os("PIGMENT_STUDY").unwrap());
    let atlas = Atlas::load(&out.join("pigments.pack"));
    let clouds = Clouds::load();
    let blocks = scene();
    let views = raster(&blocks, -0.235, |i, p, dx, dy, n| {
        study((&atlas, &clouds, &blocks), None, i, p, dx, dy, n)
    });
    for (view, name) in views
        .into_iter()
        .zip(["sun", "shade", "lantern", "dry", "cloud"])
    {
        fs::write(out.join(format!("{name}.rgb")), view).unwrap();
    }
    let blocks = cutting();
    let [cut] = raster(&blocks, -0.38, |i, p, dx, dy, n| {
        let paint = if n.y > 0.5 { 0xb8a26e } else { 0x746445 };
        [study((&atlas, &clouds, &blocks), Some(paint), i, p, dx, dy, n)[0]]
    });
    fs::write(out.join("cut.rgb"), cut).unwrap();
    // Six twelve-metre strips to expose a conspicuous repeated mark.
    let mut spans = Vec::with_capacity(3 * WIDTH * HEIGHT);
    let span = 12. / WIDTH as f32;
    for id in [1, 2, 3, 4, 6, 8] {
        let (up, normal) = if id == 6 {
            (Vec3::Z, Vec3::Y)
        } else {
            (Vec3::Y, Vec3::Z)
        };
        for y in 0..HEIGHT / 6 {
            for x in 0..WIDTH {
                let p = Vec3::X * (span * x as f32 - 6.) + up * (1.6 - span * y as f32);
                let ink = atlas.ink(id, p, Vec3::X * span, up * span, normal);
                spans
                    .extend_from_slice(&srgb(linear(PAINT[id - 1]) * finish(ink, id <= 3, 0., 0.)));
            }
        }
    }
    fs::write(out.join("spans.rgb"), spans).unwrap();
    for id in 1..=8 {
        let mut image = Vec::with_capacity(3 * N * N);
        for y in 0..N {
            for x in 0..N {
                let detail = if id == 8 {
                    atlas.tile(3, N - 1 - y, N - 1 - x)
                } else {
                    atlas.tile(id - 1, x, y)
                };
                image.extend_from_slice(&srgb(linear(PAINT[id - 1]) * detail));
            }
        }
        fs::write(out.join(format!("tile-{id}.rgb")), image).unwrap();
    }
}

// Check a primary-period displacement at eye-level density over a 12 m
// run. Carved end caps are smaller than a tile. The loom repeats by design.
pub(super) fn check_spans(bytes: &[u8]) {
    let atlas = Atlas::decode(bytes);
    for (id, length, height, horizontal) in [
        (1, 3.2, 3.2, false),
        (1, 3.87, 3.87, true),
        (2, 3.2, 3.2, false),
        (3, 3.6, 2.4, false),
        (4, 2.56, 1.28, false),
        (6, 2.56, 2.56, true),
        (8, 1.28, 2.56, false),
    ] {
        let (up, normal) = if horizontal {
            (Vec3::Z, Vec3::Y)
        } else {
            (Vec3::Y, Vec3::Z)
        };
        let luma = |p| {
            let ink = atlas.ink(id, p, Vec3::X * 0.006, up * 0.006, normal);
            2. * ink.truncate().dot(vec3(0.2126, 0.7152, 0.0722)) - 1.
        };
        for offset in [Vec3::X * length, up * height] {
            let (mut aa, mut ab, mut bb) = (0., 0., 0.);
            for i in 0..96 * 32 {
                let p = Vec3::X * ((i % 96) as f32 * 0.125 - 6.) + up * ((i / 96) as f32 * 0.075);
                let a = luma(p);
                let b = luma(p + offset);
                aa += a * a;
                ab += a * b;
                bb += b * b;
            }
            let correlation = ab / (aa * bb).sqrt();
            let rms = (aa / (96. * 32.)).sqrt();
            eprintln!("material {id} {offset} RMS {rms:.3}, repeat correlation {correlation:.3}");
            assert!(rms > 0.10 && correlation.abs() < 0.55);
        }
    }
    // A whole repeat in a pixel must recover the original dry paint,
    // including after projection, contrast compensation and layer mixing.
    for id in 1..=8 {
        let (up, normal) = if id == 6 {
            (Vec3::Z, Vec3::Y)
        } else {
            (Vec3::Y, Vec3::Z)
        };
        let ink = atlas.ink(id, Vec3::ZERO, Vec3::X * 12., up * 12., normal);
        let offset = finish(ink, id <= 3, 0., 0.) - Vec3::ONE;
        assert!(
            offset.abs().max_element() < 0.012,
            "distant tint on material {id}"
        );
    }
}

#[test]
fn damp_fills_pores_and_salt_needs_an_evaporation_front() {
    let open = vec4(0.5, 0.5, 0.5, 0.83);
    let dry = finish(open, true, 0., 0.);
    let wet = finish(open, true, 1., 0.);
    assert_eq!(dry, Vec3::ONE);
    assert!(wet.cmplt(dry).all());
    assert!(finish(open, true, 1., 1.).cmpgt(wet).all());
    assert!(
        finish(open, true, 0.38, 0.)
            .cmpgt(finish(open, false, 0.38, 0.))
            .all()
    );
    assert_eq!(finish(Vec4::splat(0.5), true, 0., 0.), Vec3::ONE);
}
