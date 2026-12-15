//! Optional CPU-only comparison for a changed dictionary or projection.
//! Time streaming work separately from frame submission and GPU time.
use super::*;
use std::{hint::black_box, time::Instant};

#[test]
#[ignore = "all installed islands, including the off-road forest and river"]
fn offline_cover_decode() {
    let mut ground = Vec::new();
    let mut grass = Vec::new();
    let mut triangles = 0;
    let mut warm = Paint::default();
    terrain_mesh(7, (0, -8), &mut warm);
    for &seed in wire::worlds::installed() {
        let site = wire::haven::site(seed);
        let mut path = vec![region::key(harbor::seat(seed, 0, 0))];
        path.extend(wire::tracks::road(seed).iter().copied().map(region::key));
        path.dedup();
        let detours = [
            site.forest,
            site.plain,
            site.pond,
            wire::inlet::site(seed).bridge,
        ]
        .map(region::key);
        for tile in path.into_iter().chain(detours) {
            let mut b = Paint::default();
            let begin = Instant::now();
            terrain_mesh(seed, tile, &mut b);
            let _ = black_box(&b);
            ground.push((begin.elapsed().as_nanos() as u64, seed, tile));
            let mut plots = [(); 4].map(|_| Paint::default());
            let begin = Instant::now();
            let rows = heights(seed, tile);
            if !submerged(seed, tile, &rows) {
                sward(&mut plots, seed, tile, 2, &rows);
            }
            let _ = black_box(&plots);
            grass.push((begin.elapsed().as_nanos() as u64, seed, tile));
            let count = plots.iter().map(|b| b.indices.len() / 3).sum::<usize>();
            assert!(
                count <= 15_000,
                "{seed} {tile:?} has {count} grass triangles"
            );
            triangles += count;
        }
    }
    println!("CPU only, dense grass triangles {triangles}");
    for (name, mut times) in [("terrain", ground), ("grass", grass)] {
        times.sort_unstable();
        let n = times.len();
        let quantile = |p: usize| times[(n - 1) * p / 100].0 as f64 / 1_000.;
        println!(
            "{name} n={n} p50_us={:.2} p95_us={:.2} p99_us={:.2} worst_ns_seed_tile={:?}",
            quantile(50),
            quantile(95),
            quantile(99),
            times.last().unwrap()
        );
    }
}
