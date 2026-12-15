//! Clearances are measured on the ranked, eroded stone seams at bake time.
//! A leaf's end can only move in the direction of the fall. The same
//! coordinates locate the hinges, the physical leaves and their artwork.
use crate::{P, p};

pub const COUNT: usize = 3;
pub const HALF: f32 = 1.6;
pub const THICK: f32 = 0.16;
pub const HEIGHT: f32 = 2.6;
pub const CLEAR: f32 = THICK * 0.5 + 0.02;
pub const SPAN: f32 = HALF - 1.5 * CLEAR;
pub const JAMB: f32 = 0.95;
pub type Angles = [[f32; 2]; COUNT];

#[derive(Clone, Copy, Debug)]
pub struct Wicket {
    pub center: P,
    /// Unit vector from the uphill bay to the lower bay in survey axes.
    pub outward: P,
    /// Lowest point on the leaf in world metres.
    pub base: f32,
}

impl Wicket {
    fn across(self, index: usize) -> P {
        let n = self.outward;
        p(n.z, -n.x) * if index == 0 { -1. } else { 1. }
    }
    pub fn hinge(self, index: usize) -> P {
        self.center + self.across(index) * (HALF - CLEAR)
    }
    pub fn tip(self, index: usize, radians: f32) -> P {
        let (sin, cos) = radians.sin_cos();
        self.hinge(index) + (self.outward * sin - self.across(index) * cos) * SPAN
    }
}

pub fn sites(seed: u64) -> &'static [Wicket; COUNT] {
    &super::page(seed).wickets
}

/// Segment against the current oriented rectangular leaves. A shared test
/// keeps pickup, gestures, perception and acoustic occlusion in agreement.
pub fn blocked(seed: u64, from: P, to: P, poses: Angles) -> bool {
    if from.z.max(to.z) < super::grid::SOUTH - HALF || from.z.min(to.z) > super::grid::NORTH + HALF
    {
        return false;
    }
    let line = (from + to) * 0.5;
    let delta = (to - from) * 0.5;
    sites(seed).iter().zip(poses).any(|(w, openings)| {
        let d = line - w.center;
        if d.x.abs() > delta.x.abs() + HALF || d.z.abs() > delta.z.abs() + HALF {
            return false;
        }
        openings.into_iter().enumerate().any(|(i, angle)| {
            let pin = w.hinge(i);
            let tip = w.tip(i, angle);
            let edge = (tip - pin).unit();
            let local = |q: P| p(q.dot(edge), q.dot(p(-edge.z, edge.x)));
            super::hits(
                local(line - (pin + tip) * 0.5),
                local(delta),
                P::default(),
                // Include the clearance seam. A hand or loaded grip
                // cannot pass through the slit between the leaves.
                p((HALF - 0.4 * CLEAR) * 0.5, THICK * 0.5),
            )
        })
    })
}

#[test]
fn a_nearby_hand_cannot_reach_through_a_shut_leaf() {
    for &seed in crate::worlds::installed() {
        for w in sites(seed) {
            let mid = w.hinge(0) * 0.5 + w.hinge(1) * 0.5;
            let hinge = w.hinge(0);
            let at = (mid + hinge) * 0.5;
            let a = at - w.outward * 0.75;
            let b = at + w.outward * 0.75;
            assert!(blocked(seed, a, b, [[0.; 2]; COUNT]));
            assert!(!blocked(
                seed,
                a,
                b,
                [[std::f32::consts::FRAC_PI_2; 2]; COUNT]
            ));
        }
    }
}
