//! Keep both ends of every changing depth cell. Adjacent rows share their
//! indices, even where the next constant-depth run spans several kilometres.
use super::tide::*;
use std::ops::Range;
use wire::{
    basin,
    harbor::{HALF, berth, boat},
    p, region,
};

fn axis(lo: f32, hi: f32, near: impl Fn(f32) -> bool) -> Vec<i16> {
    (lo as i16..=hi as i16)
        .filter(|&x| x % region::STEP as i16 == 0 || near(x as f32))
        .collect()
}

fn shoal(seed: u64, x: i16, z: i16) -> u8 {
    let depth = region::sea_depth(seed, p(x as f32, z as f32));
    assert!(depth.is_finite());
    // Shoaling is an optical property. Keep the exact 4.5 m scale in the
    // breaker zone (<1.4 m), then attenuate bottom light to zero at 2.8 m.
    // The survey still supplies the full draft to the hull and swimmers.
    let transmission = 1. - ((depth - 1.4) / 1.4).clamp(0., 1.);
    (255. * (1. - depth / 4.5) * transmission).round() as u8
}

// Sweep the two fronts in increasing x. Break ties on the southern
// edge first, preserving the southwest-to-northeast contact diagonal.
fn join(sea: &mut Tide, south: Range<usize>, north: Range<usize>) {
    let (mut a, mut b) = (south.start, north.start);
    let last_a = south.end - 1;
    let last_b = north.end - 1;
    let count = south.len() + north.len() - 2;
    let mut bits = vec![0u8; count.div_ceil(8)];
    for i in 0..count {
        let advance_a =
            b == last_b || (a < last_a && sea.vertices[a + 1].0 <= sea.vertices[b + 1].0);
        let next = if advance_a { a + 1 } else { b + 1 };
        let face = [a, next, b];
        if advance_a {
            bits[i / 8] |= 1 << (i % 8);
        }

        // A wave cannot be resolved beyond its sampling limit. Keep the
        // smallest amplitude of all incident faces on the shared vertex.
        let west = sea.vertices[a].0.min(sea.vertices[b].0);
        let width = sea.vertices[next].0 - west;
        let span = width.max(sea.vertices[b].1 - sea.vertices[a].1);
        let weight = match span {
            1 => 255,
            2 => 128,
            _ => 0,
        };
        for i in face {
            sea.vertices[i].3 = sea.vertices[i].3.min(weight);
        }
        if advance_a { a += 1 } else { b += 1 }
    }
    sea.strips.push((north.len() as u16, bits));
}

pub fn survey(seed: u64) -> Tide {
    // The solver and hull always get full resolution. If a long tidal
    // boundary consumes the budget, the outer wake uses the same sampling
    // as the rest of the coast. Never decimate the shoreline itself.
    let mut tide = sample(seed, 2. * region::STEP);
    if tide.vertices.len() > VERTICES {
        tide = sample(seed, region::STEP * 0.5);
    }
    if tide.vertices.len() > VERTICES {
        tide = sample(seed, 0.);
    }
    check(&tide);
    tide
}

fn sample(seed: u64, margin: f32) -> Tide {
    // Resolve the whole swept hull and its wake at one metre. Running
    // this lattice up the full pier also oversamples unrelated capes on
    // the far side of a large island. The coast uses the collision grid.
    let end = berth(seed);
    let near_x = |x: f32| (x - end.x).abs() <= HALF.x + margin;
    let channel = boat(seed, 0).z - HALF.z - region::STEP..=end.z + HALF.z + region::STEP;
    let xs = axis(basin::WEST, basin::EAST, near_x);
    let zs = axis(basin::SOUTH, basin::NORTH, |z| channel.contains(&z));
    let depths = zs
        .iter()
        .map(|&z| xs.iter().map(|&x| shoal(seed, x, z)).collect::<Vec<_>>())
        .collect::<Vec<_>>();
    let mut sea = Tide::default();
    sea.vertices
        .extend([(-EXTENT, -EXTENT, 0, 0), (EXTENT, -EXTENT, 0, 0)]);
    let mut last = 0..2;
    for (j, &z) in zs.iter().enumerate() {
        let from = sea.vertices.len();
        sea.vertices.push((-EXTENT, z, 0, 0));
        for (i, &x) in xs.iter().enumerate() {
            let value = depths[j][i];
            let berth = near_x(x as f32) && channel.contains(&(z as f32));
            let edge = i == 0 || i + 1 == xs.len() || j == 0 || j + 1 == zs.len();
            assert!(
                !edge || value == 0,
                "sea shelf reaches the edge at {seed} ({x}, {z})"
            );
            let coast = (j.saturating_sub(1)..=(j + 1).min(zs.len() - 1)).any(|r| {
                depths[r][i.saturating_sub(1)..=(i + 1).min(xs.len() - 1)]
                    .iter()
                    .any(|&d| d != value)
            });
            if berth || coast {
                sea.vertices.push((x, z, value, 255));
            }
        }
        // No hull, no depth transition in this row or either neighbour.
        // Bridge deep water directly. Retain the two rows bracketing
        // each shoal so a sparse strip can only interpolate zeroes.
        if sea.vertices.len() == from + 1 {
            sea.vertices.pop();
            continue;
        }
        sea.vertices.push((EXTENT, z, 0, 0));
        let row = from..sea.vertices.len();
        join(&mut sea, last, row.clone());
        last = row;
    }
    // Two pairs of outer corners carry the water past the moving sky shell.
    let end = sea.vertices.len();
    sea.vertices
        .extend([(-EXTENT, EXTENT, 0, 0), (EXTENT, EXTENT, 0, 0)]);
    join(&mut sea, last, end..end + 2);
    sea
}

fn check(sea: &Tide) {
    let indices = sea.index_buffer().unwrap_or_else(|| {
        panic!(
            "invalid sea page with {} vertices, limit {VERTICES}",
            sea.vertices.len()
        )
    });
    let mut twice_area = 0i64;
    for face in indices.chunks_exact(3) {
        let [(x, z), (x1, z1), (x2, z2)] = [0, 1, 2].map(|j| {
            let (x, z, _, _) = sea.vertices[face[j] as usize];
            (i64::from(x), i64::from(z))
        });
        let area = (x1 - x) * (z2 - z) - (z1 - z) * (x2 - x);
        assert!(area > 0, "degenerate or reversed sea triangle");
        // Long spans may never drag a breaker offshore or turn a
        // five-metre wave into a hundred-metre stripe.
        if x.max(x1).max(x2) - x.min(x1).min(x2) > region::STEP as i64
            || z2 - z > region::STEP as i64
        {
            let depth = sea.vertices[face[0] as usize].2;
            assert!(face.iter().all(|&i| {
                let (_, _, d, amplitude) = sea.vertices[i as usize];
                d == depth && amplitude == 0
            }));
        }
        twice_area += area;
    }
    assert_eq!(twice_area, 8 * i64::from(EXTENT).pow(2));
    assert!(sea.vertices.len() * 40 + indices.len() * 4 < 1_150_000);
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::collections::HashSet;
    use wire::harbor::SEA;

    #[test]
    fn every_page_meets_the_survey_and_has_no_internal_edge() {
        let mut layouts = HashSet::new();
        for &seed in wire::worlds::installed() {
            let sea = survey(seed);
            let bytes = bincode::serialize(&sea).unwrap();
            assert!(layouts.insert(blake3::hash(&bytes)));
            let read: Tide = bincode::deserialize(&bytes).unwrap();
            let mesh = read.paint().unwrap();
            for (i, &(x, z, d, _)) in read.vertices.iter().enumerate() {
                assert_eq!(shoal(seed, x, z), d);
                assert_eq!(mesh.points[i], [x as f32, SEA, -(z as f32)]);
                assert_eq!(mesh.colors[i][3], 2.);
            }
            // Each shared edge has exactly one opposite winding. The
            // remaining perimeter may only lie beyond the sky shell.
            let mut edges = HashSet::new();
            for face in mesh.indices.chunks_exact(3) {
                for i in 0..3 {
                    let (a, b) = (face[i], face[(i + 1) % 3]);
                    if !edges.remove(&(b, a)) {
                        assert!(edges.insert((a, b)));
                    }
                }
            }
            for (a, b) in edges {
                let (x, z, _, _) = read.vertices[a as usize];
                let (u, v, _, _) = read.vertices[b as usize];
                assert!((x == u && x.abs() == EXTENT) || (z == v && z.abs() == EXTENT));
            }
            for q in [boat(seed, 0), berth(seed)] {
                assert!(read.vertices.iter().any(|&(x, z, _, amplitude)| {
                    q.dist(p(x as f32, z as f32)) <= 0.71 && amplitude == 255
                }));
            }
        }
    }

    #[test]
    fn unsupported_seed_and_damaged_strips() {
        let mut bank = Vec::new();
        let ids = wire::worlds::installed();
        for i in 0..ids.len() {
            bank.extend(1u32.to_le_bytes());
            bank.push(i as u8);
        }
        for (i, &seed) in ids.iter().enumerate() {
            assert_eq!(select(&bank, seed), Some(&[i as u8][..]));
        }
        let absent = (0..=ids.len() as u64)
            .find(|s| wire::worlds::try_slot(*s).is_err())
            .unwrap();
        assert!(select(&bank, absent).is_none());
        bank.push(0);
        assert!(select(&bank, ids[0]).is_none());
        bank.truncate(bank.len() - 2);
        assert!(select(&bank, ids[0]).is_none());
        let mut sea = survey(ids[0]);
        sea.strips[0].1[0] ^= 1;
        assert!(sea.paint().is_none());
    }
}
