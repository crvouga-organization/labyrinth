//! Bake every wall's actual foot and how its two faces have weathered.
//! Opposite sides share the original quarry. Runoff, sun and soil contact
//! can leave radically different stonework on the two streets they face.
use lab_paint::{bedding::*, horizon};
use wire::{Block, P, basin, inlet, p, region, stream, valley, worlds};

mod archkit;
mod span;
#[cfg(test)]
mod tests;

// Ground is piecewise linear. An extremum along an axis-aligned footprint
// edge lies at an endpoint, a grid line, or x-z = k*step on a grid diagonal.
// The half-metre lines include all crossings of the coarser 2 m triangles.
fn skirt(seed: u64, r: &Block) -> f32 {
    let a = r.center - r.half;
    let b = r.center + r.half;
    let mut low = r.top - 1.5;
    fn edge(start: f32, end: f32, fixed: f32, mut height: impl FnMut(f32) -> f32) -> f32 {
        let step = wire::terrain::SPACING;
        let diagonal = fixed.rem_euclid(step);
        let mut h = height(start).min(height(end));
        for offset in [0., diagonal] {
            let mut q = ((start - offset) / step).floor() * step + step + offset;
            while q < end {
                h = h.min(height(q));
                q += step;
            }
            if diagonal == 0. {
                break;
            }
        }
        h
    }
    for x in [a.x, b.x] {
        low = low.min(edge(a.z, b.z, x, |z| region::height(seed, x, z)));
    }
    for z in [a.z, b.z] {
        low = low.min(edge(a.x, b.x, z, |x| region::height(seed, x, z)));
    }
    low - 0.24
}

fn lerp(a: [f32; 3], b: [f32; 3], t: f32) -> [f32; 3] {
    std::array::from_fn(|i| a[i] + (b[i] - a[i]) * t.clamp(0., 1.))
}

fn pigment(x: [f32; 3]) -> [u8; 3] {
    x.map(|v| (v * 128.).round().clamp(0., 255.) as u8)
}

fn screen(map: &[u8], q: P) -> f32 {
    horizon::index(q).map_or(0., |at| f32::from(map[2 * at + 1]) / 255.)
}

// Light calcite on exposed spurs, ferric red in drained ground and
// cooler, darker joints in deep irrigated cuts. Sample a neighbourhood
// of undisturbed land so a junction reads as one seam across several runs.
fn quarry(seed: u64, at: P) -> [f32; 3] {
    let mut high = 0.;
    let mut ferric = 0.;
    let mut water = 0.;
    for i in -2..=2 {
        for j in -2..=2 {
            let sample = at + p(i as f32 * 5., j as f32 * 5.);
            let h = inlet::height(seed, sample).unwrap();
            let soil = inlet::soil(seed, sample);
            high += (h - wire::harbor::SEA - 14.) / 17.;
            water += soil.moisture;
            ferric += soil.fertility * (1. - soil.flood);
        }
    }
    let chalk = lerp([0.93, 1.06, 1.28], [1.36, 1.31, 1.16], high / 25.);
    let dry = lerp(chalk, [1.46, 0.93, 0.78], (ferric / 25. - 0.34) * 2.8);
    lerp(dry, [0.88, 1.18, 1.39], (water / 25. - 0.37) * 3.7)
}

fn flank(seed: u64, sky: &[u8], a: P, u: P, n: P, pig: [f32; 3]) -> (Flank, u8) {
    let grade = [-1., 0., 1.].map(|v| {
        let q = a + u * v;
        region::height(seed, q.x, q.z)
    });
    let mut wet = 0.;
    let mut shelter = 0.;
    let mut plants = 0.;
    let mut buildup = 0.;
    for t in [-0.75, 0., 0.75] {
        let foot = a + u * t;
        // A cut receiving water from uphill discolours faster than an
        // exposed drop. Measure on the street, outside the solid core.
        let q = foot + n * 1.6;
        let soil = basin::island_soil(seed, q.x, q.z).unwrap();
        let earth = inlet::soil(seed, q);
        shelter += screen(sky, q);
        wet += 0.56 * soil.damp + 0.28 * soil.runoff + 0.16 * earth.moisture;
        plants += earth.cover;
        buildup +=
            (region::height(seed, q.x, q.z) - region::height(seed, foot.x, foot.z)).clamp(0., 0.65);
    }
    let shadow = (shelter / 3.).clamp(0., 1.);
    let retained = (wet / 3. + 0.25 * buildup / 3. + 0.17 * shadow).clamp(0., 1.);
    let seep = ((retained - 0.17) * 1.8).clamp(0., 1.);
    let moss = seep * (0.46 * shadow + 0.54 * plants / 3.);
    let cuts = lerp(pig, [0.84, 1.16, 1.31], 0.56 * seep);
    let foot = lerp(
        lerp(cuts, [1.41, 1.16, 0.88], 0.63 * (1. - seep)),
        [0.77, 1.39, 0.95],
        1.47 * moss,
    );
    let cap = lerp([1.08, 1.06, 1.03], pig, 0.22);
    // The pioneer shoot can colonise bare joints, but cover on the
    // receiving slope adds leaf litter and seed stock to the fissure.
    let vigor = seep * (0.75 + 0.25 * (plants / 3.).clamp(0., 1.));
    (
        Flank {
            grade,
            cuts: pigment(cuts),
            foot: pigment(foot),
            cap: pigment(cap),
            seep: (seep * 255.).round() as u8,
        },
        (vigor * 255.).round() as u8,
    )
}

fn ashlar() -> &'static [Treatment] {
    static BANK: std::sync::OnceLock<Vec<Treatment>> = std::sync::OnceLock::new();
    BANK.get_or_init(|| {
        let bytes = wire::content::read(
            "ashlar",
            include_bytes!("../../../content/current/ashlar.pack"),
            b"MILLa001",
            ASHLAR_LIMIT,
        )
        .expect("check ashlar.pack");
        decode_ashlar(&bytes).expect("validate ashlar.pack")
    })
}

fn profile(seed: u64, r: &Block, sky: &[u8]) -> Fit {
    let (u, n, d) = axes(r);
    let bed = quarry(seed, r.center);
    let flanks =
        [-1., 1.].map(|side| flank(seed, sky, r.center + n * (d * side), u, n * side, bed));
    let id = u64::from(r.center.x.to_bits()) << 32 | u64::from(r.center.z.to_bits());
    let class = [5., 9., 16.].partition_point(|&len| len < 2. * r.half.x.max(r.half.z));
    let treatment = (class * 32 + (stream(seed, id) as usize & 31)) as u8;
    let locks = valley::lock::site(seed);
    let jamb = valley::gates(seed)
        .iter()
        .chain([&locks.gate, &locks.shortcut])
        .any(|g| abutment(g, r).is_some());
    let growth = if jamb {
        0
    } else {
        // The downhill face can be dry even when the uphill face is wet.
        let ivy = ivy_side(&ashlar()[treatment as usize].0).unwrap();
        flanks[ivy].1
    };
    Fit {
        foot: skirt(seed, r),
        sides: flanks.map(|(side, _)| side),
        treatment,
        growth,
    }
}

fn sky_bank() -> std::borrow::Cow<'static, [u8]> {
    wire::content::read(
        "daylight",
        include_bytes!("../../../content/current/daylight.pack"),
        horizon::FORMAT,
        13_107_240,
    )
    .expect("check daylight.pack")
}

pub fn bake() -> Vec<u8> {
    let sky = sky_bank();
    let mut data = vec![0; table()];
    bincode::serialize_into(&mut data, &archkit::inventory()).unwrap();
    let mut count = 0;
    let mut low = u8::MAX;
    let mut high = 0;
    let mut kinds = std::collections::BTreeSet::new();
    assert_eq!(sky.len(), worlds::installed().len() * horizon::BYTES);
    for (i, &seed) in worlds::installed().iter().enumerate() {
        let cloud = &sky[i * horizon::BYTES..(i + 1) * horizon::BYTES];
        let at = data.len() as u32;
        data[4 * i..4 * i + 4].copy_from_slice(&at.to_le_bytes());
        let mut page: Vec<_> = valley::walls(seed)
            .iter()
            .map(|r| {
                let f = profile(seed, r, cloud);
                assert!(f.foot < r.top - COPING);
                for side in f.sides {
                    assert!(side.grade.iter().all(|&y| y >= f.foot + 0.235));
                    low = low.min(side.seep);
                    high = high.max(side.seep);
                    kinds.insert(side.cuts);
                }
                f
            })
            .collect();
        let arches = span::fit(seed, &mut page);
        eprintln!("ribs {seed} {} in {} runs", arches.len(), page.len());
        let triangles: usize = page
            .iter()
            .map(|f| {
                let near = &ashlar()[f.treatment as usize].0;
                near.iter()
                    .filter(|face| face.3 <= f.growth)
                    .map(|face| if face.4[2] == face.4[3] { 1 } else { 2 })
                    .sum::<usize>()
            })
            .sum();
        let budget: usize = valley::walls(seed)
            .iter()
            .map(|wall| {
                if wall.half.x.max(wall.half.z) > 8. {
                    224
                } else {
                    168
                }
            })
            .sum();
        assert!(
            triangles <= budget,
            "{seed}: {triangles} near triangles exceeds {budget}"
        );
        count += page.len();
        let page = Page {
            seed,
            courses: page,
            arches,
        };
        bincode::serialize_into(&mut data, &page).unwrap();
        let end = data.len() as u32;
        data[4 * i + 4..4 * i + 8].copy_from_slice(&end.to_le_bytes());
        assert_eq!(read(&data, seed).unwrap(), page);
    }
    arches::forms(&data).expect("arch models");
    let mut out = MAGIC.to_vec();
    out.extend(data);
    out.extend(blake3::hash(&out).as_bytes());
    assert!(out.len() <= LIMIT);
    eprintln!(
        "bedding: {count} surveyed runs, moisture {low}..{high}, {} stone tones, {} bytes",
        kinds.len(),
        out.len()
    );
    out
}

#[test]
fn corners_rotate_and_wetness_responds_to_light_without_moving_the_foundation() {
    let (bright, dark) = (vec![0; horizon::BYTES], vec![255; horizon::BYTES]);
    for &seed in worlds::installed() {
        let mut changed = false;
        for r in valley::walls(seed).iter().step_by(37) {
            let exposed = profile(seed, r, &bright);
            let hidden = profile(seed, r, &dark);
            assert_eq!(exposed.foot, hidden.foot);
            for (a, b) in exposed.sides.into_iter().zip(hidden.sides) {
                assert_eq!(a.grade, b.grade);
                assert!(b.seep >= a.seep);
                changed |= b.seep > a.seep;
            }
        }
        assert!(changed, "no light response on {seed}");
    }
}

#[test]
fn tilted_short_long_and_rotated_footings() {
    for &seed in worlds::installed() {
        for (x, z, half) in [
            (-0.4, -18.6, p(1.5, 0.5)),
            (24., -29., p(1.4, 3.2)),
            (48.35, -115.4, p(5.1, 0.7)),
            (-118., -58.2, p(1.9, 13.)),
        ] {
            let r = Block {
                center: p(x, z),
                half,
                top: region::height(seed, x, z) + 7.,
            };
            let y = skirt(seed, &r);
            for t in -100..=100 {
                let u = t as f32 / 100.;
                for (x, z) in [(u, -1.), (u, 1.), (1., u), (-1., u)] {
                    assert!(
                        y + 0.235
                            <= region::height(
                                seed,
                                r.center.x + half.x * x,
                                r.center.z + half.z * z
                            )
                    );
                }
            }
        }
    }
}
