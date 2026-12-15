//! Shared between the offline packer and the client. All lengths in metres.
use lab_paint::{Paint, v};

pub const MAGIC: &[u8; 8] = b"MILLS001";
pub const LIMIT: usize = 192_000;
pub const BUDGET: [usize; 2] = [2400, 400];
pub const VERTEX_BYTES: usize = 14;
const UNIT: f32 = 1. / 16384.;

#[derive(Clone, Copy, Debug, Eq, Hash, PartialEq)]
pub enum Kind {
    Crag,
    Ledge,
    Talus,
}

/// Bottom pivot. Long axis along X (±1 m), Y up, front towards -Z in survey
/// space. Both levels use the same frame. Scale by the desired half-width.
pub struct Outcrop {
    pub kind: Kind,
    pub near: Paint,
    pub far: Paint,
    pub height: f32,
    pub half_depth: f32,
    /// Maximum horizontal reach over both levels, including the buried foot.
    pub radius: f32,
    /// Recommended distance below flat ground. Check downhill support separately.
    pub bury: f32,
}

fn take<const N: usize>(input: &mut &[u8]) -> Result<[u8; N], &'static str> {
    let (bytes, rest) = input.split_first_chunk().ok_or("truncated mesh bank")?;
    *input = rest;
    Ok(*bytes)
}

fn mesh(input: &mut &[u8], budget: usize) -> Result<Paint, &'static str> {
    let vertices = u16::from_le_bytes(take(input)?) as usize;
    let triangles = u16::from_le_bytes(take(input)?) as usize;
    if !(4..=budget).contains(&triangles)
        || !(4..=triangles * 3).contains(&vertices)
        || input.len() < VERTEX_BYTES * vertices + 6 * triangles
    {
        return Err("invalid mesh size");
    }
    let mut paint = Paint::default();
    paint.surface(1); // bedrock
    paint.points.reserve_exact(vertices);
    paint.normals.reserve_exact(vertices);
    paint.colors.reserve_exact(vertices);
    paint.detail.reserve_exact(vertices);
    for _ in 0..vertices {
        let x = i16::from_le_bytes(take(input)?) as f32 * UNIT;
        let y = u16::from_le_bytes(take(input)?) as f32 * UNIT;
        let z = i16::from_le_bytes(take(input)?) as f32 * UNIT;
        let [a, b, c, r, g, blue, contact, damp] = take(input)?;
        let normal = v(a as i8 as f32, b as i8 as f32, c as i8 as f32);
        let length = normal.length();
        if x.abs() > 1. || z.abs() > 1. || !(125. ..129.).contains(&length) {
            return Err("invalid position or normal");
        }
        paint.exposure(contact as f32 / 255., damp as f32 / 255., 0.);
        paint.point(
            v(x, y, z),
            normal / length,
            u32::from_be_bytes([0, r, g, blue]),
        );
    }
    // The importer keeps glTF's winding. Paint::point reflects survey Z back
    // into glTF/Bevy space, so the indexed triangles already face outwards.
    paint.indices.reserve_exact(3 * triangles);
    for _ in 0..3 * triangles {
        let index = u16::from_le_bytes(take(input)?) as usize;
        if index >= vertices {
            return Err("index outside mesh");
        }
        paint.indices.push(index as u32);
    }
    Ok(paint)
}

pub fn decode(mut input: &[u8]) -> Result<Vec<Outcrop>, &'static str> {
    let [count] = take(&mut input)?;
    if !(3..=8).contains(&count) {
        return Err("invalid outcrop count");
    }
    let mut bank = Vec::with_capacity(count as usize);
    for _ in 0..count {
        let kind = match take(&mut input)? {
            [0] => Kind::Crag,
            [1] => Kind::Ledge,
            [2] => Kind::Talus,
            _ => return Err("unknown outcrop kind"),
        };
        let bury = u16::from_le_bytes(take(&mut input)?) as f32 * UNIT;
        let near = mesh(&mut input, BUDGET[0])?;
        let far = mesh(&mut input, BUDGET[1])?;
        let (mut height, mut half_depth, mut reach) = (0_f32, 0_f32, 0_f32);
        for &[x, y, z] in near.points.iter().chain(&far.points) {
            height = height.max(y);
            half_depth = half_depth.max(z.abs());
            reach = reach.max(x * x + z * z);
        }
        if bury <= 0. || bury >= height || half_depth <= 0. {
            return Err("invalid outcrop footprint");
        }
        bank.push(Outcrop {
            kind,
            near,
            far,
            height,
            half_depth,
            radius: reach.sqrt().next_up(),
            bury,
        });
    }
    if !input.is_empty() {
        return Err("unexpected trailing bytes");
    }
    Ok(bank)
}
