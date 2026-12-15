//! Partition connected land by the cost of carrying water to the intake.
//! The cut is measured on land before the masonry or settlement exists.
//! No corridors are carved here and no route is passed to the game.
use super::*;
use std::collections::VecDeque;

const INF: usize = usize::MAX;
const ESCARPMENT: f32 = -38.;
const MIN_SAVING: usize = 8;

pub(super) struct Pair {
    pub first: usize,
    pub axis: P,
    pub recess: f32,
    pub lock: usize,
    pub head: f32,
    pub upper: Vec<u8>,
}

/// Approach reach on the undisturbed survey, without entering a future
/// court from the back. Check the full path at cart resolution later.
fn exterior(page: format::Page<'_>, mask: &[bool]) -> impl Fn(P) -> usize {
    use format::{CELLS, SOUTH as S, WEST, WIDTH as W};
    let vertex = |q: P| {
        ((q.z - S) / format::STEP).round() as usize * W
            + ((q.x - WEST) / format::STEP).round() as usize
    };
    let mut dist = vec![INF; CELLS];
    let mut height = vec![f32::NAN; CELLS];
    let start = vertex(page.site().exit);
    let point = |i: usize| {
        p(
            WEST + (i % W) as f32 * format::STEP,
            S + (i / W) as f32 * format::STEP,
        )
    };
    let sample = |i: usize| {
        if i < W || i >= CELLS - W || i % W == 0 || i % W == W - 1 {
            return f32::NEG_INFINITY;
        }
        let q = point(i);
        if index(q).is_some_and(|j| mask[j]) || inside_yard(q) {
            return f32::NEG_INFINITY;
        }
        let (h, wet) = site(page, q);
        if wet || h <= SEA + 0.35 {
            f32::NEG_INFINITY
        } else {
            h
        }
    };
    let mut queue = VecDeque::from([start]);
    height[start] = sample(start);
    dist[start] = 0;
    while let Some(i) = queue.pop_front() {
        for j in [i - 1, i + 1, i - W, i + W] {
            if dist[j] != INF {
                continue;
            }
            if height[j].is_nan() {
                height[j] = sample(j);
            }
            if (height[j] - height[i]).abs() <= 0.48 * format::STEP {
                dist[j] = dist[i] + 1;
                queue.push_back(j);
            }
        }
    }
    move |q| dist[vertex(q)]
}

struct Apron {
    bay: usize,
    axis: P,
    recess: f32,
    approach: f32,
    score: f32,
}

pub(super) fn select(
    seed: u64,
    page: format::Page<'_>,
    mask: &[bool],
    thickness: &[usize],
    ground: &[f32],
) -> Result<Pair, String> {
    let y = |q| site(page, q).0;
    let clear = |i: usize| mask[i] && !inside_yard(centre(i)) && ground[i] > SEA + 0.55;
    let head = index(p(0., ESCARPMENT - 4.)).unwrap();
    let depth = wave(head, clear);
    let reach = exterior(page, mask);
    let jitter = |i: usize| ((stream(seed, i as u64) >> 40) as f32) / 16777216.;
    let mut gates = vec![];
    for i in 0..BAYS {
        if depth[i] == INF || depth[i] < 11 {
            continue;
        }
        let radial = centre(i);
        for (d, (dx, dz)) in EDGES.into_iter().enumerate() {
            if !step(i, (d + 2) % 4).is_some_and(clear) || !step(i, d).is_some_and(clear) {
                continue;
            }
            // A door looks out onto the country. The direction of entry
            // follows the bay edge; the harbor may be on any shore.
            let axis = p(dx as f32, dz as f32);
            if radial.dot(axis) > -36. {
                continue;
            }
            let side = p(-axis.z, axis.x);
            let q = radial - axis * (SPAN / 2.);
            let mut approach = INF;
            let mut recess = 0.;
            let mut grade = 0f32;
            for k in 1..=30 {
                let a = q - axis * (k as f32 * format::STEP);
                let strip = [-2., 0., 2.].into_iter().all(|dx| {
                    let pos = a + side * dx;
                    let (h, wet) = site(page, pos);
                    let along = (h - y(pos + axis * format::STEP)).abs() / format::STEP;
                    grade = grade.max(along);
                    !wet && h > SEA + 0.60 && along <= 0.48
                });
                if !strip {
                    break;
                }
                if k >= 3 && reach(a) != INF {
                    approach = reach(a) + k;
                    recess = (k as f32 * format::STEP / SPAN).ceil() * SPAN;
                    break;
                }
            }
            if approach == INF {
                continue;
            }
            // Prefer a sheltered reveal to a straight trench into a hill.
            let score = 2. * thickness[i].min(4) as f32 - 10. * grade - 0.3 * recess
                + (ground[head] - y(q)) * 0.32
                + 6. * jitter(4 * i + d);
            gates.push(Apron {
                bay: i,
                axis,
                recess,
                approach: approach as f32 * format::STEP,
                score,
            });
        }
    }
    if gates.is_empty() {
        let min = (0..BAYS)
            .filter(|&i| depth[i] != INF)
            .map(|i| centre(i).dist(page.site().exit))
            .fold(f32::INFINITY, f32::min);
        let nearby = (0..BAYS)
            .filter(|&i| depth[i] != INF)
            .filter(|&i| {
                EDGES
                    .iter()
                    .any(|&(dx, dz)| reach(centre(i) + p(dx as f32, dz as f32) * 8.) != INF)
            })
            .count();
        eprintln!(
            "DIAGNOSTIC {seed} head={:?} h={} mask={} connected={} near={} min={min}",
            centre(head),
            ground[head],
            mask[head],
            depth.iter().filter(|&&v| v != INF).count(),
            nearby
        );
    }
    let mut winning = None;
    let mut best = f32::NEG_INFINITY;
    let mut max_saving = 0;
    for j in 0..BAYS {
        if depth[j] == INF {
            continue;
        }
        let l = centre(j) + p(0., 4.);
        if !(-118. ..=-62.).contains(&l.z) || l.x.abs() > 136. {
            continue;
        }
        let upper_landing = step(j, 1).unwrap();
        if depth[upper_landing] >= depth[j] {
            continue;
        }
        if ![-8., 0., 8.].into_iter().all(|x| {
            [-12., -4., 4.]
                .into_iter()
                .all(|z| index(l + p(x, z)).is_some_and(clear))
        }) {
            continue;
        }
        let base = cm(y(l - p(0., 6.)));
        let mut fill = 0.;
        for z in (-16..=2).step_by(2) {
            for x in (-10..=10).step_by(2) {
                fill += (base - y(l + p(x as f32, z as f32))).abs();
            }
        }
        // Flood back from the intake until the sill is reached. The six
        // bays needed to turn a load and reach the plate stay downstream.
        let court = |i: usize| {
            let r = centre(i) - l;
            r.x.abs() <= SPAN && (-12. ..=-4.).contains(&r.z)
        };
        let up = wave(head, |i| depth[i] <= depth[upper_landing] && !court(i));
        if up[upper_landing] == INF || up.iter().filter(|&&v| v != INF).count() < 60 {
            continue;
        }
        let down = wave(j, |i| up[i] == INF && clear(i));
        if down.iter().filter(|&&v| v != INF).count() < 64 {
            continue;
        }
        // Attach isolated outlying spurs to the same side as their only
        // neighbour. Otherwise a disconnected spur could fake a second door.
        let up = wave(head, |i| down[i] == INF && clear(i));
        let back = up[upper_landing] + 1;
        let mut crossing = 0;
        for i in 0..BAYS {
            if down[i] == INF || court(i) {
                continue;
            }
            for k in adjacent(i).filter(|&k| up[k] != INF) {
                let at = (centre(i) + centre(k)) * 0.5;
                if at.dist(l) >= 24. {
                    crossing += 1;
                }
            }
        }
        if crossing < 3 {
            continue;
        }
        for gate in &gates {
            let i = gate.bay;
            if down[i] == INF {
                continue;
            }
            let q = centre(i) - gate.axis * (SPAN / 2.);
            if q.dist(l) < 48. || down[i] < 8 || (l - q).dot(gate.axis) < 12. {
                continue;
            }
            let extra = (down[i] + back).saturating_sub(depth[i]);
            max_saving = max_saving.max(extra);
            if extra < MIN_SAVING {
                continue;
            }
            // The pressure plant should be worth finding without putting
            // it at the end of the longest possible walk. At most a few
            // seconds of grading advantage may buy an extra bend.
            let score = gate.score + 1.4 * thickness[j].min(4) as f32
                - 6. * fill / 110.
                - 0.075 * gate.approach
                - 0.5 * depth[i] as f32
                - 0.75 * (extra as f32 - 17.).abs()
                + 4. * jitter(j);
            if score > best {
                winning = Some(Pair {
                    first: i,
                    axis: gate.axis,
                    recess: gate.recess,
                    lock: j,
                    head: base,
                    upper: up.iter().map(|&v| u8::from(v != INF)).collect(),
                });
                best = score;
            }
        }
    }
    winning.ok_or_else(|| {
        format!(
            "{} coastal approaches, at most {} m gained from independent outlet",
            gates.len(),
            max_saving * 8
        )
    })
}
