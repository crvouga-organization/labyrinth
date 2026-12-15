//! Shared between the lab-paint example and the native upload path.
use lab_paint::Paint;

pub const MAGIC: &[u8; 8] = b"MILLB001";
pub const LIMIT: usize = 1 << 20;

#[derive(Clone, Copy, Debug, Eq, Hash, PartialEq)]
pub enum Kind {
    Tree,
    Shrub,
    Fern,
}

impl Kind {
    pub const ALL: [Self; 3] = [Self::Tree, Self::Shrub, Self::Fern];

    pub fn budget(self) -> [usize; 2] {
        match self {
            Self::Tree => [5000, 900],
            Self::Shrub => [1800, 350],
            Self::Fern => [1200, 220],
        }
    }
}

pub struct Plant {
    pub kind: Kind,
    pub near: Paint,
    pub far: Paint,
    /// Metres above the root. Both bounds include both rest poses.
    pub height: f32,
    /// Horizontal distance in metres from the pivot before gust displacement.
    pub radius: f32,
}

// Paint's older formats intentionally skip the optional surface stream.
// Store it explicitly beside each mesh, in Kind::ALL and near/far order.
pub type Bank = [[(Paint, Vec<[f32; 2]>); 2]; Kind::ALL.len()];

pub fn load(bundled: &'static [u8]) -> Vec<Plant> {
    let body = wire::content::read("bower", bundled, MAGIC, LIMIT)
        .unwrap_or_else(|error| panic!("{error}"));
    decode(&body).unwrap_or_else(|error| panic!("bower.pack: {error}"))
}

pub fn decode(body: &[u8]) -> Result<Vec<Plant>, String> {
    use bincode::Options;
    let bank: Bank = bincode::DefaultOptions::new()
        .with_fixint_encoding()
        .with_limit(LIMIT as u64)
        .reject_trailing_bytes()
        .deserialize(body)
        .map_err(|e| e.to_string())?;
    let mut plants = Vec::with_capacity(Kind::ALL.len());
    for (kind, mut pair) in Kind::ALL.into_iter().zip(bank) {
        let mut height = 0_f32;
        let mut square = 0_f32;
        for ((mesh, detail), budget) in pair.iter_mut().zip(kind.budget()) {
            let count = mesh.len();
            if mesh.indices.is_empty()
                || !mesh.indices.len().is_multiple_of(3)
                || mesh.indices.len() > budget * 3
                || count > mesh.indices.len()
                || mesh.indices.iter().any(|&i| i as usize >= count)
                || mesh.normals.len() != count
                || mesh.colors.len() != count
                || detail.len() != count
                || mesh
                    .normals
                    .iter()
                    .flatten()
                    .chain(mesh.colors.iter().flatten())
                    .chain(detail.iter().flatten())
                    .any(|f| !f.is_finite())
            {
                return Err(format!("invalid {kind:?} attributes"));
            }
            for &[x, y, z] in &mesh.points {
                if ![x, y, z].iter().all(|v| v.abs() <= 16.) {
                    return Err(format!("invalid {kind:?} extent"));
                }
                height = height.max(y);
                square = square.max(x * x + z * z);
            }
            mesh.detail = std::mem::take(detail);
        }
        let [(near, _), (far, _)] = pair;
        plants.push(Plant {
            kind,
            near,
            far,
            height,
            radius: square.sqrt(),
        });
    }
    Ok(plants)
}
