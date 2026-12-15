//! The resident skin format. All positions and bind pivots are in metres,
//! relative to the ground under the pelvis. +Y up, -Z forward in Bevy.
use serde::{Deserialize, Serialize};

pub const FORMAT: &[u8; 8] = b"MILLp002";
pub const LIMIT: usize = 8_000_000;
pub const FAMILIES: usize = 12;
pub const MAX_TRIANGLES: usize = 12_000;
pub const MAX_VERTICES: usize = 8_000;

/// The low edge of the woven load in metres, measured from its pivot.
/// X and Z are half-extents. The knee is the trouser's widest forward arc.
pub const BASKET_BASE: [f32; 3] = [0.153, -0.124, 0.087];
pub const KNEE_RADIUS: f32 = 0.082;

/// Keep the palette compact. Both edges of a moving seam share one transform.
/// Paired joints use anatomical left first, at negative X in bind space.
#[repr(usize)]
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Joint {
    Hip,
    Chest,
    Head,
    BrowL,
    BrowR,
    Blink,
    IrisL,
    IrisR,
    Mouth,
    Scarf,
    Tip,
    Load,
    Goods,
    ThighL,
    ThighR,
    ShinL,
    ShinR,
    BootL,
    BootR,
    ArmL,
    ArmR,
    SleeveL,
    SleeveR,
    HandL,
    HandR,
    FingersL,
}

pub const JOINTS: usize = Joint::FingersL as usize + 1;
pub const LEGS: [[Joint; 3]; 2] = [
    [Joint::ThighL, Joint::ShinL, Joint::BootL],
    [Joint::ThighR, Joint::ShinR, Joint::BootR],
];
pub const ARMS: [[Joint; 3]; 2] = [
    [Joint::ArmL, Joint::SleeveL, Joint::HandL],
    [Joint::ArmR, Joint::SleeveR, Joint::HandR],
];

/// Standard GPU skin streams, baked as a unit. Inverse bind transforms
/// are translations because all joints align with the axes at rest.
#[derive(Serialize, Deserialize)]
pub struct Skin {
    pub mesh: super::Paint,
    pub joints: Vec<[u16; 4]>,
    pub weights: Vec<[f32; 4]>,
    pub bind: [[f32; 3]; JOINTS],
    pub scale: f32,
    pub mass_kg: f32,
    pub handles: [[f32; 3]; 2],
}

impl Skin {
    pub fn valid(&self) -> bool {
        let n = self.mesh.len();
        let indices = &self.mesh.indices;
        let bounded = |f: &f32| f.abs() <= 2.35;
        (100..=MAX_VERTICES).contains(&n)
            && (300..=MAX_TRIANGLES * 3).contains(&indices.len())
            && indices.len().is_multiple_of(3)
            && indices.iter().all(|&i| (i as usize) < n)
            && [
                self.joints.len(),
                self.weights.len(),
                self.mesh.normals.len(),
                self.mesh.colors.len(),
            ] == [n; 4]
            && (0.8..=1.18).contains(&self.scale)
            && (40.0..=130.0).contains(&self.mass_kg)
            && self
                .bind
                .iter()
                .chain(&self.handles)
                .chain(&self.mesh.points)
                .flatten()
                .all(bounded)
            && self
                .mesh
                .normals
                .iter()
                .all(|&v| (super::Vec3::from(v).length_squared() - 1.).abs() < 0.002)
            && self
                .mesh
                .colors
                .iter()
                .all(|rgba| rgba[3] == 1. && rgba.iter().all(|x| (0.0..=1.0).contains(x)))
            && self.joints.iter().flatten().all(|&i| (i as usize) < JOINTS)
            && self.weights.iter().all(|w| {
                w.iter().all(|x| (0.0..=1.0).contains(x))
                    && (w.iter().sum::<f32>() - 1.).abs() < 0.0001
            })
    }
}
