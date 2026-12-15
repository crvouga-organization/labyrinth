//! How much countryside is still reachable after the old works take
//! their land? The loaded route *into* the works is a different test.
use super::*;
use reserve::cardinal;
use wire::valley::grid;

pub(super) const MIN_AREA: usize = 68_000;
pub(super) const PREFERRED: usize = 90_000;

pub(super) struct Ways {
    start: usize,
    town: P,
    edges: Vec<u8>,
    crossing: Option<[usize; 2]>,
}

// Town plots and finished streets do not exist yet. Exclude the known
// structures, with a carrier's half width, on both sides of the crossing.
fn structure(s: Site, q: P) -> bool {
    [
        (s.wheel + MILL_OFFSET, MILL_HALF),
        (s.wheel, p(0.95, 2.2)),
        (s.well, p(0.94, 0.94)),
        (s.market, p(1.2, 1.5)),
    ]
    .iter()
    .any(|&(at, half)| {
        let d = q - at;
        d.x.abs() <= half.x + 0.65 && d.z.abs() <= half.z + 0.65
    })
}

impl Ways {
    pub fn new(land: &Land, s: Site) -> Self {
        let dry: Vec<_> = land
            .cells
            .iter()
            .enumerate()
            .map(|(i, c)| {
                if c.h <= SEA + bays::FREEBOARD || (c.stage != NO_RIVER && elevation(c.stage) > c.h)
                {
                    return false;
                }
                let q = point(i);
                q.dist(s.beacon) >= 5. && !(access::contains(s.origin, q, 0.) && structure(s, q))
            })
            .collect();
        let mut edges = vec![0; CELLS];
        for i in 0..CELLS {
            if !dry[i] {
                continue;
            }
            for (d, j) in cardinal(i).into_iter().enumerate() {
                if dry[j] && (land.cells[i].h - land.cells[j].h).abs() <= STEP * bays::GRADE {
                    edges[i] |= 1 << d;
                }
            }
        }
        // Only the surveyed span connects opposite banks. Its bearings
        // and four metres of approaches have already passed banks().
        let ends = choices::ends(s.bridge, s.across).map(node);
        let crossing =
            (dry[ends[0]] && dry[ends[1]] && choices::banks(land, s.bridge, s.across).is_some())
                .then_some(ends);
        Self {
            start: node(s.exit),
            town: s.origin,
            edges,
            crossing,
        }
    }

    // Flood from the exit only after reserving the *connected* bays.
    // This leaves gullies between arms intact and closes necks cut off
    // by the masonry. No disconnected farm or pond can contribute area.
    pub fn reach(&self, center: P, bays: &[bool], bridge: bool) -> Access {
        let mut closed = vec![false; CELLS];
        exclude(&mut closed, center, bays);
        let mut linked = vec![false; CELLS];
        let mut queue = Vec::with_capacity(CELLS / 4);
        if !closed[self.start] {
            linked[self.start] = true;
            queue.push(self.start);
        }
        let mut pos = 0;
        let mut area = 0;
        while pos < queue.len() {
            let i = queue[pos];
            pos += 1;
            if !access::contains(self.town, point(i), 0.) {
                area += 1;
            }
            let mut visit = |j: usize| {
                if !closed[j] && !linked[j] {
                    linked[j] = true;
                    queue.push(j);
                }
            };
            for (d, j) in cardinal(i).into_iter().enumerate() {
                if self.edges[i] & (1 << d) != 0 {
                    visit(j);
                }
            }
            if bridge && let Some([a, b]) = self.crossing {
                if i == a {
                    visit(b);
                }
                if i == b {
                    visit(a);
                }
            }
        }
        Access {
            area: area * (STEP * STEP) as usize,
            linked,
        }
    }
}

pub(super) struct Access {
    pub area: usize,
    pub linked: Vec<bool>,
}

pub(super) fn footprint(land: &Land, center: P) -> Vec<bool> {
    bays::on_terrain(|q| {
        let q = center + q;
        if !inside(q) {
            return (country::SEABED, true);
        }
        let c = land.cells[node(q)];
        (c.h, c.stage != NO_RIVER && elevation(c.stage) > c.h)
    })
}

// The downstream occupation query tests the containing bay and all
// eight neighbours. Paint the same half-open squares into the survey,
// including the one-bay apron outside the limits of the valley grid.
fn exclude(closed: &mut [bool], center: P, active: &[bool]) {
    let mut mark = |q: P, r: f32| {
        let min = q - p(r, r);
        let max = q + p(r, r);
        if max.x <= WEST || max.z <= SOUTH || min.x > EAST || min.z > NORTH {
            return;
        }
        let x0 = ((min.x - WEST) / STEP) as usize;
        let x1 = (((max.x - WEST) / STEP) as usize).min(WIDTH);
        let z0 = ((min.z - SOUTH) / STEP) as usize;
        let z1 = (((max.z - SOUTH) / STEP) as usize).min(ROWS);
        for z in z0..z1 {
            closed[z * WIDTH + x0..z * WIDTH + x1].fill(true);
        }
    };
    for (i, &bay) in active.iter().enumerate() {
        if bay {
            mark(center + grid::centre(i), grid::SPAN * 1.5);
        }
    }
    // The yard does not have to coincide with a complete bay.
    let pad = [-grid::SPAN, 0., grid::SPAN];
    for i in around(node(center), ((56. + grid::SPAN) / STEP) as usize) {
        if closed[i] {
            continue;
        }
        let q = point(i) - center;
        closed[i] = pad
            .into_iter()
            .any(|z| pad.into_iter().any(|x| grid::inside_yard(q + p(x, z))));
    }
}

// Check previously compiled pages without rebuilding any island or
// consulting the current catalogue. Each page carries its own exact ID.
pub(super) fn audit(data: &[u8]) {
    assert!(data.len() >= 40 + PAGE && (data.len() - 40) % PAGE == 0);
    assert_eq!(&data[..8], FORMAT);
    let (body, digest) = data.split_at(data.len() - 32);
    assert_eq!(blake3::hash(body).as_bytes(), digest);
    println!(
        "seed\tbays\twithout_bridge_m2\treachable_m2\tbridge_gain_m2\tbelow_floor\tintake_bays\tcentral_apron"
    );
    for raw in body[8..].chunks_exact(PAGE) {
        let seed = u64::from_le_bytes(raw[..8].try_into().unwrap());
        let page = Page(raw);
        let land = Land {
            frame: page.frame(),
            wind: p(0., 0.),
            rivers: vec![],
            cells: (0..CELLS)
                .map(|i| {
                    let tri = Triangle::at(point(i)).unwrap();
                    let mut c = Cell::ground(page.ground(tri));
                    c.stage = page.stage(tri).map_or(NO_RIVER, code);
                    c
                })
                .collect(),
        };
        let center = p(0., 0.);
        let bays = footprint(&land, center);
        let count = bays.iter().filter(|&&b| b).count();
        let arm = bays::intake(&bays);
        let ways = Ways::new(&land, page.site());
        let bank = ways.reach(center, &bays, false).area;
        let area = ways.reach(center, &bays, true).area;
        println!(
            "{seed}\t{count}\t{bank}\t{area}\t{}\t{}\t{}\t{}",
            area - bank,
            area < MIN_AREA,
            arm.iter().filter(|&&ok| ok).count(),
            bays::apron(&arm, p(0., -122.))
        );
    }
}
