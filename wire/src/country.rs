//! Broad landforms outside the mill and gate, sampled in metres on the world grid.
//! The same channels that cut into the earth feed the vegetation.
use crate::{P, p, stream};

/// The old oak stands above the cut, on the east shoulder of the valley.
pub const OAK: P = p(46., -218.);

fn ease(t: f32) -> f32 {
    let t = t.clamp(0., 1.);
    t * t * (3. - 2. * t)
}

fn mix(a: f32, b: f32, t: f32) -> f32 {
    a + (b - a) * t
}

// Give long ascents a broader, gentler middle. The extra term and its
// derivative vanish at both ends, keeping the foot and crest tangent.
fn grade(t: f32) -> f32 {
    let t = t.clamp(0., 1.);
    let s = t * (1. - t);
    ease(t) + 1.2 * (1. - 2. * t) * s * s
}

// A signed world-space lattice. A tile can be generated from any direction
// without knowing its neighbours or consuming a shared stream of randomness.
fn noise(seed: u64, x: f32, z: f32) -> f32 {
    let a = x.floor();
    let b = z.floor();
    let u = ease(x - a);
    let v = ease(z - b);
    let x = a as i32 as u32;
    let z = b as i32 as u32;
    let row = |j: u32| {
        let value = |i: u32| {
            let h = stream(seed, ((i as u64) << 32) | j as u64);
            (h >> 40) as f32 * (2. / 16_777_216.) - 1.
        };
        mix(value(x), value(x.wrapping_add(1)), u)
    };
    mix(row(z), row(z.wrapping_add(1)), v)
}

/// Follow the lower saddle between successive shoulders. The last shallow
/// bend brings the opening back into view as the track meets the old meadow.
pub fn trail(z: f32) -> f32 {
    let (from, to, left, right) = if z < -276. {
        (-308., -276., 0., 7.)
    } else if z < -218. {
        (-276., -218., 7., -8.)
    } else if z < -160. {
        (-218., -160., -8., 6.)
    } else if z < -111. {
        (-160., -111., 6., -6.)
    } else if z < -80. {
        (-111., -80., -6., -2.)
    } else {
        (-80., -38., -2., 0.)
    };
    mix(left, right, ease((z - from) / (to - from)))
}

// The high ground on the east bank noses into the valley. The gully bends
// around its foot. Both position and width vary along its course.
fn drainage(seed: u64, x: f32, z: f32, fold: f32) -> f32 {
    let lateral = noise(seed ^ 0xcef8, x / 29., 0.41);
    let bed = z + 218. + 28. * ease((x + 5.) / 61.) + lateral * 4.;
    let crossing = ease(1. - bed.abs() / (11. + 3. * lateral)) * ease((148. - x.abs()) / 60.);
    let rills = ease(1. - (fold + 0.19).abs() * 5.4);
    crossing.max(rills * 0.46)
}

fn contours(seed: u64, x: f32, z: f32) -> (f32, f32, f32) {
    let u = x * 0.8 + z * 0.6;
    let v = z * 0.8 - x * 0.6;
    let uplift = noise(seed ^ 0x512d, u / 192., v / 147.);
    let fold = noise(
        seed ^ 0xa113,
        (x + uplift * 16.) / 83.,
        (z - uplift * 18.) / 69.,
    );
    let rib = noise(seed ^ 0x5eda, (u + 9. * fold) / 31., (v + 6. * fold) / 36.);
    (uplift, fold, rib)
}

pub fn moisture(seed: u64, x: f32, z: f32) -> f32 {
    let (uplift, fold, rib) = contours(seed, x, z);
    let wet = drainage(seed, x, z, fold + rib * 0.23);
    let cool = ease(1. - (z + 218.).abs() / 58.) * ease((72. - x.abs()) / 58.);
    (0.44 + 0.44 * wet + 0.19 * cool - 0.22 * uplift - 0.17 * fold + 0.16 * rib).clamp(0., 1.)
}

pub fn survey(seed: u64, x: f32, z: f32) -> f32 {
    // Carry the plateau behind the houses, and keep a continuous apron at
    // the wall so that both flanks and the far side can be walked.
    let over = x.abs() - 28.;
    let village = over.max((z + 346.).abs() - 20.);
    let approach = over.max((z + 15.).abs() - 23.);
    let wall = (x.abs() - 155.).max((z - 40.).abs() - 32.);
    let apron = ease(wall / 60.);
    let ridge = 5.44 * ease((-z - 330.) / 27.) * ease(1. - village / 73.);
    let plots = village.min(approach);
    if plots <= 0. || wall <= 0. {
        return ridge;
    }

    // Warp the fall line independently of the road. Preserve a shallow
    // saddle on the walk but allow folded ground to grow beyond its verges.
    let (uplift, fold, rib) = contours(seed, x, z);
    let distance = (x - trail(z)).abs();
    let bank = ease(distance / 78.);
    let extent = ease((169. - x.abs()) / 134.) * ease((z + 409.) / 83.) * ease(-z / 38.);
    let bend = (0.16 * x + 8. * fold + 2. * rib) * bank;
    let reach = z + bend;
    let approach_rise = 1.7 * ease((reach + 326.) / 47.);
    let valley = -7.4 * ease((reach + 279.) / 61.);
    let climb = 19.7 * grade((reach + 218.) / 97.);
    let descent = -14. * grade((reach + 121.) / 83.);
    let main = (approach_rise + valley + climb + descent) * extent;

    let dx = (x - OAK.x - 9.) / 62.;
    let dz = (z - OAK.z - 0.43 * (x - OAK.x) + 5. * rib) / 84.;
    let shoulder = (1. - dx * dx - dz * dz).max(0.);
    let spur = 11.4 * shoulder * shoulder;
    let variation = 12. * uplift + 4.2 * fold + 1.26 * rib;
    let freedom = ease(plots.min(wall) / 95.) * (1. - 0.94 * extent * (1. - bank * bank));
    let wet = drainage(seed, x, z, fold + 0.23 * rib);
    let gravel = noise(seed ^ 0x18c3, (x - rib * 2.) / 12., (z + x * 0.17) / 10.);
    let wear = 1. - (1. - ease(distance / 3.)) * extent;
    let texture = gravel * (0.05 + 0.24 * wear) - wet * (0.71 + 0.41 * bank) + 0.085 * wear;
    ridge + variation * freedom + (main + spur + texture) * apron * ease(plots / 18.)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn walkable_grade_and_an_exposed_spur() {
        for seed in (0..144).chain([991, 1563, 1849, u64::MAX]) {
            let track = |z| survey(seed, trail(z), z);
            assert_eq!(track(-326.), 0.);
            assert_eq!(track(-38.), 0.);
            assert!(survey(seed, 0., -366.) > 5.);
            assert!(track(-121.) - track(-218.) > 18.);
            assert!(survey(seed, OAK.x, OAK.z) - track(OAK.z) > 5.);
            for z in (-326..-38).step_by(2) {
                let z = z as f32;
                let run = (trail(z + 2.) - trail(z)).hypot(2.);
                let grade = (track(z + 2.) - track(z)).abs() / run;
                assert!(grade < 0.4, "seed {seed}, z {z}, grade {grade}");
            }
        }
    }

    #[test]
    fn the_wall_disappears_behind_the_saddle_then_returns() {
        let track = |z| survey(7, trail(z), z);
        let eye = track(-206.) + 1.6;
        let line = |z: f32| mix(eye, 35., (z + 206.) / 214.);
        let x = mix(trail(-206.), 0., (-142. + 206.) / 214.);
        assert!(survey(7, x, -142.) > line(-142.));
        let eye = track(-118.) + 1.6;
        for z in (-116..-38).step_by(2) {
            let z = z as f32;
            let t = (z + 118.) / 126.;
            let x = mix(trail(-118.), 0., t);
            assert!(survey(7, x, z) < mix(eye, 1.6, t));
        }
    }
}
