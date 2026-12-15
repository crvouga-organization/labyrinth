//! Build render-ready batches on the compute pool. The actor and collision
//! inventories remain independent of the residency of these visual assets.
use super::*;
use bevy::camera::primitives::Aabb;

const FORMS: usize = wire::grove::Form::COUNT as usize;
const _: () = assert!(2 * FORMS <= u128::BITS as usize);

// Distinct handles for the same silhouette at different levels of detail.
#[derive(Clone, Copy)]
pub(super) struct Template(pub usize);
impl Template {
    pub fn bit(self) -> u128 {
        1_u128 << self.0
    }
}

pub(super) struct Stem {
    pub template: Template,
    pub pose: Transform,
}

#[derive(Clone, Copy)]
pub(super) enum Kind {
    Solid,
    Crown,
    Shared(Template),
}

pub(super) struct Part {
    pub kind: Kind,
    pub mesh: Mesh,
    pub bounds: Aabb,
    pub bytes: usize,
}

#[derive(Default)]
pub(super) struct Stand {
    pub parts: Vec<Part>,
    pub stems: Vec<Stem>,
}

impl Stand {
    fn add(&mut self, kind: Kind, b: Paint) {
        if b.points.is_empty() {
            return;
        }
        // Assets are render-world-only and the same handle may be reused
        // long after its CPU positions have been discarded. Keep a tight
        // local box on each instance, expanded for shader-driven movement.
        let mut lo = Vec3::splat(f32::INFINITY);
        let mut hi = -lo;
        for &vertex in &b.points {
            let q = Vec3::from(vertex);
            lo = lo.min(q);
            hi = hi.max(q);
        }
        // Shared stems get this world-space margin after their height is
        // known. The shader bends tips in metres, independent of the model.
        let wind = Vec3::splat(if matches!(kind, Kind::Shared(_)) {
            0.
        } else {
            WIND_MARGIN
        });
        let bounds = Aabb::from_min_max(lo - wind, hi + wind);
        let corners = b.indices.len();
        let count = b.points.len();
        let mesh = b.mesh();
        let bytes = mesh.get_vertex_size() as usize * count + 4 * corners;
        self.parts.push(Part {
            kind,
            mesh,
            bounds,
            bytes,
        });
    }
}

// Peak crown excursion in wind.wgsl is under 0.33 m, grass under 0.27 m.
pub(super) const WIND_MARGIN: f32 = 0.36;

pub(super) fn prepare(seed: u64, origin: Tile, patch: Patch, mut loaded: u128) -> Stand {
    let mut stand = Stand::default();
    match patch {
        Patch::Ground => {
            let mut ground = Paint::default();
            for key in sheet(origin) {
                terrain_mesh(seed, key, &mut ground);
            }
            stand.add(Kind::Solid, ground);
        }
        Patch::Growth(lod) => {
            if lod > 0 {
                let rows = heights(seed, origin);
                if !submerged(seed, origin, &rows) {
                    let mut plots = [(); 4].map(|_| Paint::default());
                    sward(&mut plots, seed, origin, lod, &rows);
                    for plot in plots {
                        stand.add(Kind::Solid, plot);
                    }
                }
            }
            for tree in region::trees(seed, origin) {
                let P { x, z } = tree.pos;
                let base = v(x, region::height(seed, x, z), z);
                // A broad bole has visibly different roots and collision.
                // Preserve its full silhouette from any distance. Ordinary
                // trees regain individual root detail within walking range.
                let broad = tree.radius() > 0.04 * tree.height;
                if broad || lod == 2 {
                    let mut crown = Paint::default();
                    woodland::tree(
                        &mut crown,
                        tree.seed,
                        base,
                        tree.height,
                        if broad { 3 } else { 2 },
                    );
                    stand.add(Kind::Crown, crown);
                    continue;
                }

                let (key, yaw) = woodland::instance(tree.seed);
                debug_assert!((key as usize) < FORMS);
                let template = Template(lod as usize * FORMS + key as usize);
                if loaded & template.bit() == 0 {
                    stand.add(Kind::Shared(template), woodland::model(key, lod as u8));
                    loaded |= template.bit();
                }
                let pose = Transform::from_translation(v(x, base.y, -z))
                    .with_rotation(Quat::from_rotation_y(yaw))
                    .with_scale(Vec3::splat(tree.height));
                stand.stems.push(Stem { template, pose });
            }
        }
    }
    stand
}
