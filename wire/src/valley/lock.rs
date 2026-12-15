//! The pressure pan and its captive ballast are parts of the same
//! counterweighted gate. All dimensions are in metres in survey axes.
use super::Portal;
use crate::{Actor, P, p};
use serde::{Deserialize, Serialize};

pub const PAN: f32 = 1.70;
pub const LIFT: f32 = 4.;
pub const ROLL: f32 = 0.56;
pub const MASS: f32 = 42.;
/// Resistance at rest (kg equivalent), and additional kg per metre of travel.
pub const PRELOAD_KG: f32 = 60.;
pub const RATE: f32 = 12.;
pub const STOP: f32 = 0.55;
pub const RUN: f32 = 6.;

#[derive(Clone, Copy, Debug)]
pub struct Site {
    pub gate: Portal,
    pub shortcut: Portal,
    pub plate: P,
    pub ballast: P,
}

impl Site {
    pub fn new(q: P, base: f32, side: f32) -> Self {
        let plate = q + p(side * 6., -5.);
        Self {
            gate: Portal {
                center: q,
                half_width: 2.,
                outward: p(0., 1.),
                base,
            },
            shortcut: Portal {
                center: q,
                half_width: 2.,
                outward: p(0., 1.),
                base,
            },
            plate,
            ballast: plate - p(0., RUN),
        }
    }
}

pub fn site(seed: u64) -> Site {
    super::page(seed).lock
}

#[derive(Clone, Copy, Debug, Default, Serialize, Deserialize)]
pub struct State {
    pub lift: f32,
    pub shortcut_lift: f32,
    pub load: f32,
    pub caught: bool,
    pub ballast: Actor,
}
/// Actual moving dimensions in metres, shared by the rigid bodies, renderer and acoustics.
pub const DEPTH: f32 = 0.38;
pub const HEIGHT: f32 = LIFT + 0.4;
pub const PAN_TOP: f32 = 0.012;

pub fn blocked(seed: u64, a: P, b: P, state: &State, height: f32) -> bool {
    if a.z.max(b.z) < super::grid::SOUTH {
        return false;
    }
    let s = site(seed);
    [(s.gate, state.lift), (s.shortcut, state.shortcut_lift)]
        .into_iter()
        .any(|(door, lift)| {
            let mut half = p(door.half_width, DEPTH * 0.5);
            if door.outward.x != 0. {
                half = p(half.z, half.x);
            }
            lift < height && super::hits((a + b) * 0.5, (a - b) * 0.5, door.center, half)
        })
}
