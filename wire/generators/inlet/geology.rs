//! The geographic survey precedes any knowledge of ships or streets.
//! Overlapping uplifted blocks meet along a folded, jointed basement.
//! The sea drowns its lower passes. Runoff cuts the emerging ridges.
use super::*;

fn draw(seed: u64, key: u64) -> f32 {
    (stream(seed, key) >> 40) as f32 / 16_777_216.
}

pub(super) fn noise(seed: u64, x: f32, z: f32) -> f32 {
    let (a, b) = (x.floor(), z.floor());
    let (u, v) = (ease(x - a), ease(z - b));
    let row = |j: i32| {
        let value = |i: i32| draw(seed, ((i as u32 as u64) << 32) | j as u32 as u64);
        mix(value(a as i32), value(a as i32 + 1), u)
    };
    2. * mix(row(b as i32), row(b as i32 + 1), v) - 1.
}

#[derive(Clone, Copy)]
pub(super) struct Rock {
    pub h: f32,
    pub hard: f32,
    pub seam: f32,
    pub fines: f32,
    pub climate: f32,
    pub area: u32,
}

struct Block {
    center: P,
    along: P,
    length: f32,
    breadth: f32,
    dip: f32,
    throw: f32,
}

fn compass(turn: f32) -> P {
    let (x, z) = (turn * std::f32::consts::TAU).sin_cos();
    p(x, z)
}

fn local(q: P, along: P) -> P {
    p(q.dot(along), q.dot(p(-along.z, along.x)))
}

impl Block {
    // Approximate signed distance to the submerged contact. At its long
    // ends the beds dip more gently than across the strike.
    fn uplift(&self, q: P) -> f32 {
        let v = local(q - self.center, self.along);
        let radius = p(v.x / self.length, v.z / self.breadth).len();
        let height = self.throw * (1. - radius) + v.z * self.dip;
        // Outside the block use horizontal recession in metres. A weak
        // drowned tip must not spread a shallow reef hundreds of metres
        // beyond the nearest rock merely because it has very little throw.
        if height < 0. {
            height * self.length.max(self.breadth) / self.throw
        } else {
            height
        }
    }
}

struct Basement {
    seed: u64,
    blocks: Vec<Block>,
    belt: usize,
    faults: Vec<Block>,
    strike: P,
    dip: f32,
    wind: P,
    offset: P,
}

pub(super) fn wind(seed: u64) -> P {
    compass(draw(seed, 0x7773_7731))
}

impl Basement {
    fn new(seed: u64) -> Self {
        let wind = wind(seed);
        let seed = stream(seed, 0xbedd_1eaf);
        let range = |key, a, b| mix(a, b, draw(seed, key));
        let strike = draw(seed, 0);
        let axis = compass(strike);
        let normal = p(-axis.z, axis.x);
        let strain = draw(seed, 1);
        let extent = range(2, 159., 201.) + 34. * strain;
        let bend = range(3, -79., 79.);
        let width = range(4, 184., 234.) - 48. * strain;
        let heave = range(5, -0.12, 0.12);
        let mut blocks = vec![];
        // A fold belt. Each block has its own axial length, hanging-wall
        // dip and throw. A change in strike can end the belt in open water.
        let n = 3 + (draw(seed, 6) * 4.) as u64;
        for k in 0..n {
            let tag = 24 + 8 * k;
            let t = 2. * (k as f32 + range(tag, -0.17, 0.17)) / (n - 1) as f32 - 1.;
            let d = (t * extent).clamp(-235., 235.);
            let offset = bend * (t * t - 0.5) + range(tag + 1, -41., 41.);
            let length = range(tag + 2, 122., 175.) - 43. * t.abs();
            let breadth = width * range(tag + 3, 0.83, 1.07) * (1. - 0.41 * t.abs());
            let tilt = range(tag + 4, -0.08, 0.08) + 0.16 * t * bend / extent;
            blocks.push(Block {
                center: axis * d + normal * offset,
                along: compass(strike - tilt),
                length,
                breadth,
                dip: heave + range(tag + 5, -0.085, 0.085),
                throw: range(tag + 6, 149., 229.) * (1. - 0.28 * t.abs()),
            });
        }
        // Offset subsidiary chains grow from different points on the belt.
        // Where their relief is low, younger cross faults can drown a join.
        let branches = 2 + (draw(seed, 10) * 5.5 - 1.3 * strain).max(0.) as u64;
        for k in 0..branches {
            let tag = 81 + 12 * k;
            let root = axis * range(tag, -151., 151.);
            let sign = if draw(seed, tag + 1) > 0.5 { 1. } else { -1. };
            let direction = strike + sign * range(tag + 2, 0.15, 0.34);
            let tip =
                axis * range(tag + 3, -195., 195.) + normal * (sign * range(tag + 4, 161., 261.));
            let spur = mix(0.75, 1., draw(seed, tag + 5));
            let reach = (tip - root).len();
            let end = root + (tip - root) * spur;
            let dyke = (end - root).unit();
            let width = range(tag + 6, 49., 111.);
            blocks.push(Block {
                center: root + (end - root) * 0.57,
                along: dyke,
                length: reach * range(tag + 7, 0.33, 0.61),
                breadth: width,
                dip: range(tag + 8, -0.19, 0.19),
                throw: range(tag + 9, 60., 142.),
            });
            blocks.push(Block {
                center: end,
                along: compass(direction),
                length: range(tag + 10, 56., 116.),
                breadth: width * 0.82,
                dip: heave,
                throw: range(tag + 11, 27., 113.),
            });
        }
        let mut faults = vec![];
        for k in 0..(2 + (draw(seed, 11) * 6.) as u64) {
            let tag = 200 + 8 * k;
            let turn = strike + range(tag, -0.39, 0.39);
            faults.push(Block {
                center: axis * range(tag + 1, -281., 281.) + normal * range(tag + 2, -227., 227.),
                along: compass(turn),
                length: range(tag + 3, 103., 211.),
                breadth: range(tag + 4, 32., 88.),
                dip: 0.,
                throw: range(tag + 5, 45., 136.),
            });
        }
        Self {
            seed,
            wind,
            blocks,
            belt: n as usize,
            faults,
            strike: axis,
            dip: range(7, 0.058, 0.083),
            // Translate the sampling lattice to remove the shared noise
            // extremum that a value lattice otherwise has at (0,0).
            offset: p(range(8, -423., 421.), range(9, -387., 407.)),
        }
    }

    fn section(&self, q: P) -> Rock {
        // Expand only the geological source. Drainage, gravel, soil,
        // channel cross-sections, tides and people remain in true metres.
        let q = q * (448. / EAST);
        let seed = self.seed;
        let P { x, z } = local(q + self.offset, self.strike);
        let fold = noise(seed ^ 0x5a, x / 106., z / 65.);
        let bend = noise(seed ^ 0x71, (x - 0.42 * z) / 69., z / 117.);
        let joint = noise(seed ^ 0x83, (x + 0.30 * z + 6. * bend) / 37., z / 23.);
        let chip = noise(seed ^ 0x2c, (x - 0.31 * z) / 11., (z + 0.35 * x) / 8.);
        let fracture_bend = noise(seed ^ 0x8d, (x + 0.22 * z) / 31., z / 47.);
        let fracture = noise(seed ^ 0xb2, (x - 0.68 * z + 7. * fold) / 54., z / 154.);
        let seam = ease(1. - fracture.abs() * 2.5);
        let hard = ease(0.52 + 0.38 * fold + 0.23 * bend + 0.135 * joint - 0.12 * seam);
        let w = q + p(28. * bend + 6. * joint, 28. * fold - 7. * fracture_bend);
        let mut inland = self.blocks[0].uplift(w);
        for block in &self.blocks[1..] {
            let other = block.uplift(w);
            let overlap = (30. - (inland - other).abs()).max(0.);
            inland = inland.max(other) + overlap * overlap / 120.;
        }
        // Load transfers along the belt between the local uplift maxima.
        // The weaker intervening saddles need not rise above sea level.
        for pair in self.blocks[..self.belt].windows(2) {
            let (a, b) = (&pair[0], &pair[1]);
            let along = b.center - a.center;
            let t = ((w - a.center).dot(along) / along.dot(along)).clamp(0., 1.);
            let width = mix(a.breadth, b.breadth, t) * 0.91;
            let d = (w - (a.center + along * t)).len();
            let support = mix(a.throw, b.throw, t) * 0.79 * (1. - d / width);
            let overlap = (32. - (inland - support).abs()).max(0.);
            inland = inland.max(support) + overlap * overlap / 128.;
        }
        let lift = noise(seed ^ 0x9f, (x + 0.33 * z) / 147., (z + 18. * bend) / 102.);
        let strike = noise(seed ^ 0x21, x / 88., (z + 18. * fold + 7. * joint) / 38.);
        // Less resistant cross faults retreat into open sounds, sometimes
        // leaving the seaward end of a neighbouring ridge as an islet.
        let resistance = 1. - 0.72 * ease((inland - 20.) / 105.);
        for fault in &self.faults {
            let slip = fault.uplift(w + p(5. * fold, 5. * joint));
            inland -= resistance * fault.throw * ease(slip / fault.throw);
        }
        let exposure = (0.5 + 0.5 * q.dot(self.wind) / q.len().max(90.)).clamp(0., 1.);
        let attack = (0.4 + exposure) * (1. - hard) * (15. + 11. * seam);
        let submerged = 1. - ease((inland - 8.) / 72.);
        let rough = 10. * joint + 4.5 * chip + 13. * strike - 9. * fracture_bend;
        let shore = inland + submerged * (rough - attack);
        let h = if shore <= 0. {
            // A rock shelf and its shoals continue through the waterline.
            // Beyond wave erosion, meet the shared deep bed exactly.
            let width = 9.6 + 4.1 * hard + 3. * joint;
            let shoal = ease(-shore / width) * (1. - ease((-shore - 14.) / 19.));
            let reef = (1.45 + 1.9 * strike + joint).max(0.) * hard * shoal;
            mix(SEA, country::SEABED, ease(-shore / width)) + reef
        } else {
            // A low slope of beach gravel gives way locally to outcropping
            // beds. Soft fans and harder scarps have the same sea datum.
            let cliff = ease((hard - 0.5) * 2.);
            let platform = 0.156 * shore.min(5.) + self.dip * (shore - 5.).max(0.);
            let scarp = ease((shore - 3.) / (27. - 15. * cliff));
            let hill = ease((inland - 31.) / 113.);
            let bench = 0.68 + self.dip * inland.max(0.) + 0.7 * fold + 0.24 * joint + 0.105 * chip
                - 0.36 * seam;
            let ridge = 9.4 + 10.3 * lift + 4.8 * strike + 1.2 * joint + 0.24 * chip;
            let outcrop = (5.4 + 5.2 * bend + 1.3 * joint).max(0.) * cliff;
            let rock = (bench + outcrop + hill * ridge).max(1.05);
            let relief = mix(platform, rock, scarp);
            let level = (relief + 0.08 * x + 0.23 * z + 0.39 * fold) / 2.7;
            let t = level - level.floor();
            let ledge = (ease((t - 0.24) / 0.52) - t) * 1.34;
            SEA + relief + ledge * scarp * cliff
        };
        let climate = (0.42 + 0.24 * exposure + 0.12 * seam - 0.13 * lift - 0.15 * bend
            + 0.055 * joint)
            .clamp(0., 1.);
        Rock {
            h,
            hard,
            seam,
            fines: 0.,
            climate,
            area: 0,
        }
    }
}

// A height field alone is a poor proxy for the distance waves can run
// up a beach. Compute horizontal recession from the connected tide by a
// two-sweep chamfer transform. Only unconsolidated beds acquire a broad
// shingle apron. Resistant rock can still fall directly into deep water.
fn weather(rock: &mut [Rock]) {
    let tide = river::ocean(|i| rock[i].h <= SEA);
    let mut run: Vec<_> = tide
        .iter()
        .map(|&wet| if wet { 0. } else { f32::INFINITY })
        .collect();
    for back in [false, true] {
        for k in 0..CELLS {
            let i = if back { CELLS - 1 - k } else { k };
            if tide[i] {
                continue;
            }
            for j in neighbors(i) {
                if (j < i) == back {
                    continue;
                }
                run[i] = run[i].min(run[j] + point(i).dist(point(j)));
            }
        }
    }
    for (i, r) in rock.iter_mut().enumerate() {
        if r.h <= SEA {
            continue;
        }
        let d = (run[i] - STEP * 0.5).max(0.);
        let softness = 1. - r.hard * r.hard;
        let breadth = 19. + 42. * softness + 13. * r.seam;
        let accretion = (0.18 + 0.67 * softness) * ease(1. - (d - 9.) / breadth);
        let platform = 0.167 * d.min(4.8) + (0.055 + 0.021 * r.hard) * (d - 4.8).max(0.);
        r.h = mix(r.h, SEA + platform, accretion);
        r.fines += 0.23 * accretion;
    }
}

// Creep transfers material from weathered faces to their feet. Use the
// preceding surface for the whole pass and conserve mass between dry
// neighbours. A resistant ledge can remain much steeper than wet fines.
fn creep(rock: &mut [Rock]) {
    let sources: Vec<_> = rock
        .iter()
        .enumerate()
        .filter_map(|(i, r)| (r.h > SEA).then_some(i))
        .collect();
    let mut moved = vec![0f32; CELLS];
    for _ in 0..12 {
        for &i in &sources {
            let r = rock[i];
            let grade = 0.135 + 0.55 * r.hard.powi(3) + 0.085 * (1. - r.climate);
            for j in neighbors(i) {
                let lower = rock[j].h;
                if lower >= r.h || lower <= SEA {
                    continue;
                }
                let run = if i / WIDTH == j / WIDTH || i % WIDTH == j % WIDTH {
                    STEP
                } else {
                    STEP * std::f32::consts::SQRT_2
                };
                let transport =
                    0.092 * (r.h - lower - run * grade).max(0.) * ease((lower - SEA) / 1.5);
                moved[i] -= transport;
                moved[j] += transport;
            }
        }
        for &i in &sources {
            rock[i].h += moved[i];
            rock[i].fines = (rock[i].fines + 0.18 * moved[i]).clamp(0., 1.);
            moved[i] = 0.;
        }
    }
}

pub(super) fn erode(seed: u64) -> Vec<Rock> {
    sized(seed, 0)
}

/// A failed land budget can require another pair of headlands' worth of room.
/// Dilate the basement before runoff, keeping its faults, wind and seed.
pub(super) fn sized(seed: u64, extra: u8) -> Vec<Rock> {
    let bed = Basement::new(seed);
    let mut rock: Vec<_> = (0..CELLS).map(|i| bed.section(point(i))).collect();
    // Estimate the minimum gross dry platform before even the first
    // storm. Keep one fifth for shoreline, river cuts, the wall apron
    // and detached spurs. This is a budget, not a claim that distant
    // land will be reachable. Check that on the finished island.
    let demand = reserve::MIN_BAYS as f32 * reserve::BAY.powi(2)
        + outskirts::PREFERRED as f32
        + 4. * HALF.x * HALF.z;
    let gross = demand / 0.80;
    let dry = |land: &[Rock]| {
        land.iter().filter(|r| r.h > SEA + bays::FREEBOARD).count() as f32 * STEP * STEP
    };
    let before = dry(&rock);
    let gross = if extra == 0 {
        gross
    } else {
        // Buy two bays at each end for each additional clearance allowance.
        (gross.max(before).sqrt() + 4. * reserve::BAY * f32::from(extra)).powi(2)
    };
    if before < gross {
        let stretch = (gross / before).sqrt();
        for (i, r) in rock.iter_mut().enumerate() {
            *r = bed.section(point(i) * (1. / stretch));
        }
        eprintln!("PLATFORM {seed} {before} {} {stretch:.6}", dry(&rock));
    }
    weather(&mut rock);
    creep(&mut rock);
    // Storm runoff weighs incision by contributing area and local gradient.
    // Loose talus diffuses down steep faces, with silt left at slope breaks.
    for _ in 0..2 {
        let before: Vec<_> = rock
            .iter()
            .map(|r| Sample {
                h: r.h,
                climate: r.climate,
            })
            .collect();
        let runoff = flow::history(&before, WIDTH, seed);
        for (i, r) in rock.iter_mut().enumerate() {
            r.area = runoff[i].area;
            r.fines += 0.5 * runoff[i].silt;
            if r.h <= SEA {
                continue;
            }
            let mut slope = 0f32;
            let mut bowl = 0.;
            for j in neighbors(i) {
                let drop = r.h - before[j].h;
                slope = slope.max(drop / point(i).dist(point(j)));
                bowl -= drop * 0.125;
            }
            let power = (r.area as f32 * STEP * STEP).sqrt() * slope;
            let cut = (1. - 0.8 * r.hard) * 0.185 * power / (power + 1.6);
            let deposit = 0.067 * runoff[i].silt;
            let talus = 0.27 * bowl * (1. - 0.75 * r.hard);
            r.h += ease((r.h - SEA) / 0.85) * (deposit + talus - cut);
        }
    }
    rock
}

// Find broad high ground from the completed survey, before a coast or
// incoming heading has been chosen. A rotation about this point must keep
// the *entire* platform, including uninhabited islands and shoals, in print.
pub(super) fn high_ground(land: &Land) -> P {
    let mut rim = vec![];
    for (z, row) in land.cells.chunks_exact(WIDTH).enumerate() {
        let shelf = |c: &Cell| c.h > country::SEABED + 0.0009;
        if let Some(x) = row.iter().position(shelf) {
            rim.push(point(z * WIDTH + x));
            rim.push(point(z * WIDTH + row.iter().rposition(shelf).unwrap()));
        }
    }
    let mut best = f32::NEG_INFINITY;
    let mut at = None;
    for z in (0..ROWS).step_by(3) {
        for x in (0..WIDTH).step_by(3) {
            let i = z * WIDTH + x;
            let q = point(i);
            let c = land.cells[i];
            if c.h < SEA + 4. || c.stage != NO_RIVER || land.grade(i) > 0.52 {
                continue;
            }
            if rim.iter().any(|&r| r.dist(q) > EAST - 4.) {
                continue;
            }
            let mut low = c.h;
            let mut mean = 0.;
            let mut dry = 0.;
            for radius in [48., 96., 142.] {
                for j in 0..12 {
                    let a = q + compass(j as f32 / 12.) * radius;
                    let h =
                        Triangle::at(a).map_or(country::SEABED, |t| t.sample(|k| land.cells[k].h));
                    mean += h;
                    if radius <= 96. {
                        low = low.min(h);
                    }
                    if h > SEA + 1. {
                        dry += 1.;
                    }
                }
            }
            let score = 0.29 * c.h + mean / 36. + 0.63 * low + 0.62 * dry - 1.3 * land.grade(i);
            if score > best {
                best = score;
                at = Some(q);
            }
        }
    }
    at.expect("no inland summit contains the complete shelf")
}
