//! Compiled weighing towers. A shared mesh range may support more than
//! one part, but each moving line retains its own pivot and travel.
use crate::{Paint, Vec3, v};
use serde::{Deserialize, Serialize};
use wire::{
    valley::{
        Portal,
        lock::{HEIGHT, LIFT, PRELOAD_KG, RATE, Site},
    },
    worlds,
};

pub const MAGIC: &[u8; 8] = b"MILLW101";
pub const LIMIT: usize = 12_000_000;
pub const PARTS: usize = 16;

pub const R: f32 = 0.65;
pub const HEAD: f32 = HEIGHT + LIFT + 1.22;
pub const SHOE: f32 = HEIGHT - 0.12;
pub const HOOK: f32 = HEAD - 0.66;
pub const TOOTH: f32 = 0.155;
pub const DOG_ARM: f32 = 0.54;
pub const DIAL: f32 = 0.82;

#[derive(Clone, Copy, Debug, Serialize, Deserialize, PartialEq)]
pub struct Tower {
    pub spur: bool,
    pub side: f32,
    pub depth: f32,
}

impl Tower {
    pub fn portal(self, s: Site) -> Portal {
        if self.spur { s.shortcut } else { s.gate }
    }
    pub fn wheel(self, p: Portal) -> Vec3 {
        v(self.side * p.half_width, HEAD, -self.depth - 0.35)
    }
    pub fn dog(self, p: Portal) -> Vec3 {
        let pin = if self.spur {
            HEIGHT + TOOTH * 0.5
        } else {
            LIFT - TOOTH * 0.5
        };
        v(-self.side * (p.half_width + 0.13), pin, -self.depth - 0.17)
    }
    pub fn gauge(self, s: Site) -> Vec3 {
        // Hang the dial just clear of the winch riser, where someone
        // standing on the scale can see the needle and grille together.
        let x = s.gate.half_width + R + 0.51 + DIAL + 0.12;
        v(x * self.side, 1.74, -self.depth - 0.35)
    }
}

#[derive(Clone, Copy, Debug, Serialize, Deserialize, PartialEq)]
pub enum Piece {
    Frame,
    Shutter,
    Wheel,
    Weight,
    Rope(bool),
    Pawl,
    Sled,
    Gauge,
}

pub fn deflection(kg: f32) -> f32 {
    // Leave a little overtravel above the tooth. The same calibration
    // places the cheeks of the indicator and drives its moving arm.
    1.22 - 2.44 * (kg / (PRELOAD_KG + RATE * LIFT + 24.)).clamp(0., 1.)
}

#[derive(Clone, Copy, Debug, Serialize, Deserialize)]
pub struct Mount {
    pub tower: Tower,
    pub piece: Piece,
    pub start: u32,
    pub end: u32,
}

#[derive(Debug, Serialize, Deserialize)]
pub struct Page {
    pub seed: u64,
    pub mounts: [Mount; PARTS],
}

pub fn directory() -> usize {
    4 * (worlds::installed().len() + 1)
}

pub fn read(data: &[u8], seed: u64) -> Result<Vec<(Paint, Tower, Piece)>, &'static str> {
    use bincode::Options;
    let at = |i: usize| {
        let buf = data.get(4 * i..4 * i + 4).ok_or("short winch directory")?;
        Ok::<_, &'static str>(u32::from_le_bytes(buf.try_into().unwrap()) as usize)
    };
    let n = worlds::installed().len();
    let end = at(n)?;
    let i = worlds::slot(seed);
    let (a, b) = (at(i)?, at(i + 1)?);
    if a < directory() || b > end || end > data.len() || a >= b || b - a > 1024 {
        return Err("invalid winch page");
    }
    let page: Page = bincode::deserialize(&data[a..b]).map_err(|_| "invalid winch mount")?;
    if page.seed != seed {
        return Err("wrong winch page");
    }
    let mut parts = Vec::with_capacity(PARTS);
    for m in page.mounts {
        let block = data[end..]
            .get(m.start as usize..m.end as usize)
            .ok_or("invalid winch mesh span")?;
        let (mut mesh, detail): (Paint, Vec<[f32; 2]>) = bincode::DefaultOptions::new()
            .with_fixint_encoding()
            .with_limit(2_000_000)
            .deserialize(block)
            .map_err(|_| "invalid winch mesh")?;
        if mesh.points.is_empty()
            || mesh.points.len() != mesh.normals.len()
            || mesh.points.len() != mesh.colors.len()
            || (!detail.is_empty() && detail.len() != mesh.points.len())
            || !mesh.indices.len().is_multiple_of(3)
            || !m.tower.depth.is_finite()
        {
            return Err("incomplete winch mesh");
        }
        mesh.detail = detail;
        parts.push((mesh, m.tower, m.piece));
    }
    Ok(parts)
}
