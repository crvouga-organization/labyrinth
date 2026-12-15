//! Small CPU contact sheet for the two real mesh buffers. Rest pose, a
//! diffuse sun and cool fill, with approximate leafage sampling. No Bevy.
use crate::format::{self, Kind, Plant};
use glam::{Vec2, Vec3, vec2, vec3};
use std::{fs, path::Path};

struct View {
    eye: Vec3,
    forward: Vec3,
    across: Vec3,
    down: Vec3,
    focus: f32,
    size: Vec2,
}

impl View {
    fn new(eye: Vec3, target: Vec3, width: usize, height: usize, fov: f32) -> Self {
        let forward = (target - eye).normalize();
        let across = forward.cross(Vec3::Y).normalize();
        Self {
            eye,
            forward,
            across,
            down: forward.cross(across),
            focus: 0.5 * height as f32 / (0.5 * fov.to_radians()).tan(),
            size: vec2(width as f32, height as f32),
        }
    }

    fn project(&self, p: Vec3) -> Vec3 {
        let d = p - self.eye;
        let inv = 1. / d.dot(self.forward);
        let xy = vec2(d.dot(self.across), d.dot(self.down)) * (self.focus * inv);
        (self.size * 0.5 + xy).extend(inv)
    }
}

// RG coverage and fold light, sampled from the game's own mip chain.
fn sample(tile: &[u8], uv: Vec2, mip: f32) -> Vec2 {
    let n = 512usize >> (mip.round().clamp(0., 9.) as usize);
    let offset = (512 * 512 - n * n) * 8 / 3;
    let xy = uv * n as f32 - Vec2::splat(0.5);
    let base = xy.floor().as_ivec2();
    let t = xy - xy.floor();
    let tap = |i: i32, j: i32| {
        let x = (base.x + i) as usize & (n - 1);
        let y = (base.y + j) as usize & (n - 1);
        let k = offset + 2 * (y * n + x);
        vec2(tile[k] as f32, tile[k + 1] as f32) / 255.
    };
    tap(0, 0)
        .lerp(tap(1, 0), t.x)
        .lerp(tap(0, 1).lerp(tap(1, 1), t.x), t.y)
}

fn leaves(tile: &[u8], p: Vec3, n: Vec3, eye: Vec3, fringe: bool, mip: f32) -> Option<Vec3> {
    let a = sample(tile, vec2(p.x + 0.38 * p.z, p.y - 0.34 * p.z) * 0.245, mip);
    let b = sample(
        tile,
        vec2(p.z - 0.42 * p.x, -p.y + 0.58 * p.x) * 0.148,
        mip - 0.72,
    );
    let t = ((n.z.abs() - n.x.abs() + 0.35) / 0.7).clamp(0., 1.);
    let marks = a.lerp(b, 0.9 - 0.8 * t * t * (3. - 2. * t));
    let rim = 1. - n.dot((eye - p).normalize()).abs();
    let limit = 0.34 + 0.25 * rim + if fringe { 0.13 } else { 0. };
    (marks.x >= limit).then(|| vec3(0.19, 0.29, 0.55) + marks.y * vec3(1.63, 1.45, 0.91))
}

fn scene(view: &View, plants: &[Plant], far: bool, tile: &[u8]) -> (Vec<u8>, usize) {
    let [width, height] = view.size.as_uvec2().to_array().map(|k| k as usize);
    let mut depth = vec![0f32; width * height];
    let mut pixels = vec![[0u8; 3]; width * height];
    let sun = vec3(-0.73, 0.82, 0.43).normalize();
    let rgb = |color: Vec3| {
        color
            .to_array()
            .map(|v| (v.max(0.).powf(1. / 2.2) * 255.) as u8)
    };
    let root = |kind: Kind| match kind {
        _ if plants.len() == 1 => Vec3::ZERO,
        Kind::Tree => vec3(-0.72, 0., -0.64),
        Kind::Shrub => vec3(0.67, 0., 0.14),
        Kind::Fern => vec3(-0.19, 0., 1.06),
    };
    for (k, pixel) in pixels.iter_mut().enumerate() {
        let uv = vec2((k % width) as f32, (k / width) as f32) - view.size * 0.5;
        let ray = view.forward + (view.across * uv.x + view.down * uv.y) / view.focus;
        let sky = vec3(0.67, 0.8, 0.78).lerp(vec3(0.22, 0.47, 0.58), ray.y.clamp(0., 1.));
        let mut color = sky;
        if ray.y < 0. {
            let d = -view.eye.y / ray.y;
            let p = view.eye + d * ray;
            let mut ground = vec3(0.23, 0.235, 0.159);
            // Approximate contact on the study floor only.
            for plant in plants {
                let r = (p - root(plant.kind)).length_squared();
                let spread = if plant.kind == Kind::Tree { 2.4 } else { 0.37 };
                ground *= 1. - 0.80 * (-r / spread).exp();
            }
            color = ground.lerp(sky, 1. - (-d * 0.034).exp());
        }
        *pixel = rgb(color);
    }
    for plant in plants {
        let mesh = if far { &plant.far } else { &plant.near };
        let points: Vec<_> = mesh
            .points
            .iter()
            .map(|&p| Vec3::from(p) + root(plant.kind))
            .collect();
        let projected: Vec<_> = points.iter().map(|&p| view.project(p)).collect();
        for tri in mesh.indices.chunks_exact(3) {
            let ix = [tri[0], tri[1], tri[2]].map(|k| k as usize);
            let [a, b, c] = ix.map(|i| projected[i]);
            let inv = vec3(a.z, b.z, c.z);
            if inv.min_element() <= 0. {
                continue;
            }
            let lo = a.min(b).min(c).truncate().max(Vec2::ZERO).as_uvec2();
            let hi = a.max(b).max(c).truncate().ceil().min(view.size).as_uvec2();
            let u = (b - a).truncate();
            let v = (c - a).truncate();
            let area = u.perp_dot(v);
            if area.abs() < 0.0001 {
                continue;
            }
            let alpha = mesh.colors[ix[0]][3];
            for y in lo.y..hi.y {
                for x in lo.x..hi.x {
                    let delta = vec2(x as f32 + 0.5, y as f32 + 0.5) - a.truncate();
                    let s = delta.perp_dot(v) / area;
                    let t = u.perp_dot(delta) / area;
                    if s < 0. || t < 0. || s + t > 1. {
                        continue;
                    }
                    let k = y as usize * width + x as usize;
                    let w = vec3(1. - s - t, s, t) * inv;
                    let z = w.element_sum();
                    if z <= depth[k] {
                        continue;
                    }
                    let blend = |[a, b, c]: [Vec3; 3]| (w.x * a + w.y * b + w.z * c) / z;
                    let p = blend(ix.map(|i| points[i]));
                    if p.y < 0. {
                        continue;
                    }
                    let n = blend(ix.map(|i| Vec3::from(mesh.normals[i]))).normalize_or_zero();
                    let mut paint = blend(ix.map(|i| Vec3::from_slice(&mesh.colors[i])));
                    if alpha < 0. {
                        let mip = (125. / (view.focus * z)).log2();
                        let Some(ink) = leaves(tile, p, n, view.eye, alpha < -1., mip) else {
                            continue;
                        };
                        paint *= ink;
                    }
                    let sky = vec3(0.31, 0.41, 0.53) * (0.86 + 0.22 * n.y);
                    let light = vec3(1.39, 1.24, 0.94) * n.dot(sun).max(0.);
                    let contact = (p.y * 4.).clamp(0.35, 1.);
                    pixels[k] = rgb(paint * (sky + light) * contact);
                    depth[k] = z;
                }
            }
        }
    }
    let count = depth.iter().filter(|&&d| d > 0.).count();
    let mut ppm = format!("P6\n{width} {height}\n255\n").into_bytes();
    ppm.extend_from_slice(pixels.as_flattened());
    (ppm, count)
}

// Whole-plant projected coverage from twelve azimuths at 1.6 m eye height.
// Keep the complete sweep and report the worst angle, even on regressions.
fn survey(plants: &[Plant], tile: &[u8]) {
    for plant in plants {
        let range = match plant.kind {
            Kind::Tree => 24.,
            Kind::Shrub => 10.,
            Kind::Fern => 6.,
        };
        let mut errors = [0_f32; 12];
        for (i, error) in errors.iter_mut().enumerate() {
            let angle = (i as f32 * 30.).to_radians();
            let eye = vec3(angle.sin() * range, 1.6, angle.cos() * range);
            let view = View::new(eye, vec3(0., plant.height * 0.5, 0.), 320, 320, 44.);
            let [near, far] =
                [false, true].map(|lod| scene(&view, std::slice::from_ref(plant), lod, tile).1);
            *error = 100. * (far as f32 / near as f32 - 1.);
        }
        let (worst, peak) = errors
            .iter()
            .enumerate()
            .max_by(|(_, a), (_, b)| a.abs().total_cmp(&b.abs()))
            .unwrap();
        let mut sorted = errors.map(f32::abs);
        sorted.sort_by(f32::total_cmp);
        println!(
            "{:?} at {range} m, median absolute area change {:.1}%, worst {peak:+.1}% at {} degrees, all changes {errors:.1?}",
            plant.kind,
            (sorted[5] + sorted[6]) * 0.5,
            worst * 30
        );
    }
}

pub fn render() {
    let path = std::env::args_os().nth(2).expect("study output directory");
    let path = Path::new(&path);
    fs::create_dir_all(path).unwrap();
    let plants = format::load(&[]);
    let atlas = wire::content::read("leafage", &[], b"MILLl001", 699090).unwrap();
    survey(&plants, &atlas);
    for (name, view) in [
        (
            "crown",
            View::new(vec3(2.2, 1.6, 8.1), vec3(0.1, 4.6, 0.), 800, 1000, 65.),
        ),
        (
            "fronds",
            View::new(
                vec3(1.35, 1.6, 2.86),
                vec3(0.14, 0.74, 0.78),
                1200,
                800,
                49.,
            ),
        ),
        (
            "distance",
            View::new(vec3(-7., 1.6, 23.), vec3(0.1, 4.8, 0.), 800, 600, 42.),
        ),
    ] {
        for (lod, far) in [("near", false), ("far", true)] {
            let (image, area) = scene(&view, &plants, far, &atlas);
            fs::write(path.join(format!("{name}-{lod}.ppm")), image).unwrap();
            println!("{name}-{lod}  {area} covered pixels");
        }
    }
}
