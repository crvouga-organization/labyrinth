//! Partition connected land by the cost of carrying water to the intake.
//! The cut is measured on land before the masonry or settlement exists.
//! No corridors are carved here and no route is passed to the game.
use super::*;
use std::collections::VecDeque;

const INF: usize = usize::MAX;
const ESCARPMENT: f32 = -38.;
const MIN_SAVING: usize = 8;

// A claimed bay is not eight metres of clear floor. Budget three metres
// across for the two wall faces and body clearance. A separate survey in
// sim measures the actual reachable surface with the shortcut still shut.
const WORKING_SIDE: usize = SPAN as usize - 3;
const MIN_DISTRICT: usize = 4096_usize.div_ceil(WORKING_SIDE * WORKING_SIDE);

pub(super) struct Pair {
    pub first: usize,
    pub axis: P,
    pub recess: f32,
    pub lock: usize,
    pub head: f32,
    pub upper: Vec<u8>,
}

const CROSS_GRADE: f32 = 0.55;
fn supported(center: [f32; 2], side: [f32; 2]) -> bool {
    (side[0] - center[0]).abs() <= CROSS_GRADE * format::STEP
        && (side[1] - center[1]).abs() <= CROSS_GRADE * format::STEP
        && (side[0] - side[1]).abs() <= bays::GRADE * format::STEP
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
            if !height[j].is_finite() || (height[j] - height[i]).abs() > bays::GRADE * format::STEP
            {
                continue;
            }
            // A point can slip between water and a wall where a laden
            // traveller cannot. Reserve both shoulders and bound the
            // three longitudinal grades on each surveyed cart segment.
            let side = if i.abs_diff(j) == 1 { W } else { 1 };
            let supported = [(i - side, j - side), (i + side, j + side)]
                .into_iter()
                .all(|(a, b)| {
                    for k in [a, b] {
                        if height[k].is_nan() {
                            height[k] = sample(k);
                        }
                    }
                    supported([height[i], height[j]], [height[a], height[b]])
                });
            if supported {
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
                    let across = (h - y(a)).abs() / format::STEP;
                    !wet && h > SEA + 0.60 && along <= bays::GRADE && across <= CROSS_GRADE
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
        if up[upper_landing] == INF {
            continue;
        }
        let down = wave(j, |i| up[i] == INF && clear(i));
        if down.iter().filter(|&&v| v != INF).count() < 64 {
            continue;
        }
        // Attach isolated outlying spurs to the same side as their only
        // neighbour. Otherwise a disconnected spur could fake a second door.
        let up = wave(head, |i| down[i] == INF && clear(i));
        if up.iter().filter(|&&v| v != INF).count() < MIN_DISTRICT {
            continue;
        }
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
                // A recess makes the entrance visible but it also consumes
                // bays. Never count a path which would walk out the side
                // of the entrance or through the back of the cistern.
                let approach = |k: usize| {
                    let v = centre(k) - q;
                    (-gate.recess..0.).contains(&v.dot(gate.axis))
                        && (v.x * gate.axis.z - v.z * gate.axis.x).abs() < 12.
                };
                let low = wave(j, |k| {
                    if down[k] == INF {
                        return false;
                    }
                    let c = centre(k);
                    if c.x.abs() <= 32. && c.z >= -6. {
                        return false;
                    }
                    !approach(k)
                });
                if low[i] == INF {
                    continue;
                }
                // The entrance cut can isolate a shelf or remove part of
                // the high country. Count only the connected remainder.
                let reached = wave(head, |k| up[k] != INF && !approach(k));
                if reached[upper_landing] == INF
                    || reached.iter().filter(|&&v| v != INF).count() < MIN_DISTRICT
                {
                    continue;
                }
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

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn level_centres_cannot_bridge_a_wet_or_shear_edge() {
        let middle = [5., 5.];
        assert!(supported(middle, [4.8, 5.5]));
        assert!(!supported(middle, [4.8, f32::NEG_INFINITY]));
        assert!(!supported(middle, [5., f32::NAN]));
        // Each shoulder sample is within the cross slope, but the
        // lengthwise step between them is too steep to carry the load.
        assert!(!supported(middle, [4.35, 5.65]));
        assert!(!supported(middle, [3.8, 3.8]));
    }
}
