//! Only the input driver knows its planned route. Neither the compiled map
//! nor the inhabitants contain a solution. Walk the openings of the current
//! release, testing collisions, slopes and the returning load in the sim.
use std::collections::VecDeque;
use wire::{
    Layout, P, country, p, region,
    valley::{self, grid},
    village,
};

fn passage(seed: u64, returning: bool) -> Vec<P> {
    let plan = valley::bays(seed);
    let locks = valley::lock::site(seed);
    let spur = locks.shortcut;
    let shortcut = [
        spur.center + spur.outward * 4.,
        spur.center - spur.outward * 4.,
    ]
    .map(|q| grid::index(q).unwrap());
    let start = grid::index(valley::gates(seed)[0].center + p(0., 4.)).unwrap();
    let end = grid::index(p(0., region::WALL_START - 4.)).unwrap();
    let (start, end) = if returning {
        (end, start)
    } else {
        (start, end)
    };
    let openings = valley::wicket::sites(seed).map(|w| {
        let d = w.outward * (0.5 * grid::SPAN);
        (
            grid::index(w.center - d).unwrap(),
            grid::index(w.center + d).unwrap(),
        )
    });
    let mut via = [usize::MAX; grid::BAYS];
    via[start] = start;
    let mut open = VecDeque::from([start]);
    while let Some(i) = open.pop_front() {
        if i == end {
            break;
        }
        let halls = (0..4)
            .filter(|d| plan[i] & (1 << d) != 0)
            .map(|d| grid::step(i, d).expect("open edge leaves survey"));
        let leaves = openings
            .iter()
            .filter(|(a, _)| returning && *a == i)
            .map(|&(_, b)| b);
        let outlet = (returning && i == shortcut[0]).then_some(shortcut[1]);
        for j in halls.chain(leaves).chain(outlet) {
            // Allow the carrier enough swept space on a return through
            // the same court. The parked sled can actually strip the grip.
            let a = grid::centre(i);
            let b = grid::centre(j);
            let d = (b - a).unit();
            let parked = locks.plate + p(0., valley::lock::STOP);
            let nearest = a + d * (parked - a).dot(d).clamp(0., grid::SPAN);
            if nearest.dist(parked) < valley::lock::ROLL + harbor::RADIUS + 0.26 {
                continue;
            }
            if via[j] == usize::MAX {
                via[j] = i;
                open.push_back(j);
            }
        }
    }
    assert_ne!(
        via[end],
        usize::MAX,
        "{seed}: no continuous passage to the waterworks"
    );
    let mut i = end;
    let mut corners = vec![grid::centre(i)];
    let mut last = p(0., 0.);
    while i != start {
        let next = via[i];
        let delta = grid::centre(next) - grid::centre(i);
        if (delta != last || grid::centre(i) == locks.gate.center - p(0., 4.)) && i != end {
            corners.push(grid::centre(i));
        }
        last = delta;
        i = next;
    }
    corners.push(grid::centre(start));
    corners.reverse();
    corners
}
use wire::harbor;

pub fn route(map: &Layout) -> Vec<P> {
    journey(map, false)
}

/// Plan a new way home using pressure from the uphill side. It is up to
/// real contacts to open a leaf. No branch in the game knows this route.
pub fn return_route(map: &Layout) -> Vec<P> {
    journey(map, true)
}

fn journey(map: &Layout, returning: bool) -> Vec<P> {
    let mut path = vec![
        village(-1.4, -16.5),
        village(0., -9.),
        village(0., 1.),
        village(0., 6.5),
    ];
    let gate = valley::gates(map.seed)[0].center;
    let mut z = -326.;
    while z < gate.z - 5. {
        path.push(p(country::path(map.seed, z), z));
        z += 8.;
    }
    path.push(gate - p(0., 3.));
    let mut within = passage(map.seed, returning);
    if returning {
        within.reverse();
    }
    path.extend(within);
    path.extend([
        p(0., -27.),
        p(0., -12.),
        p(0., 6.),
        p(0., 14.5),
        p(map.bend, 14.5),
        p(map.bend, 21.5),
        p(0., 21.5),
        p(0., 27.),
    ]);
    if returning {
        path.reverse();
    }
    path
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn every_corner_links_open_bays_in_both_directions() {
        let mut signatures = std::collections::HashSet::new();
        for seed in 0..valley::PAGES as u64 {
            let path = passage(seed, false);
            let corners: Vec<_> = path.iter().map(|&q| grid::index(q).unwrap()).collect();
            assert!(signatures.insert(corners), "repeated walk on page {seed}");
            for pair in path.windows(2) {
                let [a, b] = [pair[0], pair[1]];
                assert!(a.x == b.x || a.z == b.z);
                assert!(
                    !valley::blocked(seed, a, b, [valley::LIFT; valley::DRIVES], 1.75),
                    "{seed}: {a:?} to {b:?}"
                );
            }
        }
    }
}
