//! The same immutable outcrop can serialize a 58 KiB BVH at each placement.
//! Replace exact, ordered mesh byte runs by the bank's model + scale codes.
//! Expand *before* Rapier deserializes. Calling set_shape after restoration
//! marks contacts dirty and changes the next solver impulse.
use super::{FORMS, ROCK, SCALE_CODES, prepare, restored};
use crate::World;
use std::{borrow::Cow, sync::OnceLock};

const MAGIC: &[u8; 8] = b"LROCK001";
const UNPACK_LIMIT: usize = 32 << 20;

fn encoded(id: usize) -> Option<&'static [u8]> {
    static MESHES: [OnceLock<Vec<u8>>; FORMS * SCALE_CODES] =
        [const { OnceLock::new() }; FORMS * SCALE_CODES];
    let model = id / SCALE_CODES;
    let code = id % SCALE_CODES;
    if !(ROCK as usize..FORMS).contains(&model) || !(1..=192).contains(&code) {
        return None;
    }
    Some(MESHES[id].get_or_init(|| {
        // A subsequent survey may no longer place a previous scale. An
        // archived form must still load before the migration can run.
        let mesh = prepare()[id]
            .clone()
            .unwrap_or_else(|| super::shape(model as u8, code as f32 / 16.));
        bincode::serialize(&mesh).expect("compiled rock mesh")
    }))
}

impl World {
    /// Leave legacy, empty and unrecognized streams byte-for-byte intact.
    pub fn pack_terrain(&self, bytes: Vec<u8>) -> Vec<u8> {
        let mut rest = bytes.as_slice();
        let mut out = Vec::new();
        for (_, c) in self.shapes.iter() {
            if !restored(c.user_data) || c.shape().as_trimesh().is_none() {
                continue;
            }
            let id = (c.user_data >> 64) as u16;
            let Some(mesh) = encoded(id as usize) else {
                return bytes;
            };
            // Bincode visits the arena in handle order. Match the complete
            // run including its discriminant, never a partial shape.
            let Some(n) = rest.windows(8).enumerate().find_map(|(n, head)| {
                (head == &mesh[..8] && rest[n..].starts_with(mesh)).then_some(n)
            }) else {
                return bytes;
            };
            if out.is_empty() {
                out.extend_from_slice(MAGIC);
            }
            out.extend_from_slice(&id.to_le_bytes());
            out.extend_from_slice(&(n as u32).to_le_bytes());
            out.extend_from_slice(&rest[..n]);
            rest = &rest[n + mesh.len()..];
        }
        if out.is_empty() {
            return bytes;
        }
        out.extend_from_slice(&0_u16.to_le_bytes());
        out.extend_from_slice(rest);
        out
    }

    pub fn unpack_terrain(bytes: &[u8]) -> wire::Result<Cow<'_, [u8]>> {
        let Some(mut rest) = bytes.strip_prefix(MAGIC) else {
            return Ok(Cow::Borrowed(bytes));
        };
        let short = "incomplete terrain checkpoint";
        let mut out = Vec::new();
        loop {
            let (word, tail) = rest.split_first_chunk::<2>().ok_or(short)?;
            let id = u16::from_le_bytes(*word);
            if id == 0 {
                if out.len() + tail.len() > UNPACK_LIMIT {
                    return Err("terrain checkpoint exceeds expansion budget".into());
                }
                out.extend_from_slice(tail);
                return Ok(Cow::Owned(out));
            }
            let mesh = encoded(id as usize).ok_or("unknown checkpoint collision form")?;
            let (word, tail) = tail.split_first_chunk::<4>().ok_or(short)?;
            let n = u32::from_le_bytes(*word) as usize;
            let (literal, tail) = tail.split_at_checked(n).ok_or(short)?;
            if out.len() + n + mesh.len() > UNPACK_LIMIT {
                return Err("terrain checkpoint exceeds expansion budget".into());
            }
            out.extend_from_slice(literal);
            out.extend_from_slice(mesh);
            rest = tail;
        }
    }
}
