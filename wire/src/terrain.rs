//! The renderer, footing, placement and collision sample this same half-metre
//! triangulation. North is positive z, with the quay below the mill.
use super::{Block, COUNTRY, P, harbor, height, p, region, stream};

#[doc(hidden)]
pub mod format;
mod town;
pub use town::{door, plots, wear};

/// Fixed roles. Other household addresses are in settlement order.
pub const MILL: usize = 0;
pub const INN: usize = 1;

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
/// Town-local z in metres. The cartway leaves the quay, rounds the
/// well court and the foot of the west bench, then straightens on the bridge.
pub fn lane(z: f32) -> f32 {
    let quay = harbor::PIER.center.x * (1. - smooth((z + 69.) / 14.));
    let bend = smooth((z + 68.) / 6.) * (1. - smooth((z + 62.) / 6.));
    let bench = smooth((z + 52.) / 5.) * (1. - smooth((z + 47.) / 5.5));
    quay + 0.76 * bend - 0.78 * bench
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
// Fixed survey control. The exterior compiler needs the unbaked rim as input.
fn joint(x: f32, z: f32) -> f32 {
    let a = x.floor() as i32;
    let b = z.floor() as i32;
    let t = smooth(x - a as f32);
    let row = |j: i32| {
        let value = |i: i32| {
            let key = ((i as u32 as u64) << 32) | j as u32 as u64;
            (stream(0x636f_7665, key) >> 40) as f32 / 8_388_608. - 1.
        };
        value(a) * (1. - t) + value(a + 1) * t
    };
    let v = smooth(z - b as f32);
    row(b) * (1. - v) + row(b + 1) * v
}

fn cove(x: f32, z: f32) -> f32 {
    let pier = harbor::PIER;
    let landing = pier.center.z + pier.half.z + COUNTRY;
    let light = harbor::BEACON.x;
    let strike = joint((x + 0.28 * z) / 7.5, z / 6.5);
    let fracture = joint((x - 0.41 * z) / 2.3, (z + 0.2 * x) / 3.1);
    // Shingle runs out to the west. The rock tongue under the lamp
    // projects into the sea, sloping back to the pier over a broad neck.
    let west = smooth((pier.center.x - pier.half.x - x) / 11.);
    let neck =
        smooth((x - pier.center.x - pier.half.x) / (light - 2.6 - pier.center.x - pier.half.x));
    let tide = landing + west * (0.7 + 1.55 * strike + 0.33 * fracture);
    let beach = smooth((tide - z) / (6.7 + 1.6 * west));
    let apron = neck * smooth((-z - 62.) / 10.);
    let shelf = 1.53 * apron - 3.8 * beach * (1. - neck);

    // Bedrock strikes inland at an angle. Erosion opens a re-entrant on
    // the eastern face. The low west spit ends before the lamp headland.
    let along = z + 68.;
    let toe = x - 17.6 - 0.19 * along - 0.003 * along * along + 1.95 * strike + 0.52 * fracture;
    let east = (11.7 * smooth(toe / 8.3) + 3.3 * smooth((toe - 3.5) / 1.9))
        * smooth((-z - 40.) / 23.)
        * (1. + 0.16 * strike + 0.055 * fracture);
    let fan = -x - 17.8 + 0.26 * (z + 67.) + 1.75 * strike;
    let spit = smooth((z + 79. + 0.9 * fracture) / 10.) * smooth((-z - 37.) / 21.);
    let west_bank = (3.10 + 0.54 * strike + 0.17 * fracture) * spit * smooth(fan / 12.);

    // Two alluvial benches between the mooring, market and mill. Off the
    // central run of gravel the ground tilts and drains towards the court.
    let side = smooth((x - 2.6) / 11.) + smooth((-x - 5.7) / 10.);
    let reach = z + 1.55 * side * strike;
    let climb = 3.58 * smooth((reach + 69.5) / 14.7) + 1.86 * smooth((reach + 52.1) / 10.6);
    let rise = side
        * (1.1 + 0.55 * strike + 0.12 * fracture)
        * smooth((z + 73.) / 11.)
        * smooth((-z - 41.) / 9.);
    // The coarse survey levels the sill and its 7 m approach out to
    // 11 m from the cut. Let the two field shoulders run out *before*
    // they meet that apron, so the sill cannot move a shared vertex.
    let apron = smooth((region::MILL_END + COUNTRY - z + (x.abs() - 11.).max(0.)) / 5.);
    let field =
        apron * smooth((z + 38.) / 9.) * (smooth((x - 1.5) / 17.) + smooth((-x - 9.) / 13.));
    let land = harbor::DECK
        + climb
        + shelf
        + east
        + west_bank
        + rise
        + field * (1.08 + 0.64 * strike + 0.17 * fracture);
    // The outflow descends from the race to the east. Keep its channel
    // inside the surveyed water margins and a level bearing under both rails.
    let brook = z + 39.75 + 0.29 * strike;
    let water = smooth((1.83 - brook.abs()) / 0.86) * smooth((x + 4.) / 0.65);
    let deck = smooth((z + 41.8) / 1.3) * smooth((-38. - z) / 0.75);
    if x.abs() <= 1.5 {
        land + 0.14 * deck
    } else {
        land - (land + 0.53 + 0.045 * fracture) * water
    }
}

/// Unbaked source shared with the coarse survey. Never read a previous pack.
pub(crate) fn raw(x: f32, z: f32) -> f32 {
    if z >= NORTH {
        height(z)
    } else if z >= region::WALL_START {
        hill(x, z)
    } else if z <= region::MILL_END {
        cove(x, z + COUNTRY)
    } else {
        0.
    }
}

#[doc(hidden)]
pub fn source_survey(x: f32, z: f32) -> f32 {
    // The fine border follows the same straight edges as its larger neighbour.
    if x.abs() == BANK || region::SITES.iter().any(|&(lo, hi)| z == lo || z == hi) {
        return interpolate(x, z, region::STEP, raw);
    }
    raw(x, z)
}
pub fn survey(x: f32, z: f32) -> f32 {
    if town::inside(x, z) {
        town::height(x, z)
    } else {
        source_survey(x, z)
    }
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
    if town::inside(x, z) {
        return town::height(x, z);
    }
    interpolate(x, z, SPACING, source_survey)
}
pub fn town_height(x: f32, z: f32) -> f32 {
    ground(x, z - COUNTRY)
}
pub fn meadow_height(x: f32, z: f32) -> f32 {
    ground(x.clamp(-BANK, BANK), z.clamp(-38., NORTH))
}

/// Temporary adapter for consumers being moved to seed-specific plots.
pub fn homes() -> [Block; 10] {
    plots(0)[..10].try_into().unwrap()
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
