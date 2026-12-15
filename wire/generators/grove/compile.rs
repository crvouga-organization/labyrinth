//! Candidate scatter belongs to the content build. Rank on the unmodified
//! survey and derive the land-use page here, never from a previous bake.
use std::collections::{BTreeMap, BTreeSet};
use wire::{
    P, country, grove,
    haven::Site,
    p,
    region::{self, Tile, Tree, source_sample},
    stream, valley,
};

#[allow(dead_code)]
#[path = "../haven/compile.rs"]
mod haven;
#[allow(dead_code)]
#[path = "../valley/compile.rs"]
mod stone;

fn reserved(land: &Site, q: P) -> bool {
    let P { x, z } = q;
    z < region::MILL_START
        || z > 80.
        || valley::PORTALS.iter().any(|portal| {
            let (along, side) = portal.offset(q);
            along.abs() < 16. && side < portal.half_width + 3.
        })
        || ((z + 300.).abs() < 3. && x.abs() < 365.)
        || ((x.abs() - 360.).abs() < 3. && (-348. ..-296.).contains(&z))
        || ((z + 344.).abs() < 3. && x.abs() > 354.)
        || (x.abs() < 3. && (-336. ..-296.).contains(&z))
        || region::site(x, z)
        || (x.abs() < 155. && z > -1.)
        || (x - country::trail(z)).abs() < 4.3 && z > -329.
        || q.dist(country::OAK) < 13.
        || (z + 218.).abs() < 3.8 && x > -20. && x < 50.
        || land.field(q)
        || land.wet(q) > 0.45
        || land.plain(q) > 0.45
}

// A radius shorter than one tile can only touch the eight neighbours.
// Check after rounding so the shipping centres honour the same clearance.
type Stands = BTreeMap<Tile, Vec<P>>;
fn spaced(stands: &Stands, (x, z): Tile, q: P) -> bool {
    for row in z - 1..=z + 1 {
        for col in x - 1..=x + 1 {
            if let Some(trees) = stands.get(&(col, row))
                && trees.iter().any(|t| t.dist(q) < 4.3)
            {
                return false;
            }
        }
    }
    true
}

fn mm(v: f32) -> u16 {
    assert!((0.0..32.).contains(&v));
    (v * 1000.).round() as u16
}

fn candidates(seed: u64, land: &Site, cell: Tile) -> Vec<(Tree, u8)> {
    let mut batch = Vec::new();
    if region::key(country::OAK) == cell {
        batch.push((
            Tree {
                pos: country::OAK,
                height: 19.,
                seed: stream(seed, 2711),
            },
            0,
        ));
    }
    let origin = region::corner(cell);
    let prefix = stream(stream(seed, cell.0 as u64), cell.1 as u64);
    let unit = |n: u64| (n >> 40) as f32 / (1u32 << 24) as f32;
    let local = |n| mm(0.55 + unit(n) * 30.9) as f32 / 1000.;
    let attempts = if land.forest(origin + p(16., 16.)) > 0.3 {
        42
    } else {
        24
    };
    for tag in 100..100 + attempts {
        let id = stream(prefix, tag);
        let pos = origin + p(local(id), local(stream(id, 11)));
        if reserved(land, pos) {
            continue;
        }
        let P { x, z } = pos;
        let wet = country::moisture(seed, x, z);
        let woods = land.forest(pos);
        let density = (wet * 1.3 - 0.48).clamp(0.024, 0.65).max(0.94 * woods);
        if unit(stream(id, 14)) > density {
            continue;
        }
        let h = source_sample(seed, x, z);
        let grade = ((h - source_sample(seed, x + 2., z)).abs()
            + (h - source_sample(seed, x, z + 2.)).abs())
            * 0.5;
        if grade <= 0.67 {
            let height = 4.7 + 5. * woods + 3.25 * wet + 3.5 * unit(stream(id, 21));
            batch.push((
                Tree {
                    pos,
                    height,
                    seed: id,
                },
                tag as u8,
            ));
        }
    }
    batch
}

fn cells() -> impl Iterator<Item = Tile> {
    grove::Z.flat_map(|z| grove::X.map(move |x| (x, z)))
}

pub fn build() {
    let mut directory = b"MILLg001".to_vec();
    let mut stems = Vec::new();
    let mut ids = BTreeSet::new();
    directory.extend(0u32.to_le_bytes());
    for seed in 0..valley::PAGES as u64 {
        let mut page = Vec::new();
        haven::page(seed, &mut page);
        let land = Site::decode(page.leak());
        let mut stands = Stands::new();
        let walls = stone::generate(seed);
        let mut interior = 0;
        for cell in cells() {
            for (tree, tag) in candidates(seed, &land, cell) {
                if walls.iter().any(|&[x0, z0, x1, z1, _]| {
                    tree.pos.x >= x0 as f32 - 1.
                        && tree.pos.x <= x1 as f32 + 1.
                        && tree.pos.z >= z0 as f32 - 1.
                        && tree.pos.z <= z1 as f32 + 1.
                }) || !spaced(&stands, cell, tree.pos)
                {
                    continue;
                }
                assert_eq!(region::key(tree.pos), cell);
                assert!(ids.insert(tree.seed), "duplicate variant ID on page {seed}");
                stands.entry(cell).or_default().push(tree.pos);
                interior += usize::from(land.forest(tree.pos) > 0.8);
                let d = tree.pos - region::corner(cell);
                for value in [d.x, d.z, tree.height] {
                    stems.extend(mm(value).to_le_bytes());
                }
                stems.push(tag);
            }
            directory.extend((ids.len() as u32).to_le_bytes());
        }
        assert!(
            interior >= 350,
            "page {seed}: only {interior} inner forest trees"
        );
    }
    assert_eq!(stems.len(), ids.len() * 7);
    directory.extend(stems);
    directory.extend(blake3::hash(&directory).as_bytes());
    assert!(directory.len() <= 2_000_000);
    std::fs::write(std::env::args().nth(1).unwrap(), directory).unwrap();
}

#[test]
fn all_compiled_stands_keep_their_spacing_and_identity() {
    let mut ids = BTreeSet::new();
    for seed in 0..valley::PAGES as u64 {
        let land = wire::haven::site(seed);
        let mut stands = Stands::new();
        let (mut oaks, mut interior) = (0, 0);
        for cell in cells() {
            let trees = region::trees(seed, cell);
            let repeat = region::trees(seed + valley::PAGES as u64, cell);
            assert_eq!(trees.len(), repeat.len());
            for (tree, other) in trees.into_iter().zip(repeat) {
                let q = tree.pos;
                assert_eq!(
                    (q, tree.height, tree.seed),
                    (other.pos, other.height, other.seed)
                );
                assert_eq!(region::key(q), cell);
                assert!((4.7..=19.).contains(&tree.height) && ids.insert(tree.seed));
                assert!(spaced(&stands, cell, q), "page {seed}: crowding at {q:?}");
                stands.entry(cell).or_default().push(q);
                if q == country::OAK {
                    assert_eq!((tree.height, tree.seed), (19., stream(seed, 2711)));
                    oaks += 1;
                } else {
                    assert!(!reserved(land, q), "page {seed}: blocked at {q:?}");
                }
                interior += usize::from(land.forest(q) > 0.8);
            }
        }
        assert_eq!(oaks, 1);
        assert!(interior >= 350);
        for cell in [(-13, -10), (12, -10), (0, -23), (0, 1)] {
            assert!(region::trees(seed, cell).is_empty());
        }
    }
    println!("{} trees across {} pages", ids.len(), valley::PAGES);
}
