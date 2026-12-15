//! Short-range ambient occlusion for boots, hooves and paws. Index the
//! posed joints, so a lifted foot naturally stops obscuring the ground.
//! No decals, ray tests or extra draws. Tile membership only limits work.
use bevy::{prelude::*, render::render_resource::ShaderType};

const CELLS: usize = 8;
const PITCH: f32 = 4.;
const HALF: f32 = PITCH * CELLS as f32 * 0.5;
// One bit per pair. Two pairs each for the goat and the hunter.
// Keep the fixed uniform layout in step with gouache.wgsl.
const PAIRS: usize = 20;
const _: () = assert!(wire::RESIDENTS + wire::MAX + 4 <= PAIRS);

#[derive(Resource, Clone, Debug, Reflect, ShaderType)]
pub struct Contacts {
    grid: Vec4,
    tiles: [UVec4; CELLS * CELLS / 4],
    feet: [Vec4; 2 * PAIRS],
}

impl Default for Contacts {
    fn default() -> Self {
        Self {
            grid: Vec4::ZERO,
            tiles: [UVec4::ZERO; CELLS * CELLS / 4],
            feet: [Vec4::ZERO; 2 * PAIRS],
        }
    }
}

impl Contacts {
    pub fn begin(&mut self, eye: Vec3) {
        *self = Self::default();
        self.grid = Vec4::new(eye.x - HALF, eye.z - HALF, PITCH.recip(), 0.);
    }

    /// A sphere of comparable projected area approximates the sole. Store
    /// its world-space centre and squared radius. Zero means absent.
    pub fn place(&mut self, pair: usize, right: bool, center: Vec3, radius: f32) {
        let local = center.xz() - self.grid.xy();
        let distance = (local - Vec2::splat(HALF)).length_squared();
        let fade = ((196. - distance) / (196. - 144.)).clamp(0., 1.);
        if fade == 0. || radius <= 0. {
            return;
        }
        self.grid.w = 1.;
        self.feet[pair * 2 + usize::from(right)] = center.extend(radius * radius * fade);
        let cell = |m: f32| ((m / PITCH) as usize).min(CELLS - 1);
        let reach = radius * 5.;
        for z in cell(local.y - reach)..=cell(local.y + reach) {
            for x in cell(local.x - reach)..=cell(local.x + reach) {
                let i = z * CELLS + x;
                self.tiles[i / 4][i % 4] |= 1 << pair;
            }
        }
    }
}

#[test]
fn feet_span_tile_boundaries_and_clear_when_an_actor_leaves() {
    let mut map = Contacts::default();
    let eye = Vec3::new(-135.5, 12., 315.4);
    map.begin(eye);
    map.place(0, false, eye - Vec3::Y, 0.12);
    map.place(PAIRS - 1, true, eye - Vec3::Y * 0.8, 0.08);
    for i in 0..64 {
        let present = matches!(i, 27 | 28 | 35 | 36);
        assert_eq!(
            map.tiles[i / 4][i % 4],
            if present { 1 | (1 << (PAIRS - 1)) } else { 0 }
        );
    }
    // The fragment must see the height difference, including on a bridge.
    assert!(map.feet[2 * PAIRS - 1].y > map.feet[0].y);
    assert_eq!(map.feet[1].w, 0.);
    map.begin(eye + Vec3::X * HALF);
    map.place(0, false, eye, 0.12);
    assert_eq!(map.grid.w, 0.);
    assert!(map.feet.iter().all(|f| *f == Vec4::ZERO));
    assert!(map.tiles.iter().all(|t| *t == UVec4::ZERO));
}
