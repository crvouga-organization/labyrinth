//! Continuous source for the island compiler. Heights, distances and offsets
//! are in metres, positive z north. Gameplay reads the finished triangles.
pub use crate::valley::path;
use crate::{P, harbor, p, stream};

// Survey anchor on the east shoulder, above the turn in the stream.
const SHOULDER: P = p(46., -218.);
/// The old oak stands on the shoulder above the cut.
pub const OAK: P = SHOULDER;
/// Beyond the wave-cut platform the survey continues as a submerged floor.
pub const SEABED: f32 = harbor::SEA - 4.5;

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

// Rounded intersection of two cuts. k is the width of their joint.
fn cut(a: f32, b: f32, k: f32) -> f32 {
    a.min(b) - (k - (a - b).abs()).max(0.).powi(2) / (4. * k)
}

struct Rock {
    uplift: f32,
    fold: f32,
    joint: f32,
    // Signed lateral distance to the west-flowing stream, in metres.
    bank: f32,
}

fn rock(seed: u64, x: f32, z: f32) -> Rock {
    // The long ridges swing towards the south-east. Cross joints split
    // individual beds at a shorter scale, in a different coordinate frame.
    let u = 0.93 * x + 0.37 * z;
    let v = 0.93 * z - 0.37 * x;
    let uplift = noise(seed ^ 0x512d, u / 138., v / 173.);
    let fold = noise(seed ^ 0xa113, (u + 19. * uplift) / 49., v / 97.);
    let joint = noise(seed ^ 0x5eda, (x - 0.57 * z + 7. * fold) / 27., u / 16.);
    let meander = noise(seed ^ 0xcef8, x / 72., 0.41);
    let thalweg =
        SHOULDER.z - 0.095 * x - 24. * ease(x / 65.) + (4. + 20. * ease(-x / 260.)) * meander;
    Rock {
        uplift,
        fold,
        joint,
        bank: z - thalweg,
    }
}

pub fn moisture(seed: u64, x: f32, z: f32) -> f32 {
    let r = rock(seed, x, z);
    let bottom = ease(1. - r.bank.abs() / 18.) * ease((88. - x) / 64.);
    (0.48 + 0.49 * bottom - 0.19 * r.uplift - 0.16 * r.fold + 0.11 * r.joint).clamp(0., 1.)
}

// Elevation above datum before marine erosion. The long saddle, transverse
// valley and spur exist independently of the track crossing them.
fn relief(x: f32, z: f32, r: &Rock) -> f32 {
    let flank = ease(x.abs() / 118.);
    let bend = (0.16 * x + 11. * r.fold + 2. * r.joint) * flank;
    let reach = z + bend;
    let saddle = 1.9 * grade((reach + 312.) / 36.) - 4. * grade((reach + 276.) / 58.)
        + 19.8 * grade((reach + 218.) / 97.)
        - 17.7 * grade((reach + 121.) / 83.);
    let dx = (x - SHOULDER.x - 10.) / 65.;
    let dz = (z - SHOULDER.z - 0.34 * (x - SHOULDER.x) + 4. * r.joint) / 78.;
    let spur = 8.4 * (1. - dx * dx - dz * dz).max(0.).powi(2);
    let upland = 7.9 + 7.8 * r.uplift + 3.8 * r.fold + 0.92 * r.joint;
    let apron = ease((z - 6.) / 76.) + ease((-z - 310.) / 62.);
    let country = mix(saddle + spur, upland, flank + apron * (1. - flank));

    // A compound cross-section widens into the softer beds. The channel
    // bed falls west at 8 mm per metre to an outlet below the coastal lip.
    let throat = ease(1. - x.abs() / 64.);
    let curvature = 0.0038 + 0.0008 * r.fold + 0.006 * throat;
    let valley = -2.82 + x * 0.008 + 0.034 * r.bank.abs() + curvature * r.bank * r.bank;
    mix(
        country,
        cut(country, valley, 1.5),
        ease((SHOULDER.x - x) / 56.),
    )
}

// Positive inland. A long spur of resistant rock shelters one side of a
// drowned stream mouth. Its weaker western bank retreats into an open bay.
fn coast(x: f32, z: f32, r: &Rock) -> (f32, f32, f32) {
    let shear = 17. * r.uplift + 7. * r.fold + 2. * r.joint;
    let u = (x - 5. + shear) / 389.;
    let bench = 15. * ease((-z - 260.) / 100.);
    let v = (z + 148. + bench + 17. * r.fold + 4. * r.joint) / 245.;
    let mut land = 245. * (1. - (u * u + v * v).sqrt());
    let mut hard = ease(0.50 + 0.54 * r.fold + 0.22 * r.joint);
    // Exposed weak seams retreat into coves. At the western mouth the
    // same valley that collects the rain opens a wider tidal estuary.
    let exposed = ease((x.abs() - 288.) / 91.)
        .max(ease((z - 22.) / 78.))
        .max(ease((-z - 342.) / 52.) * ease((x.abs() - 72.) / 86.));
    land -= 34. * exposed * ease(0.48 - 0.45 * r.fold - 0.29 * r.uplift);
    land -= 28. * ease((-x - 218.) / 116.) * ease(1. - r.bank.abs() / 46.);
    let mut rise = 0.;
    if z < harbor::BERTH.z + 86. {
        let q = p(x, z) - harbor::BERTH;
        let along = q.z - 5.;
        let strike = q.x - 31. + 0.42 * along + 3.5 * r.joint;
        let cape = 1. - (strike / 23.).powi(2) - (along / 43.).powi(2);
        land = -cut(-land, -11. * cape, 6.);
        rise = 7.6 * ease(cape);
        let bay = p((q.x + 48.) / 87., (q.z + 61. + shear * 0.32) / 64.);
        land = cut(land, 64. * (bay.len() - 1.), 9.);
        let opening = (-along).max(0.);
        let bend = 0.28 * opening + r.joint * 1.5;
        let width = 13.3 + 0.41 * opening + 0.8 * r.fold;
        let inlet = p(q.x + bend, along.max(0.)).len() - width;
        land = cut(land, inlet, 4.);
        hard = mix(hard, ease((strike + 29.) / 22.), ease((cape + 2.) / 2.));
    }
    (land, hard, rise)
}

// Inclined beds with unequal thickness. Keep the same bedding plane across
// a cove. Fast erosion between its contacts leaves narrow risers on the face.
fn ledge(seed: u64, level: f32) -> f32 {
    let contact = |i: i32| {
        let h = stream(seed ^ 0xa9d4, i as u64);
        i as f32 * 3.6 + (h >> 40) as f32 * (1.8 / 16_777_216.)
    };
    let i = (level / 3.6).floor() as i32;
    let i = if level < contact(i) { i - 1 } else { i };
    let (a, b) = (contact(i), contact(i + 1));
    let t = (level - a) / (b - a);
    (ease((t - 0.28) / 0.44) - t) * (b - a)
}

pub fn survey(seed: u64, x: f32, z: f32) -> f32 {
    let r = rock(seed, x, z);
    let (inland, hard, rise) = coast(x, z, &r);
    if inland <= -16. {
        return SEABED;
    }
    if inland < 0. {
        return mix(harbor::SEA, SEABED, ease(-inland / 16.));
    }
    let gravel = noise(
        seed ^ 0x18c3,
        (x - 2. * r.joint) / 12.,
        (z + 0.17 * x) / 10.,
    );
    let cover = ease(x.abs() / 56.).max(ease((-315. - z) / 34.));
    let scour = ease(1. - r.bank.abs() / 7.) * ease((SHOULDER.x - x) / 46.);
    let h = relief(x, z, &r) + rise + gravel * (0.06 + 0.19 * cover) * (1. - 0.95 * scour);
    let platform = 3.2 + 2.4 * (1. - hard) + r.joint;
    // A taller scarp leaves a wider talus apron even on resistant beds.
    let width = 10. + 20. * (1. - hard) + 0.45 * (h - harbor::SEA);
    let cliff = ease((inland - platform) / width);
    // Don't build a shingle dam across a low stream mouth.
    let shingle = 0.15 * inland.min(platform + 2.);
    let beach = harbor::SEA + shingle.min((h - harbor::SEA).max(0.) * inland / (inland + 4.));
    let y = mix(beach, h, cliff);
    let rock = ease((y - harbor::SEA) / 1.7) * (1. - ease((inland - width) / 21.));
    y + rock * hard * 0.68 * ledge(seed, y + 0.36 * x + 0.14 * z + 0.7 * r.fold)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn walkable_saddle_and_an_exposed_spur() {
        for seed in (0..144).chain([991, 1563, 1849, u64::MAX]) {
            let track = |z| survey(seed, trail(z), z);
            assert!(track(-312.).abs() < 0.1);
            assert!(track(-38.).abs() < 0.1);
            assert!(track(-121.) - track(-218.) > 18.);
            assert!(survey(seed, OAK.x, OAK.z) - track(OAK.z) > 5.);
            for z in (-312..-38).step_by(2) {
                let z = z as f32;
                let run = (trail(z + 2.) - trail(z)).hypot(2.);
                for dx in [-4., 0., 4.] {
                    let h = |z| survey(seed, trail(z) + dx, z);
                    let grade = (h(z + 2.) - h(z)).abs() / run;
                    assert!(grade < 0.4, "seed {seed}, dx {dx}, z {z}, grade {grade}");
                }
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
