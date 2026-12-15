//! Optional CPU-only comparison for a changed dictionary or projection.
//! Time streaming work separately from frame submission and GPU time.
use super::*;
use std::{hint::black_box, time::Instant};

#[test]
#[ignore = "all 32 physical pages, including the off-road forest and the oak"]
fn offline_cover_decode() {
    let mut ground = Vec::new();
    let mut grass = Vec::new();
    let mut triangles = 0;
    let mut warm = Paint::default();
    terrain_mesh(7, (0, -8), &mut warm);
    for seed in 0..valley::PAGES as u64 {
        let site = wire::haven::site(seed);
        let shore = region::key(harbor::seat(0, 0)).1;
        let gate = valley::gates(seed)[0].center;
        let far = region::key(gate).1;
        let path = (shore..=far).map(|z| {
            let sample = ((z as f32 + 0.5) * region::SIZE).clamp(region::MILL_END, gate.z);
            let x = country::path(seed, sample);
            ((x / region::SIZE).floor() as i32, z)
        });
        let detours = [site.forest, site.plain, site.pond, country::OAK].map(region::key);
        for tile in path.chain(detours) {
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
