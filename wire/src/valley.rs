//! Immutable blocks, openings and street survey. Every coordinate is in
//! world metres. Sensors, contact, sound and foliage read the same page.
use crate::{Block, P, p, region::Tile};
use std::sync::OnceLock;
pub(crate) static BUNDLED: &[u8] = include_bytes!("../../content/current/valley.pack");
pub mod grid;
pub mod lock;
pub mod wicket;
use grid::*;

pub const LIFT: f32 = 5.;
pub const PAGES: usize = crate::worlds::COUNT;
pub const DRIVES: usize = 1;
pub type Lifts = [f32; DRIVES];
pub const fn rises_in_daylight(_i: usize) -> bool {
    true
}

#[derive(Clone, Copy, Debug)]
pub struct Portal {
    pub center: P,
    pub outward: P,
    pub half_width: f32,
    pub base: f32,
}
impl Portal {
    /// Distance along the surveyed normal. The entrance points into the
    /// works and the lock points into the upper catchment.
    pub fn along(self, metres: f32) -> P {
        self.center + self.outward * metres
    }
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

struct Survey {
    gate: Portal,
    lock: lock::Site,
    wickets: [wicket::Wicket; wicket::COUNT],
    bays: [u8; BAYS],
    walls: Vec<Block>,
}

fn page(seed: u64) -> &'static Survey {
    static SITES: OnceLock<Box<[Survey]>> = OnceLock::new();
    let sites = SITES.get_or_init(|| {
        let bytes = crate::content::read("valley", BUNDLED, FORMAT, 1_400_000)
            .expect("validate hillside masonry");
        assert!(
            crate::content::compatible("valley", &bytes, BUNDLED),
            "island collision release differs from the connected build"
        );
        let mut data = bytes.as_ref();
        fn word(data: &mut &[u8]) -> i16 {
            let (head, rest) = data.split_first_chunk::<2>().expect("incomplete plan");
            *data = rest;
            i16::from_le_bytes(*head)
        }
        let surveys = std::iter::repeat_with(|| {
            let read = |data: &mut &[u8]| f32::from(word(data)) * 0.01;
            let n = word(&mut data) as usize;
            assert!((1..=MAX_RUNS).contains(&n));
            let gate = Portal {
                center: p(read(&mut data), read(&mut data)),
                outward: p(read(&mut data), read(&mut data)),
                half_width: 2.,
                base: read(&mut data),
            };
            let mut lock = lock::Site::new(
                p(read(&mut data), read(&mut data)),
                read(&mut data),
                read(&mut data),
            );
            lock.shortcut = Portal {
                center: p(read(&mut data), read(&mut data)),
                outward: p(read(&mut data), read(&mut data)),
                base: read(&mut data),
                half_width: 2.,
            };
            let wickets = std::array::from_fn(|_| {
                let center = p(read(&mut data), read(&mut data));
                let outward = p(read(&mut data), read(&mut data));
                assert!(outward.x.abs() + outward.z.abs() == 1. && outward.len() == 1.);
                wicket::Wicket {
                    center,
                    outward,
                    base: read(&mut data),
                }
            });
            let (plan, tail) = data.split_first_chunk::<BAYS>().expect("incomplete works");
            data = tail;
            let walls = (0..n)
                .map(|_| {
                    let a = p(read(&mut data), read(&mut data));
                    let b = p(read(&mut data), read(&mut data));
                    let top = read(&mut data);
                    assert!(a.x < b.x && a.z < b.z && top.is_finite());
                    Block {
                        center: (a + b) * 0.5,
                        half: (b - a) * 0.5,
                        top,
                    }
                })
                .collect();
            Survey {
                gate,
                lock,
                wickets,
                bays: *plan,
                walls,
            }
        })
        .take(crate::worlds::installed().len())
        .collect();
        assert!(data.is_empty());
        surveys
    });
    &sites[crate::worlds::slot(seed)]
}

pub fn gates(seed: u64) -> [Portal; DRIVES] {
    [page(seed).gate]
}
/// Signed penetration into the works, with a smooth crossing at
/// the gate. A distant harbor on the other side of the island still
/// sounds like a harbor even when its z coordinate is positive.
pub fn depth_at(seed: u64, q: P) -> f32 {
    let gate = page(seed).gate;
    let (along, side) = gate.offset(q);
    if side <= gate.half_width + 1. && along.abs() < 4. {
        return along;
    }
    let r = gate.center.dist(q);
    if works(seed, q) { r } else { -r }
}
pub fn bays(seed: u64) -> &'static [u8; BAYS] {
    &page(seed).bays
}
pub fn works(seed: u64, q: P) -> bool {
    grid::inside_yard(q) || index(q).is_some_and(|i| bays(seed)[i] & ACTIVE != 0)
}
pub fn walls(seed: u64) -> &'static [Block] {
    &page(seed).walls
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
    if a.z.max(b.z) < grid::SOUTH - 3.
        || a.z.min(b.z) > grid::NORTH + 3.
        || a.x.min(b.x) > grid::EAST + 3.
        || a.x.max(b.x) < grid::WEST - 3.
    {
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
        let yard = |q: P| q.x.abs() < 14. && (0. ..54.).contains(&q.z);
        !(yard(a) && yard(b))
            && walls(seed)
                .iter()
                .any(|wall| hits(mid, half, wall.center, wall.half))
    }
}

pub fn passage_distance(seed: u64, pos: P) -> f32 {
    page(seed).gate.path(pos)
}

// Reconstruct the foot-worn centres of the works from every opening.
// More joints meet under a crossing than at the end of a blind drain.
// Closed walls never pull wear through the soil into an adjacent bay.
pub fn tread(seed: u64, q: P) -> f32 {
    use crate::valley::{bays, grid::*};
    let Some(i) = index(q) else { return 100. };
    let cell = bays(seed)[i];
    if cell & ACTIVE == 0 {
        return 100.;
    }
    let r = q - centre(i);
    let mut nearest = r.len();
    for (dir, (x, z)) in EDGES.iter().copied().enumerate() {
        if cell & (1 << dir) != 0 {
            let axis = p(x as f32, z as f32);
            nearest = nearest.min((r - axis * r.dot(axis).max(0.)).len());
        }
    }
    let junctions = (cell & 15).count_ones() as f32;
    nearest * (1.4 - 0.14 * junctions)
}
