//! A vault spans two measured walls. All lengths are survey metres.
//! Positive local X runs from the west (or south) support to the other.
use crate::Paint;
use bincode::Options;
use serde::{Deserialize, Serialize};
use wire::{P, p, valley};

pub const FORMS: usize = 9;
pub const HIGH: usize = 860;
pub const LOW: usize = 116;
pub const CLEAR: f32 = 3.05;
pub const SEAT: f32 = 0.072;
pub const FLARE: f32 = 1.27;

#[derive(Clone, Copy, Debug, PartialEq, Serialize, Deserialize)]
pub struct Rib {
    pub bay: u16,
    pub support: [u16; 2],
    pub model: u8,
    pub north: bool,
    pub center: P,
    /// Half span (including the springers seated in stone).
    pub radius: f32,
    /// Lowest bearing of the arch and the rise of its intrados.
    pub spring: f32,
    pub lift: f32,
    /// Half depth across the rib.
    pub depth: f32,
}

impl Rib {
    pub fn across(&self) -> P {
        if self.north { p(0., 1.) } else { p(1., 0.) }
    }
    pub fn along(&self) -> P {
        let u = self.across();
        p(-u.z, u.x)
    }
    pub fn soffit(&self, q: P) -> f32 {
        let t = (q - self.center).dot(self.across()) / self.radius;
        self.spring + self.lift * (1. - t * t).max(0.)
    }
    pub fn reflection(&self, q: P) -> Option<(f32, f32)> {
        let delta = q - self.center;
        if delta.dot(self.across()).abs() > self.radius - SEAT {
            return None;
        }
        let axial = delta.dot(self.along()).abs();
        // Soft transition at the lip of the barrel vault. Angle to the
        // underside and the depth of the masonry govern reflecting area.
        let clip = ((self.depth * 0.86 + 1.1 - axial) / 1.45).clamp(0., 1.);
        if clip == 0. {
            return None;
        }
        Some((
            self.soffit(q),
            clip * clip * (3. - 2. * clip) * (self.depth / 1.1).min(1.),
        ))
    }
    pub fn scale(&self) -> [f32; 3] {
        [self.radius, self.lift, self.depth]
    }
    pub fn valid(&self, seed: u64) -> bool {
        let walls = valley::walls(seed);
        let q = self.center;
        if self.model as usize >= FORMS
            || valley::grid::index(q) != Some(self.bay as usize)
            || !(2.6..=3.55).contains(&self.radius)
            || !(1.26..=3.1).contains(&self.lift)
            || !(0.55..=1.52).contains(&self.depth)
            || !self.spring.is_finite()
        {
            return false;
        }
        self.support.into_iter().zip([-1., 1.]).all(|(i, s)| {
            let end = q + self.across() * (s * self.radius);
            walls.get(i as usize).is_some_and(|w| {
                w.top >= self.spring + self.lift * 0.37
                    && [-1., 1.]
                        .into_iter()
                        .all(|k| w.contains(end + self.along() * (k * self.depth * FLARE), 0.))
            })
        })
    }
}

pub type Packed = (Paint, Vec<[f32; 2]>);
pub fn forms(data: &[u8]) -> Result<Vec<[Paint; 2]>, &'static str> {
    let end = u32::from_le_bytes(
        data.get(..4)
            .ok_or("missing arch directory")?
            .try_into()
            .unwrap(),
    ) as usize;
    let bytes = data
        .get(super::table()..end)
        .ok_or("short arch inventory")?;
    let forms: Vec<[Packed; 2]> = bincode::DefaultOptions::new()
        .with_fixint_encoding()
        .with_limit(super::LIMIT as u64)
        .deserialize(bytes)
        .map_err(|_| "invalid arch inventory")?;
    if forms.len() != FORMS
        || forms.iter().any(|pair| {
            pair.iter()
                .zip([HIGH, LOW])
                .any(|((mesh, detail), budget)| {
                    let n = mesh.len();
                    n == 0
                        || n != mesh.colors.len()
                        || n != mesh.normals.len()
                        || n != detail.len()
                        || mesh.indices.is_empty()
                        || !mesh.indices.len().is_multiple_of(3)
                        || mesh.indices.len() > budget * 3
                        || mesh.indices.iter().any(|&i| i as usize >= n)
                        || mesh.points.iter().any(|&[x, y, z]| {
                            !(-1.001..=1.001).contains(&x)
                                || !(-0.22..=1.5).contains(&y)
                                || !(-FLARE..=FLARE).contains(&z)
                        })
                        || mesh.normals.iter().any(|&n| {
                            !(0.95..=1.05).contains(&glam::Vec3::from(n).length_squared())
                        })
                        || mesh.colors.iter().flatten().any(|v| !v.is_finite())
                        || detail.iter().flatten().any(|v| !v.is_finite())
                })
        })
    {
        return Err("invalid vault dimensions");
    }
    Ok(forms
        .into_iter()
        .map(|pair| {
            pair.map(|(mut p, detail)| {
                p.detail = detail;
                p
            })
        })
        .collect())
}
