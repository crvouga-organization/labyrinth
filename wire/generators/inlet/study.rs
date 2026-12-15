//! Independent, opt-in headless comparison. No diagnostic result is an
//! input to an island, a release ID or a runtime action.
use super::*;
use choices::{Plan, Rejections};
use std::{
    collections::BTreeSet,
    io::{BufWriter, Write},
    path::{Path, PathBuf},
};

type File = BufWriter<fs::File>;
fn table(dir: &Path, name: &str, header: &str) -> File {
    let mut f = BufWriter::new(fs::File::create(dir.join(name)).unwrap());
    writeln!(f, "{header}").unwrap();
    f
}

struct Evidence {
    dir: PathBuf,
    survey: File,
    choices: File,
    coast: File,
    similarity: File,
}
impl Evidence {
    fn new(dir: PathBuf) -> Self {
        fs::create_dir_all(&dir).unwrap();
        let survey = table(
            &dir,
            "survey.tsv",
            "seed\tarea_m2\tpeak_above_sea_m\treference_x\treference_z\tstreams\ttested\topen_water\tdry\tfresh\tprospects\twatersheds\tgeology_and_water\taspect\tlandmasses_over_100_m2",
        );
        let choices = table(
            &dir,
            "sites.tsv",
            "seed\tcause\tstatus\trank\tcatchment\tbearing\tscore\tdepth_m\tfetch_m\tflow_m3s\thead_m\tpower_kw\tlots\tmarked\thazards\ttrips\tlanding\torigin\tbeacon\twheel\tbridge\tmarket\twell\texit\trejections\tdatum\tnorth\tlandfall_distance\tconnected_area_m2\tclosest_m\tcandidate_origins\tprospects\tbays\texterior_m2\tgap_m\tfield_sites\tpond_room\tcarrying_m",
        );
        let coast = table(
            &dir,
            "coast.tsv",
            "seed\trank\tcatchment\teast_m\tnorth_m\tbearing\tscore\tdepth_m\tfetch_m\tfresh_m\tdry_fraction\tgrade\tfertility\tpower_alignment",
        );
        Self {
            survey,
            choices,
            coast,
            similarity: table(
                &dir,
                "similarity.tsv",
                "first\tsecond\tnorth_up_iou\tprincipal_axis_iou",
            ),
            dir,
        }
    }

    fn natural(&mut self, seed: u64, survey: &Survey, ports: &navigation::Coast, shape: &Shape) {
        let mut data = Vec::with_capacity(PAGE);
        survey.land.write(seed, Site::default(), &mut data);
        fs::write(self.dir.join(format!("{seed}.survey")), &data).unwrap();
        let hash = blake3::hash(&data[HEADER..]);
        let catchments = ports
            .ranked
            .iter()
            .map(|a| a.catchment)
            .collect::<BTreeSet<_>>();
        writeln!(
            self.survey,
            "{seed}\t{}\t{:.2}\t{}\t{}\t{}\t{:?}\t{:?}\t{}\t{}\t{}\t{}\t{}\t{:.3}\t{}",
            shape.area,
            shape.peak - SEA,
            survey.origin.x,
            survey.origin.z,
            survey.land.rivers.len(),
            ports.tested,
            ports.navigable,
            ports.dry,
            ports.fresh,
            ports.ranked.len(),
            catchments.len(),
            hash.to_hex(),
            shape.aspect,
            shape.landmasses
        )
        .unwrap();
        for (i, p) in ports.ranked.iter().enumerate() {
            let g = p.geographic();
            writeln!(self.coast,"{seed}\t{}\t{}\t{:.2}\t{:.2}\t{:.2}\t{:.3}\t{:.3}\t{:.2}\t{:.2}\t{:.3}\t{:.3}\t{:.3}\t{:.3}",
                i+1,p.catchment,g.x,g.z,bearing(p.frame),p.score,p.depth,p.fetch,p.fresh,p.dry,p.grade,p.fertility,p.supply).unwrap();
        }
    }

    fn decision(&mut self, seed: u64, cause: &str, result: Result<&Plan, Rejections>) {
        let p = match result {
            Ok(p) => p,
            Err(counts) => {
                writeln!(
                    self.choices,
                    "{seed}\t{cause}\trejected{}\t{counts:?}",
                    "\t".repeat(21)
                )
                .unwrap();
                return;
            }
        };
        let site = p.site;
        let frame = p.port.frame;
        write!(self.choices,"{seed}\t{cause}\tok\t{}\t{}\t{:.2}\t{:.3}\t{:.3}\t{:.1}\t{:.4}\t{:.3}\t{:.3}\t{}\t{}\t{}\t{}",
            p.rank,p.port.catchment,bearing(frame),p.port.score,p.port.depth,p.port.fetch,
            p.mill.flow,p.mill.head,p.mill.power,p.lots,p.marked,p.hazards,p.trade).unwrap();
        for q in [
            site.landing,
            site.origin,
            site.beacon,
            site.wheel,
            site.bridge,
            site.market,
            site.well,
            site.exit,
        ] {
            let g = frame.geographic(q);
            write!(self.choices, "\t{:.2},{:.2}", g.x, g.z).unwrap();
        }
        writeln!(
            self.choices,
            "\t{:?}\t{:.2},{:.2}\t{:.6},{:.6}\t{:.2}\t{}\t{:.2}\t{}\t{}\t{}\t{}\t{:.2}\t{}\t{}\t{:.1}",
            p.rejected,
            frame.origin.x,
            frame.origin.z,
            frame.north.x,
            frame.north.z,
            site.landing.len(),
            p.reach.area,
            p.reach.closest,
            p.reach.choices,
            p.prospects,p.reach.bays,p.reach.exterior,p.reach.gap,p.reach.plots,p.reach.pond,p.reach.haul
        )
        .unwrap();
    }
}
fn bearing(f: Frame) -> f32 {
    (-f.north.x).atan2(f.north.z).to_degrees().rem_euclid(360.)
}

// Compare north-up masks exactly. Also remove translation and rotation by
// aligning the major eigenvector of each dry land covariance matrix. Retain
// scale and handedness, accounting for the 180 degree axis ambiguity.
struct Shape {
    seed: u64,
    area: usize,
    peak: f32,
    north: Vec<u64>,
    principal: [Vec<u64>; 2],
    aspect: f32,
    landmasses: usize,
}
fn mask(n: usize, wet: impl Fn(usize) -> bool) -> Vec<u64> {
    let mut words = vec![0; n.div_ceil(64)];
    for i in 0..n {
        if wet(i) {
            words[i / 64] |= 1 << (i % 64);
        }
    }
    words
}

impl Shape {
    fn of(seed: u64, land: &Land) -> Self {
        let north = mask(CELLS, |i| land.cells[i].h > SEA);
        let n = north.iter().map(|w| w.count_ones() as usize).sum::<usize>();
        let mut peak = SEA;
        let mut mean = P::default();
        for (i, c) in land.cells.iter().enumerate() {
            peak = peak.max(c.h);
            if c.h > SEA {
                mean = mean + point(i);
            }
        }
        mean = mean * (1. / n as f32);
        let (mut xx, mut xz, mut zz) = (0f64, 0f64, 0f64);
        for (i, c) in land.cells.iter().enumerate() {
            if c.h <= SEA {
                continue;
            }
            let d = point(i) - mean;
            xx += f64::from(d.x * d.x);
            xz += f64::from(d.x * d.z);
            zz += f64::from(d.z * d.z);
        }
        let (sin, cos) = ((0.5 * (2. * xz).atan2(xx - zz)) as f32).sin_cos();
        let spread = (xx - zz).hypot(2. * xz);
        let aspect = ((xx + zz + spread) / (xx + zz - spread)).sqrt() as f32;
        let mut pending = vec![];
        let mut seen = vec![false; CELLS];
        let mut landmasses = 0;
        for i in 0..CELLS {
            if land.cells[i].h <= SEA || seen[i] {
                continue;
            }
            pending.push(i);
            seen[i] = true;
            let mut area = 0.;
            while let Some(k) = pending.pop() {
                area += STEP * STEP;
                for j in neighbors(k) {
                    if (j % WIDTH == k % WIDTH || j / WIDTH == k / WIDTH)
                        && !seen[j]
                        && land.cells[j].h > SEA
                    {
                        seen[j] = true;
                        pending.push(j);
                    }
                }
            }
            landmasses += usize::from(area > 100.);
        }
        // A rotation about the centroid can carry the tip of a long spur
        // beyond the geographic square. Bound the new chart by the actual
        // furthest dry vertex and pad to a common grid across comparisons.
        const HALF_CHART: usize = 408;
        const SIDE: usize = 2 * HALF_CHART + 1;
        let radius = land
            .cells
            .iter()
            .enumerate()
            .filter(|(_, c)| c.h > SEA)
            .map(|(i, _)| point(i).dist(mean))
            .fold(0., f32::max)
            + 3.;
        assert!(radius <= 4. * HALF_CHART as f32);
        let principal = [1., -1.].map(|sign| {
            mask(SIDE * SIDE, |i| {
                let q = p(
                    (i % SIDE) as f32 - HALF_CHART as f32,
                    (i / SIDE) as f32 - HALF_CHART as f32,
                ) * (sign * 4.);
                if q.dot(q) > radius * radius {
                    return false;
                }
                let d = mean + p(cos * q.x - sin * q.z, sin * q.x + cos * q.z);
                inside(d) && land.height(d) > SEA
            })
        });
        Self {
            seed,
            area: n * 4,
            peak,
            north,
            principal,
            aspect,
            landmasses,
        }
    }
}

fn overlap(a: &[u64], b: &[u64]) -> f32 {
    let mut common = 0u32;
    let mut either = 0u32;
    for (&x, &y) in a.iter().zip(b) {
        common += (x & y).count_ones();
        either += (x | y).count_ones();
    }
    common as f32 / either as f32
}

#[derive(Default, Debug)]
struct Comparison {
    north: (f32, u64, u64),
    aligned: (f32, u64, u64),
    identical: usize,
}
impl Comparison {
    fn add(&mut self, a: &Shape, b: &Shape) -> (f32, f32) {
        let raw = overlap(&a.north, &b.north);
        let aligned = b
            .principal
            .iter()
            .map(|m| overlap(&a.principal[0], m))
            .fold(0., f32::max);
        if raw > self.north.0 {
            self.north = (raw, a.seed, b.seed);
        }
        if aligned > self.aligned.0 {
            self.aligned = (aligned, a.seed, b.seed);
        }
        self.identical += usize::from(raw == 1.);
        (raw, aligned)
    }
}

fn trial(
    seed: u64,
    survey: &Survey,
    coast: &mut navigation::Coast,
    closed: Option<P>,
) -> Result<Plan, Rejections> {
    let (land, plan) = choices::settle(survey, coast, closed)?;
    let mut bytes = Vec::with_capacity(PAGE);
    land.write(seed, plan.site, &mut bytes);
    verify::certify(seed, &land, &plan, Page(&bytes));
    Ok(plan)
}

// Pure capacity measurement. Rotation changes the lattice and the
// orientation of the old dry core, never the source island.
pub(super) fn capacity() {
    for id in env::args().skip(2) {
        let seed: u64 = id.parse().unwrap();
        let survey = Survey::new(seed);
        for turn in 0..4 {
            let (x, z) = (turn as f32 * std::f32::consts::FRAC_PI_2).sin_cos();
            let frame = Frame {
                origin: survey.origin,
                north: p(-x, z),
            };
            let land = survey.project(frame);
            let reserve = reserve::Reserve::measure(&land);
            let (bays, at) = reserve
                .choices
                .first()
                .map_or((0, P::default()), |u| (u.bays, u.at));
            eprintln!(
                "UPLAND {seed} {} {} {} {bays} {} {}",
                turn * 90,
                reserve.max_bays,
                reserve.choices.len(),
                at.x,
                at.z
            );
        }
    }
}

pub(super) fn run(gallery: bool, explicit: bool) {
    let mut args = env::args().skip(2);
    let mut evidence = None;
    let seeds: Vec<u64> = if gallery {
        let dir = PathBuf::from(args.next().expect("--study DIR [SEEDS...]"));
        evidence = Some(Evidence::new(dir));
        let keys: Vec<_> = args.map(|s| s.parse().unwrap()).collect();
        if keys.is_empty() {
            wire::worlds::installed().to_vec()
        } else {
            keys
        }
    } else if explicit {
        args.map(|id| id.parse::<u64>().expect("full unsigned island ID"))
            .collect()
    } else {
        let first: u64 = args.next().expect("--audit FIRST COUNT").parse().unwrap();
        let count: u64 = args.next().expect("--audit FIRST COUNT").parse().unwrap();
        (0..count).map(|k| first.wrapping_add(k)).collect()
    };
    assert!(!seeds.is_empty());
    let mut shapes = vec![];
    let mut comparison = Comparison::default();
    let mut failures = vec![];
    let mut lowest = (f32::INFINITY, 0u64);
    let mut most_rejections = (0, 0u64);
    let mut chosen = [0usize; 8];
    let mut min_distance = (f32::INFINITY, 0u64);
    let mut rejected = Rejections::default();
    let mut least_bays = (usize::MAX, 0u64);
    let mut least_country = (usize::MAX, 0u64);
    let mut smallest_gap = (f32::INFINITY, 0u64);
    let mut longest = (0., 0u64);
    let mut aspect = (f32::INFINITY, f32::NEG_INFINITY);
    let mut area = (usize::MAX, 0);
    for &seed in &seeds {
        let survey = Survey::new(seed);
        let shape = Shape::of(seed, &survey.land);
        aspect = (aspect.0.min(shape.aspect), aspect.1.max(shape.aspect));
        area = (area.0.min(shape.area), area.1.max(shape.area));
        for old in &shapes {
            let (raw, aligned) = comparison.add(old, &shape);
            if let Some(e) = evidence.as_mut() {
                writeln!(e.similarity, "{}\t{seed}\t{raw:.6}\t{aligned:.6}", old.seed).unwrap();
            }
        }
        let mut coast = navigation::harbors(&survey);
        let result = trial(seed, &survey, &mut coast, None);
        // Include every bearing the unmodified survey needed. A later
        // closure or drought must not change the baseline coast table.
        if let Some(e) = evidence.as_mut() {
            e.natural(seed, &survey, &coast, &shape);
        }
        shapes.push(shape);
        let counts = match &result {
            Ok(plan) => plan.rejected,
            Err(r) => *r,
        };
        for (n, value) in rejected.iter_mut().zip(counts) {
            *n += value;
        }
        if let Some(e) = evidence.as_mut() {
            e.decision(seed, "normal", result.as_ref().map_err(|r| *r));
        }
        match result {
            Ok(p) => {
                if p.reach.bays < least_bays.0 {
                    least_bays = (p.reach.bays, seed);
                }
                if p.reach.exterior < least_country.0 {
                    least_country = (p.reach.exterior, seed);
                }
                if p.reach.gap < smallest_gap.0 {
                    smallest_gap = (p.reach.gap, seed);
                }
                if p.reach.haul > longest.0 {
                    longest = (p.reach.haul, seed);
                }
                if p.port.score < lowest.0 {
                    lowest = (p.port.score, seed);
                }
                if p.rank > most_rejections.0 {
                    most_rejections = (p.rank, seed);
                }
                if p.site.landing.len() < min_distance.0 {
                    min_distance = (p.site.landing.len(), seed);
                }
                chosen[((bearing(p.port.frame) / 45.) as usize).min(7)] += 1;
                if let Some(e) = evidence.as_mut() {
                    let closed = trial(seed, &survey, &mut coast, Some(p.port.geographic()));
                    e.decision(seed, "closed", closed.as_ref().map_err(|r| *r));
                    let drought = survey.reduce_flow(p.port.catchment);
                    let mut reranked = navigation::harbors(&drought);
                    let low = trial(seed, &drought, &mut reranked, None);
                    e.decision(seed, "low_flow", low.as_ref().map_err(|r| *r));
                }
            }
            Err(reasons) => {
                eprintln!(
                    "{seed} rejected: {} streams, {} ranked landings, {reasons:?}",
                    survey.land.rivers.len(),
                    coast.ranked.len()
                );
                failures.push(seed);
            }
        };
    }
    eprintln!(
        "{} islands, {} failures {failures:?}, weakest score {lowest:?}, last winning rank {most_rejections:?}, shortest approach {min_distance:?}, headings {chosen:?}, {comparison:?}",
        seeds.len(),
        failures.len()
    );
    eprintln!(
        "area m² {area:?}, aspect {aspect:?}, fewest bays {least_bays:?}, least connected exterior m² {least_country:?}, shortest gap m {smallest_gap:?}, longest cargo m {longest:?}, rejected {rejected:?}"
    );
    assert!(failures.is_empty(), "failed production island(s)");
}
