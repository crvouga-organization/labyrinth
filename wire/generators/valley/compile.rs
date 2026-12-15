//! Randomized Kruskal, braided after connectivity. Use half-open cell
//! coordinates so neighbours agree on the position of every intersection.
use wire::{
    stream,
    valley::{EXITS, PAGES},
};
const NX: usize = 51;
const NZ: usize = 49;
const N: usize = NX * NZ;
fn edge(i: i16, half: i16) -> i16 {
    if i <= half {
        (i - half) * 32 - if half == 25 { 24 } else { 32 }
    } else {
        (i - half - 1) * 32 + if half == 25 { 24 } else { 32 }
    }
}
// Multi-source flood over passages, never through stone. Use the ranks
// of these distances so even a region with a long spur has five strata.
// Nothing about the path to an exit is encoded in the release.
fn strata(stone: &[[bool; 2]], sources: &[usize]) -> [i16; N] {
    use std::collections::VecDeque;
    let mut queue = VecDeque::from(sources.to_vec());
    let mut depth = [usize::MAX; N];
    for &gate in sources {
        depth[gate] = 0
    }
    while let Some(a) = queue.pop_front() {
        let d = depth[a] + 1;
        for (dir, step) in [(0, 1), (1, NX)] {
            for (b, edge) in [(a + step, a), (a.wrapping_sub(step), a.wrapping_sub(step))] {
                if b < N && !stone[edge][dir] && depth[b] == usize::MAX {
                    depth[b] = d;
                    queue.push_back(b);
                }
            }
        }
    }
    let mut ordered = depth;
    ordered.sort_unstable();
    let count = ordered.partition_point(|&n| n < usize::MAX);
    assert_eq!(count, N - 23 * 21 - 9 * 2);
    depth.map(|d| ((ordered.partition_point(|&v| v < d) * 5 / count).min(4)) as i16)
}
fn root(tree: &mut [usize], mut i: usize) -> usize {
    while tree[i] != i {
        tree[i] = tree[tree[i]];
        i = tree[i];
    }
    i
}
type Wall = [i16; 5];
struct Survey {
    bounds: [i16; 4],
    exits: [[i16; 3]; EXITS],
    layer: i16,
    walls: Vec<Wall>,
    seed: u64,
}
impl Survey {
    // Width includes 3m of overlap at both ends to close exterior corners.
    fn wall(&mut self, horizontal: bool, line: i16, a: i16, b: i16, gap: Option<(i16, i16)>) {
        let mut piece = |lo, hi| {
            let age = stream(self.seed, self.walls.len() as u64 + 71154);
            let top = 54 + 17 * self.layer + (age % 17) as i16;
            self.walls.push(if horizontal {
                [lo, line - 3, hi, line + 3, top]
            } else {
                [line - 3, lo, line + 3, hi, top]
            });
        };
        if let Some((centre, width)) = gap {
            piece(a - 3, centre - width);
            piece(centre + width, b + 3);
        } else {
            piece(a - 3, b + 3);
        }
    }
}
fn generate(seed: u64) -> Survey {
    // Place home 64–160 m off centre on each axis while keeping at least
    // nine cells of ancient work between any gate and the outer face.
    let shift = |k| {
        let bits = stream(seed, k);
        (2 + ((bits >> 1) % 4) as i16) * if bits & 1 == 0 { 1 } else { -1 }
    };
    let (dx, dz) = (shift(86931), shift(86932));
    let x = |i: usize| edge(i as i16 + dx, 25);
    let z = |j: usize| edge(j as i16 + dz, 24) - 344;
    let active = |i: usize, j: usize| {
        let a = (i as i16 + dx - 25).abs();
        let b = j as i16 + dz - 24;
        (a >= 12 || b.abs() >= 11) && !(a <= 4 && (11..13).contains(&b))
    };
    let mut sources = Vec::new();
    let mut edges = Vec::new();
    let mut tree: Vec<_> = (0..N).collect();
    let mut stone = [[true; 2]; N];
    for i in 0..NX {
        for j in 0..NZ {
            if !active(i, j) {
                continue;
            }
            let a = j * NX + i;
            if matches!(
                ((x(i) + x(i + 1)) / 2, (z(j) + z(j + 1)) / 2),
                (392, -344) | (-392, -344) | (0, -712) | (0, 88)
            ) {
                sources.push(a);
            }
            for (dir, di, dj) in [(0, 1, 0), (1, 0, 1)] {
                if i + di < NX && j + dj < NZ && active(i + di, j + dj) {
                    edges.push((stream(seed, (2 * a + dir) as u64), a, dir));
                }
            }
        }
    }
    edges.sort_unstable();
    let mut spare = Vec::new();
    for (rank, a, dir) in edges {
        let b = a + if dir == 0 { 1 } else { NX };
        let (u, v) = (root(&mut tree, a), root(&mut tree, b));
        if u != v {
            tree[u] = v;
        } else {
            spare.push((rank, a, dir));
            continue;
        }
        stone[a][dir] = false;
    }
    assert_eq!(sources.len(), 4);
    let age = strata(&stone, &sources);
    let mut loops = 0;
    for (rank, a, dir) in spare {
        // Less erosion deep in the maze keeps more blind branches intact.
        if stream(rank, 31) % 100 < (18 - 4 * age[a]) as u64 {
            stone[a][dir] = false;
            loops += 1;
        }
    }
    assert!(loops > 70);
    let layers = strata(&stone, &sources);
    for i in 0..N {
        if active(i % NX, i / NX) {
            assert_eq!(root(&mut tree, i), root(&mut tree, 0));
        }
    }
    let skip = stream(seed, 95) % 4;
    let mut plan = Survey {
        seed,
        walls: Vec::new(),
        bounds: [x(0), z(0), x(NX), z(NZ)],
        exits: [[0; 3]; EXITS],
        layer: 0,
    };
    // A break in the near-home region can bypass almost the whole maze.
    // Rank *after* erosion, including approaches from every Haven gate.
    // The narrower, permanently open breach lies in the oldest masonry.
    let mut faces: Vec<_> = (0..4)
        .filter(|&side| side != skip)
        .map(|side| {
            let width = 2 + (stream(seed, 493 + side) % 5) as i16;
            (side, width)
        })
        .collect();
    faces.sort_by_key(|&(_, width)| std::cmp::Reverse(width));
    for (slot, (side, width)) in faces.into_iter().enumerate() {
        let span = if side % 2 == 0 { NX } else { NZ };
        let cell = |k| match side {
            0 => k + NX * (NZ - 1),
            1 => NX - 1 + NX * k,
            2 => k,
            _ => NX * k,
        };
        let oldest = (2..span - 2).map(|k| layers[cell(k)]).max().unwrap();
        let minimum = if slot == EXITS - 1 { oldest } else { 2 };
        assert!(oldest >= 2, "no deep opening on face {side} of page {seed}");
        let h = stream(seed, side + 3665) as usize;
        let first = h % (span - 4) + 2;
        let k = if layers[cell(first)] >= minimum {
            first
        } else {
            (2..span - 2)
                .filter(|&k| layers[cell(k)] >= minimum)
                .min_by_key(|&k| stream(h as u64, k as u64))
                .unwrap()
        };
        let [xx, zz] = if side % 2 == 0 {
            [(x(k) + x(k + 1)) / 2, z(if side == 0 { NZ } else { 0 })]
        } else {
            [x(if side == 1 { NX } else { 0 }), (z(k) + z(k + 1)) / 2]
        };
        plan.exits[slot] = [xx, zz, width];
    }
    for j in 0..NZ {
        for i in 0..NX {
            if !active(i, j) {
                continue;
            }
            let a = j * NX + i;
            plan.layer = layers[a];
            for (horizontal, positive, inner) in [
                (false, true, i + 1 < NX && active(i + 1, j)),
                (false, false, i > 0 && active(i - 1, j)),
                (true, true, j + 1 < NZ && active(i, j + 1)),
                (true, false, j > 0 && active(i, j - 1)),
            ] {
                if inner && (!positive || !stone[a][horizontal as usize]) {
                    continue;
                }
                let (line, start, end) = if horizontal {
                    (z(j + positive as usize), x(i), x(i + 1))
                } else {
                    (x(i + positive as usize), z(j), z(j + 1))
                };
                let centre = (start + end) / 2;
                let mid = if horizontal {
                    [centre, line]
                } else {
                    [line, centre]
                };
                let gap = if let Some(gap) = plan.exits.iter().find(|e| e[..2] == mid) {
                    Some((centre, gap[2]))
                } else if !inner && matches!(mid, [376, -344] | [-376, -344] | [0, -696] | [0, 72])
                {
                    Some((centre, 4))
                } else {
                    None
                };
                plan.wall(horizontal, line, start, end, gap);
            }
        }
    }
    plan.layer = 0;
    for (a, b) in [(-152, -103), (103, 152)] {
        plan.wall(true, 9, a, b, None);
    }
    assert!(plan.walls.len() <= 2500);
    plan
}
pub fn build() {
    let mut bytes = b"MILLv002".to_vec();
    let mut push = |value: i16| bytes.extend(value.to_le_bytes());
    for seed in 0..PAGES {
        let plan = generate(seed as u64);
        for coord in plan
            .bounds
            .into_iter()
            .chain(plan.exits.into_iter().flatten())
        {
            push(coord)
        }
        push(plan.walls.len() as i16);
        for c in plan.walls.into_iter().flatten() {
            push(c)
        }
    }
    let digest = blake3::hash(&bytes);
    bytes.extend(digest.as_bytes());
    std::fs::write(std::env::args().nth(1).unwrap(), bytes).unwrap();
}
#[test]
fn all_pages_keep_their_jambs_clear() {
    for seed in 0..PAGES {
        let plan = generate(seed as u64);
        for [x, z] in plan.exits.into_iter().map(|[x, z, _]| [x, z]).chain([
            [376, -344],
            [-376, -344],
            [0, -696],
            [0, 72],
        ]) {
            assert!(
                !plan
                    .walls
                    .iter()
                    .any(|&[l, b, r, t, _]| x >= l && x <= r && z >= b && z <= t)
            );
        }
    }
}
