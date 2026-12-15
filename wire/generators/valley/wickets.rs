//! Drainage finds low sills between adjacent but poorly connected courts.
//! A broad watershed divide and a sheltered slope favour an overflow gate.
//! We only store the meeting surfaces. No solved path or state is shipped.
use super::*;
use std::collections::VecDeque;
use wire::valley::wicket::{COUNT, HALF, Wicket};

fn catchment(cells: &Plan, source: usize) -> [i32; BAYS] {
    let mut distance = [-1; BAYS];
    distance[source] = 0;
    let mut open = VecDeque::from([source]);
    while let Some(i) = open.pop_front() {
        for d in 0..4 {
            if cells[i] & (1 << d) != 0 {
                let j = step(i, d).unwrap();
                if distance[j] < 0 {
                    distance[j] = distance[i] + 1;
                    open.push_back(j);
                }
            }
        }
    }
    distance
}

fn sweep(page: u64, center: P, outward: P) -> Option<f32> {
    // A conservative bound over both leaves and every angle. The square is
    // contained in two 2 m survey cells across and one along. On the shared
    // piecewise linear triangles the extrema occur on survey vertices.
    let side = p(-outward.z, outward.x);
    let mut top = f32::NEG_INFINITY;
    let mut sill = f32::INFINITY;
    for t in [-2., 0., 2.] {
        let line = center + side * t;
        let ground = height(page, line);
        sill = sill.min(ground);
        top = top.max(ground).max(height(page, line + outward * 2.));
    }
    // The underside cannot be an alternate route for a crouched actor.
    (top - sill < 0.93).then_some((top * 100.).ceil() * 0.01 + 0.13)
}

/// Site the overflow at a second usable cut in this same retaining wall.
/// Maximise access between both watersheds, subject to the loaded
/// clearance of the rising shutter and two walkable landing pads.
pub(super) fn sluice(page: u64, f: Formation, cells: &Plan) -> wire::valley::Portal {
    let head = index(p(0., region::WALL_START - 4.)).unwrap();
    let tail = index(f.gate.center + p(0., SPAN * 0.5)).unwrap();
    let up = catchment(cells, head);
    let down = catchment(cells, tail);
    let mut fits = vec![];
    for (i, &cell) in cells.iter().enumerate() {
        if cell == 0 || upper(f, centre(i)) || court(f, centre(i)) {
            continue;
        }
        for d in 0..4 {
            let Some(j) = step(i, d) else { continue };
            if cells[j] == 0 || !upper(f, centre(j)) || !slope(page, centre(i), centre(j)) {
                continue;
            }
            let center = (centre(i) + centre(j)) * 0.5;
            if center.dist(f.lock().gate.center) < 23. {
                continue;
            }
            let outward = (centre(j) - centre(i)) * (1. / SPAN);
            let side = p(outward.z, -outward.x);
            let mut bottom = f32::INFINITY;
            let mut top = f32::NEG_INFINITY;
            // The terrain is linear inside each 2 m triangle. Test every
            // survey axis, edge and diagonal crossing of the footprint.
            let r = wire::valley::lock::DEPTH * 0.5;
            for t in [-2., -2. + r, -r, 0., r, 2. - r, 2.] {
                for n in [-r, 0., r] {
                    let y = height(page, center + side * t + outward * n);
                    bottom = bottom.min(y);
                    top = top.max(y);
                }
            }
            let base = (bottom * 100.).floor() * 0.01;
            if top - base > 1.60 {
                continue;
            }
            let saving = up[tail] - (up[j] + 1 + down[i]);
            fits.push((
                saving,
                wire::valley::Portal {
                    center,
                    outward,
                    base,
                    half_width: 2.,
                },
            ));
        }
    }
    let (saving, site) = fits
        .into_iter()
        .max_by_key(|e| e.0)
        .unwrap_or_else(|| panic!("page {page} no free spillway on retaining wall"));
    println!(
        "  second outlet on page {page} saves {} m of {}",
        saving * 8,
        up[tail] * 8
    );
    site
}

pub(super) fn fit(page: u64, f: Formation, cells: &Plan) -> [Wicket; COUNT] {
    let head = index(p(0., region::WALL_START - 4.)).unwrap();
    let tail = index(f.gate.center + p(0., SPAN * 0.5)).unwrap();
    let uphill = catchment(cells, head);
    let downhill = catchment(cells, tail);
    let mut fits = vec![];
    for (i, &cell) in cells.iter().enumerate() {
        if cell == 0 {
            continue;
        }
        for d in 0..2 {
            let Some(j) = step(i, d) else { continue };
            if cells[j] == 0
                || cell & (1 << d) != 0
                || upper(f, centre(i)) != upper(f, centre(j))
                || court(f, centre(i))
                || court(f, centre(j))
            {
                continue;
            }
            let (a, b) = if height(page, centre(i)) > height(page, centre(j)) {
                (i, j)
            } else {
                (j, i)
            };
            let high = centre(a);
            let low = centre(b);
            let fall = height(page, high) - height(page, low);
            if fall < 0.16 || !slope(page, high, low) {
                continue;
            }
            let center = (high + low) * 0.5;
            if center.dist(f.gate.center) < 11. || center.dist(centre(head)) < 9. {
                continue;
            }
            let outward = (low - high) * (1. / SPAN);
            let Some(base) = sweep(page, center, outward) else {
                continue;
            };
            // A short cut between long meanders is much more useful than a
            // gap between two courts already served by the same corridor.
            let detour = (downhill[a] - downhill[b]).min(uphill[b] - uphill[a]);
            let saved = uphill[tail] - (uphill[a] + 1 + downhill[b]);
            let bare = wire::basin::island_soil(page, center.x, center.z).unwrap();
            let score = saved as f32 * 2. + detour as f32 + fall + bare.runoff * 0.95;
            fits.push((
                score,
                Wicket {
                    center,
                    outward,
                    base,
                },
            ));
        }
    }
    fits.sort_by(|a, b| b.0.total_cmp(&a.0));
    std::array::from_fn(|_| {
        let (_, w) = *fits
            .first()
            .unwrap_or_else(|| panic!("page {page} lacks usable spillways"));
        fits.retain(|(_, other)| w.center.dist(other.center) >= 24.);
        debug_assert!(HALF * 2. < SPAN - 2.);
        w
    })
}
