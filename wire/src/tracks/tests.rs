use super::*;
use crate::{inlet, valley};

#[test]
fn all_pages_meet_their_own_handoff_and_approach() {
    for &seed in crate::worlds::installed() {
        let path = road(seed);
        assert_eq!(path.first(), Some(&inlet::site(seed).exit));
        assert_eq!(path.last(), Some(&(valley::gates(seed)[0].along(-3.))));
        assert!(path.iter().all(|q| q.x.is_finite() && q.z.is_finite()));
        assert_eq!(x(seed, f32::NEG_INFINITY), path[0].x);
        assert_eq!(x(seed, f32::INFINITY), path.last().unwrap().x);
        for pair in path.windows(2) {
            let q = (pair[0] + pair[1]) * 0.5;
            assert!(distance(seed, q) < 0.0001);
            assert!((0. ..=1.).contains(&wear(seed, q)) && wear(seed, q) > 0.);
            let row = p(x(seed, q.z), q.z);
            if q.z >= path[0].z && q.z <= path.last().unwrap().z {
                assert!(distance(seed, row) < 0.0001);
            }
        }
    }
}

#[test]
fn local_lists_match_an_exhaustive_search_at_cell_seams_and_verges() {
    for &seed in crate::worlds::installed() {
        let survey = page(seed);
        let check = |q: P| {
            let mut best = REACH;
            let mut worn = 0f32;
            for &[a, b] in &survey.edges {
                let dir = (b.at - a.at).unit();
                let len = a.at.dist(b.at);
                let along = dir.dot(q - a.at).clamp(0., len);
                let d = (q - a.at - dir * along).len();
                best = best.min(d);
                let t = along / len;
                let w = a.width * (1. - t) + b.width * t;
                let u = (d / w).min(1.);
                let weight = a.pressure * (1. - t) + b.pressure * t;
                worn = worn.max(weight * (1. - 3. * u * u + 2. * u * u * u));
            }
            assert!(
                (distance(seed, q) - best).abs() < 0.0001,
                "page {seed} at {q:?}"
            );
            assert!(
                (wear(seed, q) - worn).abs() < 0.0001,
                "page {seed} at {q:?}"
            );
        };
        for z in 0..=survey.height {
            for x in 0..=survey.width {
                let q = (survey.origin + p(x as f32, z as f32)) * CELL;
                check(q);
                check(q - p(0.001, 0.001));
            }
        }
        for &[a, b] in &survey.edges {
            let dir = (b.at - a.at).unit();
            for offset in [-24., -1.2, 0., 0.39, 1.65, 23.99] {
                check(a.at + p(-dir.z, dir.x) * offset);
            }
        }
    }
}

#[test]
#[ignore = "optimized CPU lookup proxy only, no game frames"]
fn warm_tile_queries() {
    use std::{hint::black_box, time::Instant};
    let start = Instant::now();
    black_box(page(0));
    println!("bank decode {:?}", start.elapsed());
    for (label, query) in [("distance", distance as fn(u64, P) -> f32), ("wear", wear)] {
        let mut times = Vec::new();
        for k in 0..17 {
            for &seed in crate::worlds::installed() {
                let path = road(seed);
                let centre = path[path.len() * (k + 1) / 18];
                let start = Instant::now();
                for i in 0..4096 {
                    let q = centre + p((i % 64) as f32 - 32., (i / 64) as f32 - 32.) * 0.5;
                    black_box(query(seed, black_box(q)));
                }
                if k != 0 {
                    times.push(start.elapsed().as_nanos());
                }
            }
        }
        times.sort_unstable();
        let quantile = |pct| times[times.len() * pct / 100];
        println!(
            "{label} n={} × 4096, p50/p95/p99 = {}/{}/{} ns",
            times.len(),
            quantile(50),
            quantile(95),
            quantile(99)
        );
    }
}
