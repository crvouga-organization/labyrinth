use super::*;
use wire::{P, START, haven, p, terrain};

fn nearest(q: P) -> usize {
    let col = ((q.x - basin::WEST) / region::STEP).round() as usize;
    let row = ((q.z - basin::SOUTH) / region::STEP).round() as usize;
    row * WIDTH + col
}

// A dry, two-way walk on actual triangle edges. Refine each step in the
// settlement to the half-metre surface. This measures the land before
// buildings, trunks, the local pond bed and dynamic obstructions.
fn connected(vertices: &[Vertex]) -> Vec<bool> {
    let start = nearest(START);
    let mut seen = vec![false; vertices.len()];
    seen[start] = true;
    let mut walk = vec![start];
    while let Some(i) = walk.pop() {
        let h = vertices[i].sample.h;
        for j in [i - WIDTH, i + WIDTH, i - 1, i + 1] {
            let other = vertices[j].sample.h;
            if seen[j] || other <= harbor::SEA || (other - h).abs() > 0.5 * region::STEP {
                continue;
            }
            let a = point(i);
            let b = point(j);
            if region::site(a.x, a.z) && region::site(b.x, b.z) {
                let mut last = h;
                let n = (region::STEP / terrain::SPACING) as usize;
                if !(1..=n).all(|k| {
                    let q = a + (b - a) * (k as f32 / n as f32);
                    let y = terrain::ground(q.x, q.z);
                    let rise = (y - last).abs();
                    last = y;
                    rise <= 0.5 * terrain::SPACING && y > harbor::SEA
                }) {
                    continue;
                }
            }
            seen[j] = true;
            walk.push(j);
        }
    }
    seen
}

fn check(seed: u64, vertices: &[Vertex]) {
    let walk = connected(vertices);
    let count = walk.iter().filter(|&&b| b).count();
    let mut dry = 0usize;
    let mut tidal = 0;
    let mut bias = 0.;
    let mut channels = 0;
    let mut wetter = 0;
    let mut drier = 0;
    let mut headland = 0;
    let mut beach = 0;
    for (i, v) in vertices.iter().enumerate() {
        if v.sample.h <= harbor::SEA {
            assert_eq!((v.damp, v.runoff), (0, 0));
            continue;
        }
        dry += 1;
        let q = point(i);
        if walk[i] && q.z < region::MILL_START && q.x.abs() < 80. {
            headland += usize::from(q.x > harbor::BEACON.x && q.z < harbor::BERTH.z);
            beach += usize::from(q.x < harbor::BERTH.x && v.sample.h < harbor::SEA + 1.);
        }
        tidal += usize::from(v.sample.h < harbor::SEA + 0.75);
        let delta = v.damp as f32 / 255. - v.sample.climate;
        bias += delta;
        wetter += usize::from(delta > 0.04);
        drier += usize::from(delta < -0.04);
        channels += usize::from(v.runoff >= 128);
    }
    let fraction = count as f32 / dry as f32;
    let mean = bias / dry as f32;
    let shore = |x| {
        let start = nearest(p(x, basin::SOUTH));
        let i = (start..vertices.len())
            .step_by(WIDTH)
            .find(|&i| vertices[i].sample.h > harbor::SEA)
            .unwrap();
        point(i).z
    };
    let west = (20..=58)
        .step_by(2)
        .map(|d| shore(harbor::BERTH.x - d as f32))
        .sum::<f32>()
        / 20.;
    let east = (20..=58)
        .step_by(2)
        .map(|d| shore(harbor::BERTH.x + d as f32))
        .sum::<f32>()
        / 20.;
    let depth = approach_depth(|i| vertices[i].sample.h);
    let mut grade: f32 = 0.;
    // Check the saddle below the works. Each page has its own approach
    // beyond this country, with its own clearance checks.
    for z in (region::MILL_END as i32..-156).step_by(2) {
        let x = country::trail(z as f32);
        for dx in [-4., -2., 0., 2., 4.] {
            let i = nearest(p(x + dx, z as f32));
            // Each pair of triangles shares the southwest-northeast diagonal.
            let sw = vertices[i].sample.h;
            let ne = vertices[i + WIDTH + 1].sample.h;
            for j in [i + 1, i + WIDTH] {
                let h = vertices[j].sample.h;
                grade = grade.max((sw - h).hypot(ne - h) / region::STEP);
            }
        }
    }
    let mut spur: f32 = 0.;
    for x in (country::trail(country::OAK.z) as i32..country::OAK.x as i32).step_by(2) {
        let i = nearest(p(x as f32, country::OAK.z));
        spur = spur.max((vertices[i].sample.h - vertices[i + 1].sample.h).abs() / region::STEP);
    }
    println!(
        "seed {seed}: land {} m², reachable {:.2}%, saddle {grade:.3}, spur {spur:.3}, depth {depth:.2}, west {west:.1}, east {east:.1}, tidal {tidal}, headland {headland}, beach {beach}, moisture change {mean:.3}, wetter {wetter}, drier {drier}, channels {channels}",
        dry * 4,
        fraction * 100.
    );
    assert!(fraction > 0.94, "seed {seed}: {fraction} reachable");
    assert!(mean.abs() < 0.05 && wetter > 500 && drier > 500 && channels > 100);
    assert!(
        tidal > 500 && headland > 50 && beach > 10,
        "seed {seed}: shore access"
    );
    assert!(
        west - east > 6.,
        "seed {seed}: lost the lee of the eastern cape"
    );
    assert!(grade < 0.4, "seed {seed}: saddle grade {grade}");
    assert!(spur < 0.5, "seed {seed}: oak grade {spur}");
    let site = haven::site(seed);
    for q in [
        country::OAK,
        site.farm,
        site.pond,
        site.forest,
        site.plain,
        p(0., 54.),
    ] {
        assert!(walk[nearest(q)], "seed {seed}: no dry access to {q:?}");
    }
}

struct Profile {
    land: Vec<bool>,
    peak: f32,
    outlet_z: f32,
}

fn profile(vertices: &[Vertex]) -> Profile {
    let mut peak = harbor::SEA;
    let mut outlet = (0, 0.);
    for (i, v) in vertices.iter().enumerate() {
        let q = point(i);
        if q.x.abs() > 180. {
            peak = peak.max(v.sample.h);
        }
        // The strongest channel entering the sea on the western flank.
        // In a saturated tie keep the first in survey order.
        if q.x < -180. && v.runoff > outlet.0 {
            let sea = |j: usize| vertices[j].sample.h <= harbor::SEA;
            if [i - WIDTH, i, i + WIDTH]
                .into_iter()
                .any(|j| (j - 1..=j + 1).any(sea))
            {
                outlet = (v.runoff, q.z);
            }
        }
    }
    assert!(outlet.0 > 0);
    Profile {
        land: vertices.iter().map(|v| v.sample.h > harbor::SEA).collect(),
        peak,
        outlet_z: outlet.1,
    }
}

// Compare every pair of pages. Small changes to noise alone should not
// count as independent headlands, uplands and catchments.
fn variety(profiles: &[Profile]) {
    let mut moved = Vec::new();
    for (i, a) in profiles.iter().enumerate() {
        for b in &profiles[..i] {
            let changed = a.land.iter().zip(&b.land).filter(|(a, b)| a != b).count();
            moved.push(changed as f32 * region::STEP.powi(2));
        }
    }
    moved.sort_unstable_by(f32::total_cmp);
    let span = |f: fn(&Profile) -> f32| {
        profiles.iter().map(f).fold(f32::MIN, f32::max)
            - profiles.iter().map(f).fold(f32::MAX, f32::min)
    };
    let median = moved[moved.len() / 2];
    let relief = span(|p| p.peak);
    let mouths = span(|p| p.outlet_z);
    println!(
        "changed footprint in m², minimum {}, median {median}. Peak range {relief:.1} m, western outlet range {mouths:.1} m",
        moved[0]
    );
    assert!(moved[0] >= 8_000. && median >= 20_000.);
    assert!(relief >= 9. && mouths >= 80.);
}

#[test]
fn bank_keeps_exact_vertex_bits_and_all_pages_are_repeatable() {
    let mut profiles = Vec::new();
    let bytes = bake(seeds(), |seed, vertices| {
        check(seed, vertices);
        profiles.push(profile(vertices));
    });
    variety(&profiles);
    assert_eq!(bytes.len(), 26_293_736);
    let (content, checksum) = bytes.split_at(bytes.len() - 32);
    assert_eq!(checksum, blake3::hash(content).as_bytes());
    assert!(content.starts_with(basin::FORMAT));
    let mut cursor = 8;
    for seed in seeds() {
        assert_eq!(&content[cursor..cursor + 8], &seed.to_le_bytes());
        cursor += 8;
        for i in 0..WIDTH * ROWS {
            let q = point(i);
            let h = region::source_sample(seed, q.x, q.z);
            assert_eq!(&content[cursor..cursor + 4], &h.to_le_bytes());
            cursor += 6;
        }
    }
    assert_eq!(cursor, content.len());
    assert!(bytes == bake(seeds(), |_, _| {}));
}

#[test]
fn new_source_surveys_do_not_alias_the_release_pages() {
    for seed in [
        2_137_085_957_130_917_256,
        4_079_313_425_954_814_969,
        u64::MAX,
    ] {
        let page = survey(seed);
        check(seed, &page);
        let q = p(160., -220.);
        let alias = region::source_sample(seed % PAGES as u64, q.x, q.z);
        assert_ne!(page[nearest(q)].sample.h, alias);
    }
}

#[test]
#[ignore = "extended survey of independent source seeds"]
fn unseen_islands() {
    let mut failures = Vec::new();
    let count = std::env::var("BASIN_SURVEYS").map_or(128, |s| s.parse().unwrap());
    assert!(count > 0);
    for i in 0..count {
        let seed = wire::stream(0x1ced_51a7, i);
        if std::panic::catch_unwind(|| check(seed, &survey(seed))).is_err() {
            failures.push(seed);
        }
    }
    assert!(failures.is_empty(), "broken source surveys {failures:?}");
}
