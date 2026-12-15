//! Shared immutable wall survey. Metres, positive z north. A world seed
//! selects an offline page. No path, prize or quest order is in the data.
use crate::{Block, P, p, region::Tile};
use std::sync::OnceLock;

pub const LIFT: f32 = 5.;
pub const HALF: P = p(376., 352.);
pub const CENTRE: P = p(0., -344.);

pub const PAGES: usize = 32;
pub const EXITS: usize = 3;
pub const DRIVES: usize = PORTALS.len() + 2;
pub type Lifts = [f32; DRIVES];
// The broad carriage opening has a daylight drive. Its opposing
// counterweight rises at night. Narrow erosion breaks have no mechanism.
pub const fn rises_in_daylight(i: usize) -> bool {
    i != DRIVES - 1
}
pub fn gates(seed: u64) -> [Portal; DRIVES] {
    let [a, b, c, d] = PORTALS;
    let outside = exits(seed);
    [a, b, c, d, outside[0], outside[1]]
}
#[derive(Clone, Copy, Debug)]
pub struct Portal {
    pub center: P,
    pub outward: P,
    pub half_width: f32,
    pub base: f32,
}
const fn portal(x: f32, z: f32, dx: f32, dz: f32, width: f32) -> Portal {
    Portal {
        center: p(x, z),
        outward: p(dx, dz),
        half_width: width,
        base: 0.,
    }
}
pub const PORTALS: [Portal; 4] = [
    portal(0., 8.9, 0., 1., 1.97),
    portal(376., -344., 1., 0., 4.),
    portal(0., -696., 0., -1., 4.),
    portal(-376., -344., -1., 0., 4.),
];
pub fn depth(pos: P) -> f32 {
    let q = pos - CENTRE;
    (q.x.abs() - HALF.x).max(q.z.abs() - HALF.z)
}
/// Signed metres from the outer wall. The Haven and outer boundary
/// deliberately have different centres.
pub fn outer_depth(seed: u64, pos: P) -> f32 {
    let [w, s, e, n] = page(seed).bounds;
    (w - pos.x).max(s - pos.z).max(pos.x - e).max(pos.z - n)
}
pub fn outside(seed: u64, pos: P) -> bool {
    outer_depth(seed, pos) > 3.
}
impl Portal {
    pub fn offset(self, pos: P) -> (f32, f32) {
        let q = pos - self.center;
        (
            q.dot(self.outward),
            (q.x * self.outward.z - q.z * self.outward.x).abs(),
        )
    }
    fn path(self, pos: P) -> f32 {
        let (along, side) = self.offset(pos);
        (along.abs() - 13.)
            .max(side - self.half_width * 0.64)
            .max(0.)
    }
}
struct Plan {
    bounds: [f32; 4],
    stone: Vec<Block>,
    exits: [Portal; EXITS],
}
static SURVEYS: OnceLock<Vec<Plan>> = OnceLock::new();
fn page(seed: u64) -> &'static Plan {
    &SURVEYS.get_or_init(|| {
        let bundled = include_bytes!("../../content/current/valley.pack");
        let bytes = crate::content::read("valley", bundled, b"MILLv002", 820_000)
            .expect("validate valley pack");
        assert_eq!(
            bytes.as_ref(),
            &bundled[8..bundled.len() - 32],
            "valley collision release differs from the connected build"
        );
        let mut data = bytes.chunks_exact(2);
        let mut read = || i16::from_le_bytes(data.next().unwrap().try_into().unwrap());
        let result = (0..PAGES)
            .map(|_| {
                let bounds = std::array::from_fn(|_| read() as f32);
                let [west, south, east, north] = bounds;
                assert!(west < -600. && south < -940. && east > 600. && north > 280.);
                let exits = std::array::from_fn(|_| {
                    let center = p(read() as f32, read() as f32);
                    let outward = if center.x == west {
                        p(-1., 0.)
                    } else if center.x == east {
                        p(1., 0.)
                    } else if center.z == south {
                        p(0., -1.)
                    } else {
                        assert_eq!(center.z, north);
                        p(0., 1.)
                    };
                    let half_width = read() as f32;
                    assert!((2. ..=6.).contains(&half_width));
                    Portal {
                        center,
                        outward,
                        half_width,
                        base: 0.,
                    }
                });
                let n = read();
                assert!((1..=2500).contains(&n));
                let stone = (0..n)
                    .map(|_| {
                        let a = p(read() as f32, read() as f32);
                        let b = p(read() as f32, read() as f32);
                        let top = read() as f32;
                        assert!(a.x < b.x && a.z < b.z && (36. ..=150.).contains(&top));
                        Block {
                            center: (a + b) * 0.5,
                            half: (b - a) * 0.5,
                            top,
                        }
                    })
                    .collect();
                Plan {
                    bounds,
                    stone,
                    exits,
                }
            })
            .collect();
        assert!(data.next().is_none() && data.remainder().is_empty());
        result
    })[(seed % PAGES as u64) as usize]
}
pub fn exits(seed: u64) -> &'static [Portal; EXITS] {
    &page(seed).exits
}
pub fn walls(seed: u64) -> &'static [Block] {
    &page(seed).stone
}
pub fn local_walls(seed: u64, cell: Tile) -> impl Iterator<Item = &'static Block> {
    let centre = crate::region::corner(cell) + p(16., 16.);
    walls(seed).iter().filter(move |b| b.contains(centre, 17.))
}
// Segment vs. axis-aligned footprint. Besides the two rectangle axes, the
// normal of the segment is the only other possible separating axis.
fn hits(mid: P, half: P, center: P, radius: P) -> bool {
    let d = mid - center;
    d.x.abs() <= half.x.abs() + radius.x
        && d.z.abs() <= half.z.abs() + radius.z
        && (d.x * half.z - d.z * half.x).abs() <= radius.x * half.z.abs() + radius.z * half.x.abs()
}

pub fn blocked(seed: u64, a: P, b: P, doors: Lifts, height: f32) -> bool {
    if depth(a).max(depth(b)) < -4. {
        return false;
    }
    let mid = (a + b) * 0.5;
    let half = (b - a) * 0.5;
    gates(seed).iter().zip(doors).any(|(gate, lift)| {
        let radius = if gate.outward.x == 0. {
            p(gate.half_width, 0.8)
        } else {
            p(0.8, gate.half_width)
        };
        lift < height && hits(mid, half, gate.center, radius)
    }) || {
        // The northern waterworks has its own detailed footprint. No
        // perimeter stone inside this cutout, even at the overlapping joints.
        let yard = |q: P| q.x.abs() < 96. && (-1. ..68.).contains(&q.z);
        !(yard(a) && yard(b))
            && walls(seed)
                .iter()
                .any(|wall| hits(mid, half, wall.center, wall.half))
    }
}

pub fn passage_distance(seed: u64, pos: P) -> f32 {
    let d = depth(pos);
    if d.abs() < 60. {
        PORTALS
            .iter()
            .map(|door| door.path(pos))
            .fold(f32::MAX, f32::min)
    } else if outer_depth(seed, pos).abs() < 60. {
        exits(seed)
            .iter()
            .map(|gap| gap.path(pos))
            .fold(f32::MAX, f32::min)
    } else {
        f32::MAX
    }
}
/// A win requires physically passing out through a surveyed gap. A legacy
/// checkpoint already beyond the wall cannot award a new victory.
pub fn crossed(seed: u64, old: P, new: P) -> bool {
    !outside(seed, old)
        && outside(seed, new)
        && exits(seed).iter().any(|exit| {
            let (along, side) = exit.offset(new);
            along > 3. && side <= exit.half_width
        })
}
