//! The renderer, footing, placement and collision sample this same half-metre
//! triangulation. North is positive z, with the quay below the mill.
use super::{Block, COUNTRY, P, height, p, region};

pub const SOUTH: f32 = -78.;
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
pub fn lane(z: f32) -> f32 {
    -4. * (1. - smooth((z + 69.) / 14.))
        + 1.48 * smooth((z + 68.) / 6.) * (1. - smooth((z + 62.) / 5.))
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
fn slope(x: f32, z: f32) -> f32 {
    let grade = 1.78 * smooth((-z - 42.) / 11.) + 3.66 * smooth((-z - 55.) / 15.);
    let bank = smooth((x.abs() - 4.) / 10.) * smooth((-z - 42.) / 12.);
    let rise = bank * (1.84 + 1.62 * (z * 0.24 + x * 0.18).cos());
    let brook = smooth((z + 42.) / 1.5) * (1. - smooth((z + 38.5) / 0.5));
    let bridge = if x.abs() <= 1.5 {
        0.14
    } else if x > -4. {
        -0.55
    } else {
        0.
    };
    // Terraced houses climb from a shingle shore. Keep a dry shelf for the
    // light station and a walkable line from the shallows on either side.
    let shore = smooth((-z - 72.8) / 10.);
    let headland = smooth((x - 3.) / 2.) * smooth((14. - x) / 4.);
    let cap = headland * smooth((-z - 68.) / 4.);
    // A stepped stack of tilted beds, undercut on the seaward face. Keep
    // the cottage foundations and the path around the light on the shelf.
    let key = z + 0.38 * x;
    let shelf = x.abs() - 13.3 + 1.77 * (z * 0.34).sin() + 0.69 * (key * 0.91).sin();
    let bluff = 0.23 * smooth(shelf / 4.) + 0.44 * smooth((shelf - 3.2) / 1.8)
        + 0.23 * smooth((shelf - 6.2) / 1.65) + 0.10 * smooth((shelf - 8.8) / 3.);
    let rock = 17.5 + 3.65 * (z * 0.23 + x * 0.08).cos()
        + 1.35 * (x * 1.1 + z * 0.6).sin() + 2.4 * (key * 0.47).sin();
    -grade + rise * (1. - cap) + bridge * brook - shore * 3.8 * (1. - cap)
        + cap * 1.4
        + bluff * rock * smooth((-z - 37.) / 16.)
}
/// Samples are shared by the Rapier height field and both painted mesh grids.
pub(crate) fn raw(x: f32, z: f32) -> f32 {
    if z >= NORTH {
        height(z)
    } else if z >= region::WALL_START {
        hill(x, z)
    } else if z + COUNTRY >= -38. {
        0.
    } else {
        slope(x, z + COUNTRY)
    }
}
pub fn survey(x: f32, z: f32) -> f32 {
    // The fine border follows the same straight edges as its larger neighbour.
    if x.abs() == BANK || region::SITES.iter().any(|&(lo, hi)| z == lo || z == hi) {
        return interpolate(x, z, region::STEP, raw);
    }
    raw(x, z)
}
pub(crate) fn interpolate(x: f32, z: f32, grid: f32, f: impl Fn(f32, f32) -> f32) -> f32 {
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
pub fn ground(x: f32, z: f32) -> f32 {
    if z >= NORTH {
        return height(z);
    }
    interpolate(x, z, SPACING, survey)
}
pub fn town_height(x: f32, z: f32) -> f32 {
    ground(x, z - COUNTRY)
}
pub fn meadow_height(x: f32, z: f32) -> f32 {
    ground(x.clamp(-BANK, BANK), z.clamp(-38., NORTH))
}

/// A door has a fixed address and a level sill set against the local slope.
/// Bounds are used directly by physics and the native cottage builder.
pub fn homes() -> [Block; 10] {
    [
        (-8.3, -69., 2.83, 3.05, 3.66),
        (2.8, -65., 2.74, 2.32, 4.33),
        (-6.9, -60.3, 2., 2.55, 3.),
        (7.3, -57.3, 2.17, 2.62, 3.44),
        (-9.7, -53.2, 2.6, 2.88, 4.61),
        (7.52, -50.1, 2.58, 2.39, 3.52),
        (-4.95, -45., 2.05, 3., 3.3),
        (5.35, -43.8, 2., 2.1, 3.05),
        (-6.25, -32.5, 2.65, 3.5, 5.2),
        (7.4, -34.3, 1.87, 2.53, 3.4),
    ]
    .map(|(x, z, dx, dz, h)| Block {
        center: p(x, z - COUNTRY),
        half: p(dx, dz),
        top: town_height(x, z) + h,
    })
}
pub const WELL: P = p(2.5, -54. - COUNTRY);
pub const MARKET: P = p(-3.8, -54. - COUNTRY);

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn the_rise_hides_the_entrance_from_the_hollow() {
        assert!(ground(0., -13.) - ground(0., -28.) > 3.);
        assert!(town_height(0., -39.5) - town_height(-4., -69.) > 5.);
        assert!(town_height(0., -39.5) > town_height(2., -39.5) + 0.5);
        for i in 0..172 {
            let z = SOUTH + SPACING * i as f32;
            if z < -72. {
                continue;
            }
            let x = if z < -38. { lane(z) } else { path_x(z) };
            let z = if z < -38. { z - COUNTRY } else { z };
            assert!(
                (ground(x, z) - ground(x, z + SPACING)).abs() < 0.26,
                "excessive grade at {z}"
            );
        }
    }
}
