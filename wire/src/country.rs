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

fn signed(seed: u64, key: u64) -> f32 {
    (stream(seed, key) >> 40) as f32 * (2. / 16_777_216.) - 1.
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
        let value = |i: u32| signed(seed, ((i as u64) << 32) | j as u64);
        mix(value(x), value(x.wrapping_add(1)), u)
    };
    mix(row(z), row(z.wrapping_add(1)), v)
}

/// Follow the lower saddle between successive shoulders.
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
    // Signed lateral distance to the local channel, in metres.
    bank: f32,
    stream: f32,
}

// Two independent folds meet at the saddle. Each wing carries a long crest
// down to a cape, with a softer trough on its opposite side. The same throw
// that displaces the crest steers a stream towards the lower shore.
struct Wing {
    tilt: f32,
    reach: f32,
    lift: f32,
}

fn wing_seed(seed: u64, x: f32) -> u64 {
    seed ^ if x < 0. { 0x09cf_6281 } else { 0xbf26_b753 }
}

fn tilt(seed: u64, x: f32) -> f32 {
    signed(wing_seed(seed, x), 1)
}

fn wing(seed: u64, x: f32, z: f32, r: &Rock, tilt: f32) -> Wing {
    let key = wing_seed(seed, x);
    let strike = signed(key, 2);
    let width = 118. + 27. * signed(key, 3);
    let axis = -193. + 117. * tilt + 0.42 * strike * (x.abs() - 250.);
    let t = (z - axis + 8. * r.fold) / width;
    let crest = (1. - t * t).max(0.).powi(2);
    let amplitude = 12. + 6. * x.signum() * signed(seed, 0x278c) + 3. * signed(key, 4);
    let emergence =
        ease((x.abs() - 140.) / 100.).max(ease((x.abs() - 46.) / 118.) * ease((-z - 155.) / 90.));
    Wing {
        tilt,
        reach: 371. + 10. * signed(key, 5) + 16. * crest,
        lift: amplitude * crest * emergence,
    }
}

fn rock(seed: u64, x: f32, z: f32, tilt: f32) -> Rock {
    // The long ridges swing towards the south-east. Cross joints split
    // individual beds at a shorter scale, in a different coordinate frame.
    let u = 0.93 * x + 0.37 * z;
    let v = 0.93 * z - 0.37 * x;
    let uplift = noise(seed ^ 0x512d, u / 138., v / 173.);
    let fold = noise(seed ^ 0xa113, (u + 19. * uplift) / 49., v / 97.);
    let joint = noise(seed ^ 0x5eda, (x - 0.57 * z + 7. * fold) / 27., u / 16.);
    let meander = noise(seed ^ 0xcef8, x / 72., 0.41);
    let mut thalweg =
        SHOULDER.z - 0.095 * x - 24. * ease(x / 65.) + (4. + 20. * ease(-x / 260.)) * meander;
    let branch = ease((x.abs() - 140.) / 205.);
    if branch > 0. {
        let mouth = -208. - 77. * tilt;
        thalweg = mix(thalweg, mouth + 13. * meander, branch);
    }
    Rock {
        uplift,
        fold,
        joint,
        bank: z - thalweg,
        stream: ease((SHOULDER.x - x) / 56.) + ease((x - 140.) / 104.),
    }
}

pub fn moisture(seed: u64, x: f32, z: f32) -> f32 {
    let r = rock(seed, x, z, tilt(seed, x));
    let bottom = ease(1. - r.bank.abs() / 18.) * (ease((88. - x) / 64.) + ease((x - 140.) / 104.));
    (0.48 + 0.49 * bottom - 0.19 * r.uplift - 0.16 * r.fold + 0.11 * r.joint).clamp(0., 1.)
}

// Elevation above datum before marine erosion. The long saddle, transverse
// valley and spur exist independently of the track crossing them.
fn relief(x: f32, z: f32, r: &Rock, wing: &Wing) -> f32 {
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
    let country = mix(saddle + spur, upland, flank + apron * (1. - flank)) + wing.lift;

    // A compound cross-section widens into the softer beds. The main bed
    // falls west at 8 mm per metre. A shorter eastern catchment descends
    // from a higher source on the far side of the divide.
    let throat = ease(1. - x.abs() / 64.);
    let curvature = (0.0038 + 0.0008 * r.fold + 0.006 * throat) / (1. + 0.018 * wing.lift);
    let bed = if x < 140. {
        -2.82 + x * 0.008
    } else {
        0.7 - (x - 140.) * 0.021
    };
    let valley = bed + 0.034 * r.bank.abs() + curvature * r.bank * r.bank;
    mix(country, cut(country, valley, 1.5), r.stream)
}

struct Shore {
    inland: f32,
    hard: f32,
    rise: f32,
    shelter: f32,
}

// A long spur of resistant rock shelters one side of a
// drowned stream mouth. Its weaker western bank retreats into an open bay.
fn coast(seed: u64, x: f32, z: f32, r: &Rock, wing: &Wing) -> Shore {
    let shear = 17. * r.uplift + 7. * r.fold + 2. * r.joint;
    let outer = ease((x.abs() - 156.) / 126.);
    let length = mix(389., wing.reach, outer);
    let u = (x - 5. + shear) / length;
    let bench = 15. * ease((-z - 260.) / 100.);
    // The broad northern shelf rises with the folds. Their southern ends
    // have retreated farther, leaving only the tilted points and bay.
    let warp = (20. + 51. * wing.tilt) * outer;
    let v = (z + 148. + bench + 17. * r.fold + 4. * r.joint - warp) / 245.;
    let radius = mix(245., length, u * u * outer);
    let mut land = radius * (1. - (u * u + v * v).sqrt());
    let mut hard = ease(0.50 + 0.54 * r.fold + 0.22 * r.joint);
    // Exposed weak seams retreat into coves. At each mouth the valley
    // that collects the rain opens into a wider tidal estuary.
    let exposed = ease((x.abs() - 288.) / 91.)
        .max(ease((z - 22.) / 78.))
        .max(ease((-z - 342.) / 52.) * ease((x.abs() - 72.) / 86.));
    land -= 34. * exposed * ease(0.48 - 0.45 * r.fold - 0.29 * r.uplift);
    land -= 42. * ease((x.abs() - 218.) / 116.) * ease(1. - r.bank.abs() / 52.);
    let mut rise = 0.;
    let mut shelter = 0.;
    if z < harbor::BERTH.z + 86. {
        let q = p(x, z) - harbor::BERTH;
        let along = q.z - 5.;
        let dip = signed(seed, 0x9c42);
        let resistance = signed(seed, 0x5f41);
        let strike = q.x - 31. + (0.42 + 0.21 * dip) * along + 3.5 * r.joint;
        let cape = 1. - (strike / 23.).powi(2) - (along / (43. + 9. * resistance)).powi(2);
        // Shoal at the foot of the cape, then fall more quickly to bed.
        // A long cape still has to submerge inside the full survey.
        let shelf = 11. * cape - 7. * cape.min(0.).powi(2);
        land = -cut(-land, -shelf, 6.);
        rise = (7.6 + 3.2 * resistance) * ease(cape);
        let bay = p(
            (q.x + 48. + 14. * dip) / (87. + 11. * resistance),
            (q.z + 61. + shear * 0.32) / 64.,
        );
        land = cut(land, 64. * (bay.len() - 1.), 9.);
        // Finer beds deposited in the shelter of the bay form a longer
        // beach. Exposed stone takes over again on either point.
        shelter = ease((1.14 - bay.x.abs()) / 0.60) * ease((2.12 - bay.len()) / 0.48);
        shelter *= 1. - ease((cape + 2.) / 2.);
        hard *= 1. - shelter;
        let opening = (-along).max(0.);
        let bend = 0.28 * opening + r.joint * 1.5;
        let width = 13.3 + 0.41 * opening + 0.8 * r.fold;
        let inlet = p(q.x + bend, along.max(0.)).len() - width;
        land = cut(land, inlet, 4.);
        hard = mix(hard, ease((strike + 29.) / 22.), ease((cape + 2.) / 2.));
    }
    Shore {
        inland: land,
        hard,
        rise,
        shelter,
    }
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
    section(seed, x, z, tilt(seed, x))
}

fn section(seed: u64, x: f32, z: f32, tilt: f32) -> f32 {
    let r = rock(seed, x, z, tilt);
    let wing = wing(seed, x, z, &r, tilt);
    let Shore {
        inland,
        hard,
        rise,
        shelter,
    } = coast(seed, x, z, &r, &wing);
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
    let scour = ease(1. - r.bank.abs() / 7.) * r.stream;
    let h = relief(x, z, &r, &wing) + rise + gravel * (0.06 + 0.19 * cover) * (1. - 0.95 * scour);
    // Higher folds shed more rock onto both the platform and the talus
    // apron. The extra run keeps long slopes open between resistant beds.
    let platform = 3.2 + 2.4 * (1. - hard) + r.joint + 0.13 * wing.lift;
    let width = 10. + 20. * (1. - hard) + 0.45 * (h - harbor::SEA) + 0.72 * wing.lift;
    let cliff = ease((inland - platform) / width);
    // Don't build a shingle dam across a low stream mouth.
    let shingle = 0.15 * inland.min(platform + 2.);
    let beach = harbor::SEA + shingle.min((h - harbor::SEA).max(0.) * inland / (inland + 4.));
    let y = mix(beach, h, cliff);
    // The retreating weak face at the back of a bay leaves a low incline
    // behind the shingle. On the points the stronger beds retain a scarp.
    let backshore = harbor::SEA + 0.45 + 0.235 * inland;
    let y = mix(y, cut(y, backshore, 0.45), shelter);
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
            assert!(track(-276.) - track(OAK.z) > 3.);
            assert!(track(-121.) - track(-218.) > 18.);
            assert!(survey(seed, OAK.x, OAK.z) - track(OAK.z) > 5.);
            for z in (crate::region::MILL_END as i32..crate::region::WALL_START as i32).step_by(2) {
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
    fn shifting_the_fold_north_moves_the_western_channel_south() {
        for seed in 0..32 {
            // Keep every smaller bed, joint and meander identical.
            let height = |z, t| section(seed, -250., z, t);
            let stream_z = |t| -200. - rock(seed, -250., -200., t).bank;
            assert!(stream_z(-0.85) - stream_z(0.85) > 65.);
            assert!(height(-94., 0.85) > height(-94., -0.85) + 2.);
            assert!(height(-292., -0.85) > height(-292., 0.85) + 2.);
            assert_eq!(
                section(seed, -96., -128., 0.85),
                section(seed, -96., -128., -0.85)
            );
        }
    }
}
