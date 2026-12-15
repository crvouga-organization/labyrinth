//! A connected, braided plan cut into the exposed beds. Growing Tree
//! chooses a mixture of peripheral and recent cells. Every open seam must
//! admit a walker on the survey. No reserved solution corridor.
//! https://weblog.jamisbuck.org/2011/1/27/maze-generation-growing-tree-algorithm.html
use wire::{
    P, harbor, p,
    region::{self, strata::Formation},
    stream,
    valley::grid::*,
};

type Plan = [u8; BAYS];
mod shelter;
mod wickets;
type Stone = [i16; 5];
fn height(page: u64, q: P) -> f32 {
    region::height(page, q.x, q.z)
}

/// The watershed cut was chosen before the settlement was built.
fn upper(f: Formation, q: P) -> bool {
    f.upper[index(q).unwrap()] != 0
}
fn court(f: Formation, q: P) -> bool {
    let r = q - f.lock().gate.center;
    r.x.abs() <= SPAN && (-12. ..=-4.).contains(&r.z)
}
fn address(seed: u64, f: Formation, i: usize) -> bool {
    let q = centre(i);
    if inside_yard(q) || f.zones[i] == 0 {
        return false;
    }
    // Expose the foot of the portal. No authored path to the harbor.
    // The cut is never wider than required for turning the crate.
    let (along, side) = f.gate.offset(q);
    if (-f.recess..0.).contains(&along) && side < 12. {
        return false;
    }
    let town = q - wire::inlet::site(seed).origin;
    assert!(
        (town.x.abs() - wire::inlet::HALF.x - 4.)
            .max(0.)
            .hypot((town.z.abs() - wire::inlet::HALF.z - 4.).max(0.))
            >= 89.999
    );
    height(seed, q) > harbor::SEA + 0.30
}

fn slope(seed: u64, a: P, b: P) -> bool {
    let dir = (b - a).unit();
    let normal = p(-dir.z, dir.x);
    for dx in [-0.85, 0., 0.85] {
        let from = a + normal * dx;
        let mut last = height(seed, from);
        for j in 1..=8 {
            let q = from + dir * j as f32;
            let h = height(seed, q);
            if (h - last).abs() > 0.61 || h < harbor::SEA + 0.5 {
                return false;
            }
            last = h;
        }
    }
    true
}

fn carve(cells: &mut Plan, i: usize, d: usize) {
    let j = step(i, d).unwrap();
    cells[i] |= ACTIVE | 1 << d;
    cells[j] |= ACTIVE | 1 << ((d + 2) % 4);
}

fn grow(page: u64, f: Formation) -> Option<Plan> {
    let first = index(f.gate.along(SPAN * 0.5)).unwrap();
    let intake = index(p(0., region::WALL_START - 4.)).unwrap();
    let mut graph = [0_u8; BAYS];
    let mut cells = [0_u8; BAYS];
    let inside: [bool; BAYS] = std::array::from_fn(|i| address(page, f, i));
    for i in 0..BAYS {
        if !inside[i] {
            continue;
        }
        for d in 0..2 {
            if let Some(j) = step(i, d)
                && inside[j]
                && slope(page, centre(i), centre(j))
                && (upper(f, centre(i)) == upper(f, centre(j))
                    || (centre(i) + centre(j)) * 0.5 == f.lock().gate.center)
            {
                carve(&mut graph, i, d);
            }
        }
    }
    let mut key = stream(page, 0x5752);
    let winding = 30 + key % 48;
    let mut pick = |n: usize| {
        key = stream(key, 379);
        (key % n as u64) as usize
    };
    let mut frontier = vec![first];
    cells[first] = ACTIVE;
    while !frontier.is_empty() {
        let k = if pick(100) < winding as usize {
            frontier.len() - 1
        } else {
            pick(frontier.len())
        };
        let i = frontier[k];
        let mut exits = [0usize; 4];
        let mut n = 0;
        for d in 0..4 {
            if graph[i] & (1 << d) != 0 && cells[step(i, d).unwrap()] == 0 {
                exits[n] = d;
                n += 1;
            }
        }
        if n == 0 {
            frontier.swap_remove(k);
        } else {
            let d = exits[pick(n)];
            carve(&mut cells, i, d);
            frontier.push(step(i, d).unwrap());
        }
    }
    if cells[intake] == 0 {
        eprintln!(
            "island {page}: high pass and waterworks are disconnected ({} bays reached)",
            cells.iter().filter(|&&c| c != 0).count()
        );
        return None;
    }
    // Breaches form most often at wet, low joints and in blind alleys.
    // They are independent of the trip to the cistern.
    for i in 0..BAYS {
        if cells[i] == 0 {
            continue;
        }
        let q = centre(i);
        let soil = wire::basin::island_soil(page, q.x, q.z).unwrap();
        let pressure = (6. + soil.runoff * 18. + soil.damp * 12.) as usize;
        for d in 0..2 {
            let blind = (cells[i] & 15).count_ones() == 1;
            if graph[i] & (1 << d) != 0
                && cells[i] & (1 << d) == 0
                && ((court(f, q) && court(f, centre(step(i, d).unwrap())))
                    || pick(100) < pressure + if blind { 11 } else { 0 })
            {
                carve(&mut cells, i, d);
            }
        }
    }
    Some(cells)
}

fn word(v: f32) -> i16 {
    assert!(v.is_finite() && v.abs() < 327.6);
    (v * 100.).round() as i16
}

fn courses(
    page: u64,
    f: Formation,
    cells: &Plan,
    escapes: &[wire::valley::wicket::Wicket],
    bypass: wire::valley::Portal,
) -> Vec<Stone> {
    let mut out = vec![];
    let gate = f.gate;
    let shelter = shelter::Shelter::survey(cells);
    let landing = p(0., region::WALL_START);
    for (i, &open) in cells.iter().enumerate() {
        // Erosion sometimes removes every buildable bay on one side of
        // the central court. Its exposed foundation still has a wall.
        // A steep bank, thicket or empty future district is never a seal.
        let yard = inside_yard(centre(i));
        if open == 0 && !yard {
            continue;
        }
        for (d, (dx, dz)) in EDGES.into_iter().enumerate() {
            if yard && step(i, d).is_some_and(|n| cells[n] != 0 || inside_yard(centre(n))) {
                continue;
            }
            let neighbour = step(i, d).filter(|&n| cells[n] != 0);
            if neighbour.is_some_and(|j| j < i) {
                continue;
            }
            let axis = p(dx as f32, dz as f32);
            let tangent = p(axis.z, -axis.x);
            let cross = centre(i) + axis * (SPAN * 0.5);
            let shutter = [f.lock().gate, bypass]
                .into_iter()
                .find(|s| s.center == cross);
            if open & (1 << d) != 0 && shutter.is_none() {
                continue;
            }
            let sill = cross == gate.center;
            let cut = cross == landing;
            let wicket = escapes.iter().any(|w| w.center == cross);
            let noise = stream(page, 4193 + 4 * i as u64 + d as u64);
            let phase =
                (stream(page, 0x6265_6473) >> 40) as f32 * (std::f32::consts::TAU / 16777216.);
            let bed = (0.05 * cross.x + 0.031 * cross.z + phase).sin();
            let outer = neighbour.is_none();
            let thick = if wicket {
                wire::valley::wicket::JAMB
            } else if sill || cut || shutter.is_some() {
                1.03
            } else if outer {
                1.15 + 0.16 * bed
            } else {
                0.77 + 0.074 * ((noise >> 6) % 5) as f32
            };
            let reach = SPAN * 0.5 + 0.55;
            let mut emit = |l: f32, r: f32| {
                let a = cross + tangent * l - axis * thick;
                let b = cross + tangent * r + axis * thick;
                let low = p(a.x.min(b.x), a.z.min(b.z));
                let high = p(a.x.max(b.x), a.z.max(b.z));
                let mut y = f32::NEG_INFINITY;
                for across in [-thick, 0., thick] {
                    for k in 0..=6 {
                        y = y.max(height(
                            page,
                            cross + axis * across + tangent * (l + (r - l) * k as f32 / 6.),
                        ));
                    }
                }
                let course = (0.085 * cross.x - 0.073 * cross.z + f.heading * 12.).sin();
                // Working frames retain their own physical dimensions.
                let parapet = if yard || wicket || cut {
                    4.8
                } else {
                    shelter.parapet(cells, i, d, bed)
                } + 0.41 * bed
                    + course * 0.36
                    + (noise % 8) as f32 * 0.085;
                let top = if let Some(s) = shutter {
                    s.base + 9.2
                } else if sill {
                    gate.base + 10.95
                } else {
                    y + parapet
                };
                out.push([
                    word(low.x),
                    word(low.z),
                    word(high.x),
                    word(high.z),
                    word(top),
                ]);
            };
            if sill || cut || wicket || shutter.is_some() {
                let half = if cut {
                    2.58
                } else if wicket {
                    wire::valley::wicket::HALF
                } else {
                    gate.half_width
                };
                emit(-reach, -half);
                emit(half, reach);
            } else {
                emit(-reach, reach);
            }
        }
    }
    out
}

fn page(seed: u64) -> Option<Vec<u8>> {
    let f = Formation::for_page(seed);
    let cells = grow(seed, f)?;
    let bypass = wickets::sluice(seed, f, &cells);
    let escapes = wickets::fit(seed, f, &cells);
    let blocks = courses(seed, f, &cells, &escapes, bypass);
    let mut data = vec![];
    let bays = cells.iter().filter(|&&u| u != 0).count();
    let joins = cells
        .iter()
        .map(|c| (c & 15).count_ones() as usize)
        .sum::<usize>()
        / 2;
    let loops = joins + 1 - bays;
    println!(
        "page {seed}  {bays} bays  {loops} loops  {} walls  sill {:?}",
        blocks.len(),
        f.gate.center
    );
    assert!(
        bays > 240 && loops > 30 && blocks.len() <= MAX_RUNS,
        "undersized or over-budget works for page {seed}"
    );
    data.extend((blocks.len() as i16).to_le_bytes());
    for v in [
        f.gate.center.x,
        f.gate.center.z,
        f.gate.outward.x,
        f.gate.outward.z,
        f.gate.base,
    ] {
        data.extend(word(v).to_le_bytes());
    }
    let main = f.lock().gate;
    for v in [
        main.center.x,
        main.center.z,
        main.base,
        f.shoulder,
        bypass.center.x,
        bypass.center.z,
        bypass.outward.x,
        bypass.outward.z,
        bypass.base,
    ] {
        data.extend(word(v).to_le_bytes());
    }
    for w in escapes {
        for v in [w.center.x, w.center.z, w.outward.x, w.outward.z, w.base] {
            data.extend(word(v).to_le_bytes());
        }
    }
    data.extend(cells);
    for v in blocks.into_iter().flatten() {
        data.extend(v.to_le_bytes());
    }
    Some(data)
}

pub fn bake() -> Vec<u8> {
    try_bake().expect("disconnected maze")
}

pub fn try_bake() -> Result<Vec<u8>, u64> {
    let mut bytes = FORMAT.to_vec();
    for &page_id in wire::worlds::installed() {
        bytes.extend(page(page_id).ok_or(page_id)?);
    }
    bytes.extend(blake3::hash(&bytes).as_bytes());
    Ok(bytes)
}

pub fn build() {
    std::fs::write(std::env::args().nth(1).unwrap(), bake()).unwrap();
}

#[test]
fn replay_produces_the_same_bays_across_the_full_bank() {
    let mut distinct = std::collections::BTreeSet::new();
    for &id in wire::worlds::installed() {
        let a = page(id).unwrap();
        assert_eq!(a, page(id).unwrap());
        assert!(distinct.insert(a));
    }
}
