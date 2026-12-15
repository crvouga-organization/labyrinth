use super::*;
use wire::{inlet, p, region::strata::Formation};

// Reachability on edges of the natural surface from the port's exit.
// Buildings and trunks and actual loaded travel are tested in sim.
fn connected(seed: u64, vertices: &[Vertex]) -> Vec<bool> {
    let q = inlet::site(seed).exit;
    let start = (((q.z - basin::SOUTH) / region::STEP).round() as usize) * WIDTH
        + ((q.x - basin::WEST) / region::STEP).round() as usize;
    let mut seen = vec![false; vertices.len()];
    let mut queue = vec![start];
    seen[start] = true;
    while let Some(i) = queue.pop() {
        let h = vertices[i].sample.h;
        for j in [i - WIDTH, i + WIDTH, i - 1, i + 1] {
            let other = vertices[j].sample.h;
            if !seen[j] && other > harbor::SEA && (other - h).abs() <= region::STEP * 0.5 {
                seen[j] = true;
                queue.push(j);
            }
        }
    }
    seen
}

fn check(seed: u64, vertices: &[Vertex]) {
    let mut dry = 0;
    let mut connected_area = 0;
    let mut wetter = 0;
    let mut drier = 0;
    let mut runoff = 0;
    let walk = connected(seed, vertices);
    let f = Formation::for_page(seed);
    for (i, v) in vertices.iter().enumerate() {
        let q = point(i);
        let original = inlet::height(seed, q).unwrap();
        if original <= harbor::SEA && v.sample.h != original {
            // The basin reads the surveyed town after its pier joint was
            // graded. Verify that exact 1:5 transition, including the last
            // metre of feathering. All other seabed stays bit-identical.
            let d = q - inlet::site(seed).landing;
            let distance = (d.x.abs() - 2.).max(0.).hypot((d.z.abs() - 0.5).max(0.));
            assert!(
                distance < 5.,
                "seabed changed beyond the pier at {seed} {q:?}"
            );
            assert!(
                inlet::water(seed, q).is_none(),
                "riverbed changed at {seed} {q:?}"
            );
            let fill = (harbor::DECK - 0.20 * distance - original).max(0.);
            let joint = original + fill * (5. - distance).min(1.);
            assert!(
                (v.sample.h - joint).abs() < 1e-5,
                "pier grade at {seed} {q:?}"
            );
        }
        if v.sample.h <= harbor::SEA {
            assert_eq!((v.damp, v.runoff), (0, 0));
            continue;
        }
        dry += 1;
        connected_area += usize::from(walk[i]);
        wetter += usize::from(v.damp > quantize(v.sample.climate));
        drier += usize::from(v.damp < quantize(v.sample.climate));
        runoff += usize::from(v.runoff > 96);
    }
    let index = |v: wire::P| {
        ((v.z - basin::SOUTH) / 2.) as usize * WIDTH + ((v.x - basin::WEST) / 2.) as usize
    };
    for q in [
        f.gate.center,
        f.lock().gate.center,
        p(0., region::WALL_START),
    ] {
        assert!(walk[index(q)], "island {seed} no terrain route to {q:?}");
    }
    assert_eq!(vertices[index(f.gate.center)].sample.h, f.gate.base);
    assert_eq!(
        vertices[index(f.lock().gate.center)].sample.h,
        f.lock().gate.base
    );
    let rig = f.lock();
    // Check both shoulders and the approach behind the load. A level
    // shutter alone does not ensure a traveller can reach the rail.
    for dz in (-14..=-2).step_by(2) {
        for dx in [-2., 0., 2.] {
            let q = p(rig.plate.x + dx, rig.gate.center.z + dz as f32);
            assert_eq!(vertices[index(q)].sample.h, rig.gate.base, "{seed} {q:?}");
        }
    }
    let ratio = connected_area as f32 / dry as f32;
    println!(
        "island {seed} {} m² dry, {} m² reachable, {:.1}%, {runoff} concentrated drainage vertices",
        dry * 4,
        connected_area * 4,
        ratio * 100.
    );
    // Count real connected room. A promising island may also have real
    // outlying islets and cliffs unreachable by foot.
    assert!(connected_area * 4 >= 130_000);
    assert!(wetter > 500 && drier > 500 && runoff > 100);
}

#[test]
#[ignore = "explicit two-pass hydrology and full contact survey"]
fn bank_keeps_exact_vertex_bits_and_all_pages_are_repeatable() {
    let mut surfaces = std::collections::BTreeSet::new();
    let bytes = bake(seeds(), |seed, vertices| {
        check(seed, vertices);
        let mut fingerprint = blake3::Hasher::new();
        for v in vertices {
            fingerprint.update(&v.sample.h.to_le_bytes());
        }
        assert!(
            surfaces.insert(*fingerprint.finalize().as_bytes()),
            "repeated surface {seed}"
        );
    });
    assert_eq!(bytes.len(), 40 + basin::PAGE * PAGES);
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
    // The upstream island compiler takes arbitrary u64 IDs. Every later
    // bake must use that same installed input. Compare land, not headers.
    for (a, b) in [(0, 32), (1, 33)] {
        if [a, b].iter().all(|&id| wire::worlds::try_slot(id).is_ok()) {
            let changed = (0..WIDTH * ROWS)
                .filter(|&i| {
                    let q = point(i);
                    let dry = |id| inlet::height(id, q).unwrap() > harbor::SEA;
                    dry(a) != dry(b)
                })
                .count()
                * 4;
            assert!(changed >= 8000, "islands {a}/{b} differ by {changed} m²");
        }
    }
}
