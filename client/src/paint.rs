//! Indexed swatches converted once to linear light. Geometry uses +Z toward the mill until upload.
pub use bevy::math::vec3 as v;
use bevy::{
    asset::RenderAssetUsages, mesh::Indices, prelude::*, render::render_resource::PrimitiveTopology,
};
pub const Y: Vec3 = Vec3::Y;
pub const X: Vec3 = Vec3::X;
pub const Z: Vec3 = Vec3::Z;
pub const GOLD: u32 = 0xf4ac50;
pub const COPPER: u32 = 0xb75a32;
pub const JADE: u32 = 0x398c80;
pub const BLUE: u32 = 0x244556;
pub const DARK: u32 = 0x492e32;
pub const WOOD: u32 = 0x955332;
pub const CREAM: u32 = 0xffe3a2;
pub const ROSE: u32 = 0xdd4730;
pub const LEAF: u32 = 0x638447;
pub fn tint(c: u32, f: f32) -> u32 {
    let ch = |i: u32| ((((c >> i) & 255) as f32 * f).clamp(0., 255.)) as u32;
    (ch(16) << 16) | (ch(8) << 8) | ch(0)
}
pub struct Dice(pub u64);
impl Dice {
    pub fn r(&mut self) -> f32 {
        self.0 = wire::stream(self.0, 53);
        (self.0 >> 40) as f32 / 16777216.
    }
    pub fn between(&mut self, a: f32, b: f32) -> f32 {
        a + (b - a) * self.r()
    }
    pub fn pick(&mut self, c: &[u32]) -> u32 {
        c[(self.r() * c.len() as f32) as usize]
    }
}
#[derive(Default)]
pub struct Paint {
    points: Vec<[f32; 3]>,
    normals: Vec<[f32; 3]>,
    colors: Vec<[f32; 4]>,
    indices: Vec<u32>,
}
impl Paint {
    pub fn translate(&mut self, delta: Vec3) {
        for [x, y, z] in &mut self.points {
            *x += delta.x;
            *y += delta.y;
            *z -= delta.z;
        }
    }
    pub fn len(&self) -> usize {
        self.points.len()
    }
    pub fn normals_from(&mut self, start: usize, f: impl Fn(Vec3) -> Vec3) {
        for (&[x, y, z], normal) in self.points[start..].iter().zip(&mut self.normals[start..]) {
            let n = f(v(x, y, -z)).normalize_or_zero();
            if n != Vec3::ZERO {
                *normal = [n.x, n.y, -n.z];
            }
        }
    }
    pub fn breeze_from(&mut self, start: usize, amount: f32) {
        for c in &mut self.colors[start..] {
            c[3] = 1. - amount.clamp(0., 1.);
        }
    }
    // Positive alpha remains the rigidity of ordinary grass and cloth.
    // Encode leaf volumes in (-1, 0), fringing shoots in (-2, -1).
    pub fn crown_from(&mut self, start: usize, flex: f32, fringe: bool) {
        debug_assert!(flex > 0. && flex < 1.);
        for c in &mut self.colors[start..] {
            c[3] = if fringe { -1. - flex } else { -flex };
        }
    }
    pub fn wind_from(&mut self, start: usize) {
        self.wind_from_site(start, 0.);
    }
    pub fn wind_from_site(&mut self, start: usize, dz: f32) {
        for (point, color) in self.points[start..].iter().zip(&mut self.colors[start..]) {
            let [x, y, z] = *point;
            let flex = ((y - wire::ground(x, -z + dz)) / 0.79).clamp(0., 1.);
            color[3] = 1. - flex * flex;
        }
    }
    pub fn mesh(self) -> Mesh {
        Mesh::new(
            PrimitiveTopology::TriangleList,
            RenderAssetUsages::RENDER_WORLD,
        )
        .with_inserted_attribute(Mesh::ATTRIBUTE_POSITION, self.points)
        .with_inserted_attribute(Mesh::ATTRIBUTE_NORMAL, self.normals)
        .with_inserted_attribute(Mesh::ATTRIBUTE_COLOR, self.colors)
        .with_inserted_indices(Indices::U32(self.indices))
    }
    fn point(&mut self, a: Vec3, n: Vec3, c: u32) {
        self.points.push([a.x, a.y, -a.z]);
        self.normals.push([n.x, n.y, -n.z]);
        let ch = |i: u32| {
            let x = ((c >> i) & 255) as f32 / 255.;
            x * x * (0.62 + 0.38 * x)
        };
        self.colors.push([ch(16), ch(8), ch(0), 1.]);
    }
    pub fn face(&mut self, ps: &[Vec3], cs: &[u32], out: Vec3) {
        let mut n = (ps[1] - ps[0]).cross(ps[2] - ps[0]).normalize_or_zero();
        if n == Vec3::ZERO {
            return;
        }
        let flip = n.dot(out) < 0.;
        if flip {
            n = -n;
        }
        let b = self.points.len() as u32;
        for (i, q) in ps.iter().enumerate() {
            self.point(*q, n, cs[i % cs.len()]);
        }
        for i in 1..ps.len() as u32 - 1 {
            if flip {
                self.indices.extend([b, b + i, b + i + 1])
            } else {
                self.indices.extend([b, b + i + 1, b + i])
            }
        }
    }
    pub fn slab(&mut self, q: Vec3, u: Vec3, w: Vec3, h: Vec3, c: u32) {
        let (u, w, h) = (u * 0.5, w * 0.5, h * 0.5);
        for (a, b, d) in [(u, w, h), (w, h, u), (h, u, w)] {
            for s in [-1., 1.] {
                let o = q + d * s;
                self.face(&[o - a - b, o + a - b, o + a + b, o - a + b], &[c], d * s);
            }
        }
    }
    pub fn block(&mut self, q: Vec3, d: Vec3, c: u32) {
        self.slab(q, X * d.x, Y * d.y, Z * d.z, c)
    }
    pub fn beam(&mut self, a: Vec3, b: Vec3, w: f32, c: u32) {
        let d = b - a;
        let n = d.normalize_or_zero();
        let u = n
            .cross(if n.y.abs() > 0.9 { Z } else { Y })
            .normalize_or_zero();
        self.slab((a + b) * 0.5, d, u * w, u.cross(n) * w, c);
    }
    pub fn spar(&mut self, a: Vec3, b: Vec3, r: f32, s: f32, c: u32, n: usize) {
        let dir = (b - a).normalize_or_zero();
        let u = dir
            .cross(if dir.y.abs() > 0.88 { Z } else { Y })
            .normalize_or_zero();
        let w = u.cross(dir);
        let rim = |i: usize| {
            let t = i as f32 * std::f32::consts::TAU / n as f32;
            u * t.cos() + w * t.sin()
        };
        for i in 0..n {
            let (h, j) = (rim(i), rim(i + 1));
            let (aa, ab, bb, ba) = (a + r * h, a + r * j, b + s * j, b + s * h);
            self.face(&[aa, ab, bb, ba], &[c], h + j);
            self.face(&[a, aa, ab], &[c], -dir);
            self.face(&[b, ba, bb], &[c], dir);
        }
    }
    pub fn profile(&mut self, q: Vec3, rows: &[(f32, f32, u32)], n: usize) {
        for pair in rows.windows(2) {
            let (y, r, c) = pair[0];
            let (h, s, _) = pair[1];
            self.spar(q + Y * y, q + Y * h, r, s, c, n)
        }
    }
    pub fn oval(&mut self, q: Vec3, size: Vec3, c: u32, n: usize) {
        let pt = |i: usize, j: usize| {
            let a = (i as f32 + 0.33 * (j % 2) as f32) * std::f32::consts::TAU / n as f32;
            let b = (j as f32 / 4. - 0.5) * std::f32::consts::PI;
            q + size * v(a.cos() * b.cos(), b.sin(), a.sin() * b.cos())
        };
        for i in 0..n {
            for j in 0..4 {
                let (a, b, d, e) = (pt(i, j), pt(i + 1, j), pt(i + 1, j + 1), pt(i, j + 1));
                let k = tint(c, 0.78 + 0.082 * j as f32);
                if j == 0 {
                    self.face(&[a, d, e], &[k], e - q)
                } else if j == 3 {
                    self.face(&[a, b, d], &[k], a - q)
                } else {
                    self.face(&[a, b, d, e], &[k], a - q)
                }
            }
        }
    }
    pub fn band(
        &mut self,
        q: Vec3,
        u: Vec3,
        w: Vec3,
        inner: f32,
        outer: f32,
        start: f32,
        end: f32,
        c: u32,
    ) {
        let count = ((end - start).abs() * 5.).ceil() as usize;
        let pt = |i: usize| {
            let a = start + (end - start) * i as f32 / count as f32;
            u * a.cos() + w * a.sin()
        };
        for i in 0..count {
            let (a, b) = (pt(i), pt(i + 1));
            self.face(
                &[q + a * inner, q + a * outer, q + b * outer, q + b * inner],
                &[c],
                u.cross(w),
            );
        }
    }
}
#[derive(Asset, bevy::render::render_resource::AsBindGroup, Reflect, Debug, Clone, Default)]
pub struct Gouache {
    #[uniform(100)]
    pub world_seconds: f32,
    #[texture(101)]
    #[sampler(102)]
    pub leafage: Handle<Image>,
    #[texture(103)]
    #[sampler(104)]
    pub clouds: Handle<Image>,
    #[uniform(105)]
    pub front: Vec4,
}
impl bevy::pbr::MaterialExtension for Gouache {
    fn vertex_shader() -> bevy::shader::ShaderRef {
        "wind.wgsl".into()
    }
    fn fragment_shader() -> bevy::shader::ShaderRef {
        "gouache.wgsl".into()
    }
}
pub type Surface = bevy::pbr::ExtendedMaterial<StandardMaterial, Gouache>;

// Dense, square, uncompressed mip chains, from full size down to 1×1.
pub fn tile<const N: u32>(
    name: &str,
    bundled: &'static [u8],
    magic: &[u8; 8],
    format: bevy::render::render_resource::TextureFormat,
) -> Image {
    use bevy::{
        image::{ImageAddressMode, ImageSampler, ImageSamplerDescriptor, TextureFormatPixelInfo},
        render::render_resource::{Extent3d, TextureDimension},
    };
    assert!(N.is_power_of_two());
    let levels = N.ilog2() + 1;
    let texels: u32 = (0..levels).map(|i| (N >> i).pow(2)).sum();
    let size = texels as usize * format.pixel_size().expect("uncompressed tile format");
    let body = wire::content::read(name, bundled, magic, size + 40)
        .unwrap_or_else(|error| panic!("{error}"));
    assert_eq!(body.len(), size, "{name}: incomplete mip chain");
    let mut image = Image::new_uninit(
        Extent3d {
            width: N,
            height: N,
            depth_or_array_layers: 1,
        },
        TextureDimension::D2,
        format,
        RenderAssetUsages::RENDER_WORLD,
    );
    image.texture_descriptor.mip_level_count = levels;
    image.data = Some(body.into_owned());
    image.sampler = ImageSampler::Descriptor(ImageSamplerDescriptor {
        address_mode_u: ImageAddressMode::Repeat,
        address_mode_v: ImageAddressMode::Repeat,
        ..ImageSamplerDescriptor::linear()
    });
    image
}

pub fn leafage() -> Image {
    tile::<512>(
        "leafage",
        include_bytes!("../../content/current/leafage.pack"),
        b"MILLl001",
        bevy::render::render_resource::TextureFormat::Rg8Unorm,
    )
}

#[test]
fn crown_atlas_is_precompiled_and_filtered() {
    let image = leafage();
    assert_eq!(image.texture_descriptor.mip_level_count, 10);
    assert_eq!(image.data.unwrap().len(), 699_050);
}
