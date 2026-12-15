//! Bake a toroidal weather map. Coherent broad weather, then cellular lobes,
//! torn edges and attenuation through the up-sun side of each cloud.
#[path = "../tile.rs"]
mod tile;
const N: usize = 512;

fn sample(seed: u64, x: f32, y: f32, n: i32) -> f32 {
    let (u, v) = (x * n as f32, y * n as f32);
    let (i, j) = (u.floor() as i32, v.floor() as i32);
    let cell = |a: i32, b: i32| {
        let k = (i + a).rem_euclid(n) + n * (j + b).rem_euclid(n);
        wire::stream(seed, n as u64 * 65536 + k as u64)
    };
    let f = u - i as f32;
    let g = v - j as f32;
    if n < 12 {
        let s = |t: f32| t * t * (3. - 2. * t);
        let row = |b| {
            ((cell(0, b) >> 48) as f32 * (1. - s(f)) + (cell(1, b) >> 48) as f32 * s(f)) / 65536.
        };
        return row(0) * (1. - s(g)) + row(1) * s(g);
    }
    let mut closest = 2f32;
    for b in -1..=1 {
        for a in -1..=1 {
            let hash = cell(a, b);
            let jitter = |h: u64| 0.08 + 0.84 * (h & 65535) as f32 / 65536.;
            let dx = a as f32 + jitter(hash) - f;
            let dy = b as f32 + jitter(hash >> 16) - g;
            closest = closest.min(dx * dx + dy * dy);
        }
    }
    1. - closest.sqrt()
}

fn field(seed: u64, x: f32, y: f32) -> f32 {
    let px = x + 0.05 * sample(seed, x, y, 7);
    let py = y + 0.045 * sample(seed ^ 791, x, y, 9);
    let mut h = 0.;
    for (n, weight) in [
        (4, 0.33),
        (8, 0.19),
        (13, 0.22),
        (28, 0.12),
        (57, 0.076),
        (113, 0.042),
        (201, 0.02),
    ] {
        h += weight * sample(seed, px, py, n);
    }
    h
}

fn bake(seed: u64, cover: usize) -> Vec<[u8; 2]> {
    assert!((15..=72).contains(&cover));
    let vapor: Vec<_> = (0..N * N)
        .map(|i| field(seed, (i % N) as f32 / N as f32, (i / N) as f32 / N as f32))
        .collect();
    let mut sorted = vapor.clone();
    let level = *sorted
        .select_nth_unstable_by(vapor.len() * (100 - cover) / 100, f32::total_cmp)
        .1;
    let byte = |v: f32| (v * 255. + 0.5).clamp(0., 255.) as u8;
    vapor
        .iter()
        .enumerate()
        .map(|(i, &h)| {
            // March across the cloud top toward the district light (-8,13,5).
            let upwind = |k: usize| vapor[(i % N + N - k) % N + ((i / N + k * 5 / 8) % N) * N];
            let mut shade = 0.;
            for k in [2, 5, 10, 18, 28] {
                shade += (upwind(k) - level - 0.003 * k as f32).clamp(0., 0.16);
            }
            let rim = 0.4 * (h - upwind(2)) + 0.32 * (h - upwind(5)) + 0.28 * (h - upwind(10));
            [
                byte(0.5 + 2.5 * (h - level)),
                byte(0.8 - 1.4 * shade + 5.9 * rim),
            ]
        })
        .collect()
}

pub fn build() {
    let mut args = std::env::args().skip(1);
    let path = args
        .next()
        .expect("usage: cumulus OUTPUT SEED COVER_PERCENT");
    let seed = args.next().unwrap().parse().unwrap();
    let cover = args.next().unwrap().parse().unwrap();
    let field = bake(seed, cover);
    let measured = field.iter().filter(|p| p[0] >= 128).count() * 100 / field.len();
    assert!(measured.abs_diff(cover) <= 1 && field.iter().any(|p| p[1] < 100));
    std::fs::write(path, tile::mip_chain(b"MILLc001", field)).unwrap();
}

#[test]
fn wraps_and_seed_changes_the_front() {
    for (x, y) in [(0.25, 0.75), (0.75, 0.125)] {
        assert!((field(913, x, y) - field(913, x - 1., y + 1.)).abs() < 0.0001);
        assert_ne!(field(913, x, y), field(914, x, y));
    }
}
