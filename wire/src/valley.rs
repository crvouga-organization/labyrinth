//! Shared immutable wall survey. Metres, positive z north. A world seed
//! selects an offline page. No path, prize or quest order is in the data.
use crate::{Block, P, p, region::Tile};
use std::sync::OnceLock;

pub const LIFT: f32 = 5.;
pub const PAGES: usize = 32;
pub const DRIVES: usize = PORTALS.len();
pub type Lifts = [f32; DRIVES];
pub const fn rises_in_daylight(_i: usize) -> bool {
    true
}
pub fn gates(_seed: u64) -> [Portal; DRIVES] {
    PORTALS
}
#[derive(Clone, Copy, Debug)]
pub struct Portal {
    pub center: P,
    pub outward: P,
    pub half_width: f32,
    pub base: f32,
}
/// A single defended cut just uphill of the last houses.
pub const PORTALS: [Portal; 1] = [Portal {
    center: p(0., -24. - crate::COUNTRY),
    outward: p(0., 1.),
    half_width: 2.,
    base: 0.,
}];
/// Signed distance along the road axis, positive towards the hollow.
pub fn depth(pos: P) -> f32 {
    pos.z - PORTALS[0].center.z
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
static SURVEYS: OnceLock<Vec<Vec<Block>>> = OnceLock::new();
pub fn walls(seed: u64) -> &'static [Block] {
    &SURVEYS.get_or_init(|| {
        let bundled = include_bytes!("../../content/current/valley.pack");
        let bytes = crate::content::read("valley", bundled, b"MILLv003", 64_000)
            .expect("validate island survey");
        assert_eq!(
            bytes.as_ref(),
            &bundled[8..bundled.len() - 32],
            "island collision release differs from the connected build"
        );
        let mut data = bytes.chunks_exact(2);
        let mut read = || i16::from_le_bytes(data.next().unwrap().try_into().unwrap());
        let result = (0..PAGES)
            .map(|_| {
                let n = read();
                assert!((1..=190).contains(&n));
                (0..n)
                    .map(|_| {
                        let a = p(read() as f32, read() as f32);
                        let b = p(read() as f32, read() as f32);
                        let top = read() as f32;
                        assert!(a.x < b.x && a.z < b.z && (24. ..=110.).contains(&top));
                        Block {
                            center: (a + b) * 0.5,
                            half: (b - a) * 0.5,
                            top,
                        }
                    })
                    .collect()
            })
            .collect();
        assert!(data.next().is_none() && data.remainder().is_empty());
        result
    })[(seed % PAGES as u64) as usize]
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

pub fn passage_distance(_seed: u64, pos: P) -> f32 {
    PORTALS[0].path(pos)
}
