//! The renderer, footing, placement and collision sample this same half-metre
//! triangulation. North is positive z, with the quay below the mill.
use super::{height, region};

#[doc(hidden)]
pub mod format;
pub mod town;
pub use town::{door, plots, wear};

/// Fixed roles. Other household addresses are in settlement order.
pub const MILL: usize = 0;
pub const INN: usize = 1;

pub const NORTH: f32 = 8.;
pub const BANK: f32 = 28.;
pub const SPACING: f32 = 0.5;

fn smooth(t: f32) -> f32 {
    let t = t.clamp(0., 1.);
    t * t * (3. - 2. * t)
}
pub fn path_x(z: f32) -> f32 {
    (((z + 38.) / 46.) * std::f32::consts::TAU).sin() * (0.65 + 0.39 * (z * 0.26).sin())
}
fn hill(x: f32, z: f32) -> f32 {
    let inward = smooth((BANK - x.abs()) / 4.) * smooth((z + 38.) / 6.) * smooth((8. - z) / 6.);
    let flank = smooth((x.abs() - 3.) / 14.);
    let crest = z + 13. + 2.25 * (x * 0.29).sin() + 0.7 * (x * 0.59).cos();
    let knoll = 3.18 * smooth((crest + 15.) / 15.) * (1. - smooth(crest / 18.));
    let hollow = -0.68 * smooth((z + 35.) / 7.) * (1. - smooth((z + 28.) / 8.));
    let shelves =
        flank * (1.08 + 0.78 * (0.27 * x + 0.19 * z).sin() + 0.64 * (z * 0.3 - x * 0.18).cos());
    let shoulder = (x - path_x(z)).abs();
    let worn = smooth(shoulder / 1.23);
    inward
        * (knoll
            + hollow
            + shelves
            + 0.09 * (x * 0.71 + z * 0.5).sin()
            + worn * (0.14 + 0.063 * (x * 1.29 - z * 0.94).sin()))
}
pub(crate) fn raw(seed: u64, x: f32, z: f32) -> f32 {
    if z >= NORTH {
        height(seed, z)
    } else if z >= region::WALL_START {
        crate::works_bed(seed) + hill(x, z)
    } else {
        0.
    }
}

#[doc(hidden)]
pub fn source_survey(seed: u64, x: f32, z: f32) -> f32 {
    // The fine border follows the same straight edges as its larger neighbour.
    if x.abs() == BANK || z == region::WALL_START || z == NORTH {
        return interpolate(x, z, region::STEP, |u, v| raw(seed, u, v));
    }
    raw(seed, x, z)
}
pub fn interpolate(x: f32, z: f32, grid: f32, f: impl Fn(f32, f32) -> f32) -> f32 {
    let a = (x / grid).floor() * grid;
    let b = (z / grid).floor() * grid;
    let u = (x - a) / grid;
    let v = (z - b) / grid;
    let h = f(a, b);
    if u == 0. && v == 0. {
        return h;
    }
    let far = f(a + grid, b + grid);
    if u > v {
        h * (1. - u) + (u - v) * f(a + grid, b) + v * far
    } else {
        h * (1. - v) + (v - u) * f(a, b + grid) + u * far
    }
}
pub fn ground(seed: u64, x: f32, z: f32) -> f32 {
    if z >= NORTH {
        return height(seed, z);
    }
    interpolate(x, z, SPACING, |u, v| source_survey(seed, u, v))
}
pub fn meadow_height(seed: u64, x: f32, z: f32) -> f32 {
    ground(seed, x.clamp(-BANK, BANK), z.clamp(-38., NORTH))
}
