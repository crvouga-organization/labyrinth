//! Old trees, understory and exposed bedrock. One offline fit controls
//! the root matrix, visual LOD pair and the collision inventory.
use crate::{
    P,
    grove::{X, Z},
    p,
    region::Tile,
    valley::PAGES,
};
use std::sync::OnceLock;

pub const TREE: u8 = 0;
pub const SHRUB: u8 = 1;
pub const FERN: u8 = 2;
pub const ROCK: u8 = 3;
pub const FORMS: usize = 8;
pub const MAGIC: &[u8; 8] = b"MILLk002";
pub const LIMIT: usize = 3_000_000;
pub const CELLS: usize = (X.end - X.start) as usize * (Z.end - Z.start) as usize;
const INDEX: usize = CELLS * PAGES + 1;
pub(crate) static BUNDLED: &[u8] = include_bytes!("../../content/current/regrowth.pack");

#[derive(Clone, Copy, Debug)]
pub struct Instance {
    pub model: u8,
    pub pos: P,
    pub base: f32,
    pub scale: f32,
    /// Rotation about Bevy +Y in radians, negative in the physical survey.
    pub yaw: f32,
}
/// Compact dimensions of a source form, before applying its uniform scale.
/// A zero solid radius denotes pass-through foliage. Rocks use a disk only
/// for broad phase and route clearance, then the fitted triangles for contact.
#[derive(Clone, Copy, Debug)]
pub struct Envelope {
    pub height: f32,
    pub radius: f32,
    pub solid: f32,
}
pub fn form(model: u8) -> Envelope {
    inventory().bounds[model as usize]
}
impl Instance {
    pub fn solid_radius(self) -> f32 {
        form(self.model).solid * self.scale
    }
    pub fn height(self) -> f32 {
        form(self.model).height * self.scale
    }
}
#[derive(Default)]
pub struct Mesh {
    pub points: Vec<[f32; 3]>,
    pub faces: Vec<[u32; 3]>,
}
struct Inventory {
    bounds: [Envelope; FORMS],
    rocks: [Mesh; FORMS - ROCK as usize],
    index: Vec<usize>,
    instances: Vec<Instance>,
}
pub fn address((x, z): Tile) -> Option<usize> {
    if !X.contains(&x) || !Z.contains(&z) {
        return None;
    }
    Some(((z - Z.start) * (X.end - X.start) + x - X.start) as usize)
}
pub fn in_tile(seed: u64, tile: Tile) -> &'static [Instance] {
    let Some(i) = address(tile) else { return &[] };
    let a = inventory();
    let k = crate::worlds::slot(seed) * CELLS + i;
    &a.instances[a.index[k]..a.index[k + 1]]
}
pub fn all(seed: u64) -> &'static [Instance] {
    let a = inventory();
    let start = crate::worlds::slot(seed) * CELLS;
    &a.instances[a.index[start]..a.index[start + CELLS]]
}
pub fn collision(model: u8) -> &'static Mesh {
    &inventory().rocks[(model - ROCK) as usize]
}
fn inventory() -> &'static Inventory {
    static CATALOG: OnceLock<Inventory> = OnceLock::new();
    CATALOG.get_or_init(|| {
        let data = crate::content::read("regrowth", BUNDLED, MAGIC, LIMIT)
            .expect("check the regrowth bank");
        assert_eq!(
            data.as_ref(),
            &BUNDLED[8..BUNDLED.len() - 32],
            "incompatible island collision release"
        );
        decode(&data)
    })
}
fn decode(mut data: &[u8]) -> Inventory {
    fn word<const N: usize>(data: &mut &[u8]) -> [u8; N] {
        let (v, rest) = data.split_first_chunk::<N>().expect("short regrowth bank");
        *data = rest;
        *v
    }
    let float = |s: &mut &[u8]| f32::from_le_bytes(word(s));
    let count = |s: &mut &[u8]| u16::from_le_bytes(word(s)) as usize;
    let bounds = std::array::from_fn(|model| {
        let [height, radius, solid] = std::array::from_fn(|_| float(&mut data));
        assert!(height.is_finite() && height > 0. && radius.is_finite() && radius > 0.);
        assert!((0. ..=radius + 0.001).contains(&solid));
        assert_eq!(solid == 0., matches!(model as u8, SHRUB | FERN));
        Envelope {
            height,
            radius,
            solid,
        }
    });
    let rocks = std::array::from_fn(|_| {
        let vertices = count(&mut data);
        let triangles = count(&mut data);
        assert!((4..=1600).contains(&vertices) && (4..=400).contains(&triangles));
        let points = (0..vertices)
            .map(|_| std::array::from_fn(|_| float(&mut data)))
            .collect();
        let faces = (0..triangles)
            .map(|_| {
                std::array::from_fn(|_| {
                    let i = count(&mut data);
                    assert!(i < vertices);
                    i as u32
                })
            })
            .collect();
        Mesh { points, faces }
    });
    let index: Vec<_> = (0..INDEX)
        .map(|_| u32::from_le_bytes(word(&mut data)) as usize)
        .collect();
    let stride = 16;
    assert_eq!(index[0], 0);
    assert!(index.is_sorted());
    assert_eq!(index[INDEX - 1] * stride, data.len());
    let instances = data
        .chunks_exact(stride)
        .map(|mut r| {
            let pos = p(float(&mut r), float(&mut r));
            let base = float(&mut r);
            let yaw = count(&mut r) as f32 * (std::f32::consts::TAU / 65536.);
            let [scale, model] = word(&mut r);
            assert!(
                model < FORMS as u8
                    && scale > 0
                    && scale <= 192
                    && base.is_finite()
                    && pos.x.is_finite()
                    && pos.z.is_finite()
            );
            Instance {
                pos,
                base,
                scale: scale as f32 / 16.,
                yaw,
                model,
            }
        })
        .collect();
    Inventory {
        bounds,
        rocks,
        index,
        instances,
    }
}
