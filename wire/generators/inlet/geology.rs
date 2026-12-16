//! Two resistant ribs enclose a more permeable, down-faulted bed. Their
//! orientation, bedding, throw and joint spacing predate the present coast.
use super::*;

fn draw(seed: u64, key: u64) -> f32 {
    (stream(seed, key) >> 40) as f32 / 16_777_216.
}

// Coherent signed value noise, with separate streams for each physical scale.
pub(super) fn noise(seed: u64, x: f32, z: f32) -> f32 {
    let (a, b) = (x.floor(), z.floor());
    let (u, v) = (ease(x - a), ease(z - b));
    let row = |j: i32| {
        let value = |i: i32| draw(seed, ((i as u32 as u64) << 32) | j as u32 as u64);
        mix(value(a as i32), value(a as i32 + 1), u)
    };
    2. * mix(row(b as i32), row(b as i32 + 1), v) - 1.
}

pub(super) struct Rock {
    pub h: f32,
    pub hard: f32,
    pub seam: f32,
    pub fines: f32,
    pub climate: f32,
    pub area: u32,
}

struct Bed {
    seed: u64,
    strike: f32,
    offset: f32,
    emergence: f32,
    dip: f32,
    tilt: f32,
    ribs: [Rib; 2],
}

struct Rib {
    distance: f32,
    width: f32,
    throw: f32,
    extension: f32,
    deflection: f32,
    notch: f32,
    bevel: f32,
}

fn union(a:f32,b:f32,radius:f32)->f32 {
    a.max(b) + (radius - (a - b).abs()).max(0.).powi(2) / (4.*radius)
}

impl Bed {
    fn new(page: u64) -> Self {
        let seed = stream(page, 0xbedd_1eaf);
        let range = |key, a, b| mix(a, b, draw(seed, key));
        let rib = |tag| Rib {
            distance: range(tag, 50., 82.),
            width: range(tag + 1, 16., 36.),
            throw: range(tag + 2, 5., 14.),
            extension: range(tag + 3, 16., 62.),
            deflection: range(tag + 4, -21., 14.),
            notch: range(tag + 5, 0., 17.),
            bevel: range(tag + 6, -0.68, 0.68),
        };
        Self {
            seed,
            strike: range(1, -0.30, 0.30),
            offset: range(2, -68., 68.),
            emergence: range(3, -376., -338.),
            dip: range(4, 0.058, 0.102),
            tilt: range(5, -0.26, 0.26),
            ribs: [rib(10), rib(20)],
        }
    }

    fn section(&self, q: P) -> Rock {
        let P { x, z } = q;
        let seed = self.seed;
        let fold = noise(seed ^ 0x5a, (x + 0.19 * z) / 52., z / 44.);
        let joint = noise(seed ^ 0x83, (x - 0.33 * z + 4. * fold) / 18., z / 15.);
        let chip = noise(seed ^ 0x2c, (x + 0.42 * z) / 6., (z - 0.35 * x) / 7.);
        let v = z - self.emergence;
        let u = x - self.offset - v * self.strike - 10. * fold - 2.8 * joint;
        let r = &self.ribs[usize::from(u > 0.)];
        let side = u.abs();
        let plunge = ease(-v / r.extension);
        let offset = side - r.distance - 4. * joint - r.deflection * plunge;
        let shoulder = ease((side - 0.5 * r.distance - 6.) / (0.50 * r.distance));
        let crown = ease(1. - offset.abs() / r.width);
        let hard = (0.24 + 0.46 * shoulder + 0.27 * crown + 0.17 * joint + 0.09 * chip).clamp(0., 1.);
        // A crushed seam cuts across the folds. Water once trapped above
        // the impermeable footwall can emerge through this fractured bed.
        let fracture = 10. * noise(seed ^ 0xb2, z / 38., 0.47) + 3. * joint;
        let seam = ease(1. - (u - fracture).abs() / 18.);

        // Exposed soft beds retreat faster. The contact continues below
        // the waves, leaving partly drowned reefs and a broken shelf edge.
        let waves = noise(seed ^ 0x44, x / 24., z / 33.);
        let deep = ease((side - r.distance) / 50.);
        let shoal = shoulder * (0.32 + 0.68 * crown);
        let tide = v + u * self.tilt - 0.00062 * x * x;
        let jointing = (8. * fold + 5. * joint + 1.85 * chip + 8. * waves)
            * (0.75 + 0.65 * shoulder);
        let shelf = tide + jointing + (7. + 16. * hard) * ease(side / 45.) - 29. * deep;
        // A tilted cap can round the end of a spur, or separate completely
        // when surf breaches a weak cross-joint. The same seam shelters a
        // narrow finger of water on the inland side of a resistant stack.
        let fault = (v + r.extension * 0.62 + 0.14 * offset + 4. * joint).abs();
        let scour = r.notch * ease(1. - fault / 12.);
        let across = r.width * (0.69 + 0.15 * waves) - offset.abs()
            + 2.9 * joint + 1.4 * chip - scour;
        let along = v + r.extension + r.bevel * offset + 5. * fold + 1.9 * chip;
        let head = -union(-across,-along,9.);
        let shore = union(shelf,head,7.);
        let height = if shore <= 0. {
            let reach = 11. + 3.1 * waves + 2.2 * hard;
            let depth = 4.4 + 1.25 * fold + 0.66 * joint - 0.91 * shoal;
            let seafloor = SEA - depth * ease(-shore / reach);
            mix(country::SEABED, seafloor, ease((z - SOUTH) / 22.))
        } else {
            // The inclined floor of the sedimentary basin rises gently
            // inland. The same joint can stand proud on the harder face.
            let flank = ease((side - 8.) / 54.);
            let bed = 0.92 + self.dip * v + 0.021 * side
                + 0.52 * fold + 0.24 * joint + 0.078 * chip - 0.29 * seam;
            // Debris from the retreating scarps buries the foot of a rib.
            // In a broad outcrop the crown cannot cut back into the basin.
            let outcrop = shoulder.max(crown * plunge);
            let uplift = r.throw * outcrop * (0.42 + 0.58 * crown)
                + (1.9 * fold + 0.69 * joint + 0.34 * chip) * flank;
            let rock = (bed + uplift - 2.4 * ease((z + 288.) / 32.)).max(1.05);
            let height = 0.163 * shore.min(5.) + 0.053 * (shore - 5.).max(0.);
            let scarp = ease((shore - 3.6 + 1.4 * hard) / (19. - 12. * hard));
            let relief = mix(height, rock, scarp);
            let level = (relief + 0.20 * x + 0.14 * z + 0.32 * fold) / 2.7;
            let t = level - level.floor();
            let ledge = (ease((t - 0.24) / 0.52) - t) * 1.25;
            SEA + relief + ledge * hard * scarp * shoulder
        };
        let climate = 0.45 * country::moisture(seed, x, z)
            + 0.55 * (0.50 - 0.19 * fold + 0.17 * seam);
        Rock {
            h: height,
            hard,
            seam,
            fines: 0.,
            climate,
            area: 0,
        }
    }
}

fn blend(q: P) -> f32 {
    ease((EAST - q.x.abs()) / 32.) * ease((NORTH - q.z) / 25.) * ease((q.z - SOUTH) / 16.)
}

pub(super) fn erode(seed: u64) -> Vec<Rock> {
    let bed = Bed::new(seed);
    let mut rock = (0..CELLS).map(|i| {
        let q = point(i);
        let mut r = bed.section(q);
        let weight = blend(q);
        if weight < 1. {
            r.h = mix(country::survey(seed, q.x, q.z), r.h, weight);
        }
        r
    }).collect::<Vec<_>>();

    // A bounded stream-power step, in metres, on each of two old surfaces.
    // Load settles at a break of slope. Weathered talus diffuses downslope.
    for _ in 0..2 {
        let before: Vec<_> = rock.iter().map(|r| Sample {h: r.h, climate: r.climate}).collect();
        let runoff = flow::history(&before, WIDTH, seed);
        for (i, r) in rock.iter_mut().enumerate() {
            r.area = runoff[i].area;
            r.fines += 0.5 * runoff[i].silt;
            if r.h <= SEA || blend(point(i)) == 0. {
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
            r.h += blend(point(i)) * ease((r.h - SEA) / 0.85) * (deposit + talus - cut);
        }
    }
    rock
}
