//! Cut the clothes and fit the work gear to the same measurements used for
//! posing. This is an offline example. Only the verified GPU streams ship.
use lab_paint::{
    people::{Joint::*, *},
    *,
};
use std::f32::consts::{PI, TAU};

mod ancestry;
use ancestry::Habitat;
mod cut;
mod dress;
mod face;
mod gallery;
mod gear;
mod hair;
mod head;
mod shade;
mod tailor;
use cut::*;

const INK: u32 = 0x322032;
const FLAX: u32 = 0xf5d7a3;
const BRASS: u32 = 0xeeba68;
const LEATHER: u32 = 0x623329;
const SIDE: [f32; 2] = [-1., 1.];

#[derive(Clone, Copy, Debug)]
enum Cap {
    Straw,
    Knot,
    Kerchief,
    Beard,
    Watch,
    Plait,
    Hood,
    Turban,
}

#[derive(Clone, Copy)]
enum Cargo {
    Basket,
    Clay,
    Tray,
    Catch,
    Book,
    Map,
    Parcel,
    Bread,
    Miller,
    Reaper,
}

#[derive(Clone, Copy)]
struct Cut {
    habitat: Habitat,
    hair: Cap,
    work: Cargo,
    height: f32,
    build: f32,
    age: f32,
    dye: u32,
    facing: u32,
    hide: u32,
    locks: u32,
    features: head::Features,
}

fn fitting(index: usize, seed: u64, habitat: Habitat) -> Cut {
    use Cap::*;
    use Cargo::*;
    // Silhouettes follow occupation. Keep hem, hair and work colours
    // recognizable when the owner turns away or steps into shade.
    let (hair, work, height, build, age, dye, facing, hide, locks) = [
        (
            Straw, Basket, 0.945, 0.96, 0.22, 0xdc9132, 0x23584b, 0xdb8e5e, 0x673725,
        ),
        (
            Knot, Basket, 1.015, 0.88, 0.15, 0xc34139, 0xe6ac43, 0xac5a3c, 0x2a2138,
        ),
        (
            Kerchief, Clay, 0.920, 1.06, 0.87, 0x4a4782, 0x68aaa1, 0xc38259, 0xe9cdb1,
        ),
        (
            Beard, Miller, 1.068, 1.16, 0.56, 0x4e755e, 0xe9b96b, 0xe1a06b, 0x823f29,
        ),
        (
            Watch, Catch, 1.025, 1.09, 0.44, 0x2c6877, 0xd59738, 0xa45631, 0x3a282e,
        ),
        (
            Plait, Book, 1.068, 0.92, 0.30, 0x442d43, 0xcf5436, 0x854328, 0x241f28,
        ),
        (
            Beard, Map, 0.970, 1.03, 0.93, 0x433d51, 0xad633f, 0xc87850, 0xc6b7ab,
        ),
        (
            Hood, Parcel, 0.932, 0.83, 0.10, 0x518380, 0x76394b, 0xe0a272, 0x733925,
        ),
        (
            Turban, Tray, 0.980, 1.12, 0.61, 0x913c4e, 0xd89931, 0xa96241, 0x38222b,
        ),
        (
            Kerchief, Catch, 1.026, 0.92, 0.37, 0x395571, 0x79a584, 0xb46a43, 0x342329,
        ),
        (
            Watch, Reaper, 1.087, 1.18, 0.29, 0xb2693c, 0x2d5366, 0x764027, 0x1c1d2a,
        ),
        (
            Knot, Bread, 0.968, 1.06, 0.52, 0x7e4931, 0x348677, 0xdf8c59, 0x532b23,
        ),
    ][index];
    let mut d = Dice(wire::stream(seed, 740 + index as u64));
    Cut {
        habitat,
        hair,
        work,
        height: height + d.between(-0.018, 0.018),
        build: build + d.between(-0.04, 0.04),
        age,
        dye: tint(dye, d.between(0.94, 1.05)),
        facing,
        hide: habitat.pigment(hide),
        locks: tint(locks, d.between(0.92, 1.08)),
        features: head::Features::new(seed, index),
    }
}

fn make(index: usize, seed: u64, habitat: Habitat) -> Skin {
    let pattern = fitting(index, seed, habitat);
    let mut b = Block::new(pattern);
    // The harvesting basket is shared by the two flour trades. The mill
    // worker retains an apron and waistcoat, the porter a short work shirt.
    let clothes = Cut {
        work: match pattern.work {
            Cargo::Miller => Cargo::Tray,
            Cargo::Reaper => Cargo::Parcel,
            work => work,
        },
        ..pattern
    };
    dress::coat(&mut b, clothes);
    dress::limbs(&mut b, clothes);
    face::sculpt(&mut b, pattern);
    hair::arrange(&mut b, pattern);
    gear::fit(&mut b, pattern);
    let mut skin = b.0;
    shade::cavities(&mut skin);
    assert!(
        skin.valid(),
        "person {index}: {} points, {} triangles. Inspect weights, normals, pivots or budget.",
        skin.mesh.len(),
        skin.mesh.indices.len() / 3
    );
    skin
}

fn compile(seed: u64) -> Vec<u8> {
    let mut bytes = FORMAT.to_vec();
    let mut triangles = 0;
    for habitat in Habitat::ALL {
        let start = bytes.len();
        bytes.extend(0u32.to_le_bytes());
        for i in 0..FAMILIES {
            let skin = make(i, seed, habitat);
            triangles += skin.mesh.indices.len() / 3;
            bincode::serialize_into(&mut bytes, &skin).unwrap();
        }
        let count = bytes.len() - start - 4;
        assert!(count <= LIMIT / HABITATS);
        bytes[start..start + 4].copy_from_slice(&(count as u32).to_le_bytes());
    }
    bytes.extend(blake3::hash(&bytes).as_bytes());
    assert!(bytes.len() <= LIMIT);
    println!(
        "seed {seed}, {HABITATS} communities of {FAMILIES} people, {triangles} triangles, {} bytes",
        bytes.len()
    );
    bytes
}

pub fn build() {
    let mut args = std::env::args().skip(1);
    let out = args.next().expect("output path");
    if out == "--gallery" {
        let directory = std::path::PathBuf::from(args.next().expect("output directory"));
        std::fs::create_dir_all(&directory).unwrap();
        for input in args {
            let seed = input.parse().expect("numeric seed");
            let pack = compile(seed);
            gallery::review(&directory, seed, &pack[8..pack.len() - 32]);
        }
        return;
    }
    let seed = args.next().expect("seed").parse().unwrap();
    std::fs::write(out, compile(seed)).unwrap();
}

#[test]
fn complete_skins_reproduce_for_different_fittings() {
    let canonical = compile(19_837);
    assert_eq!(canonical, compile(19_837));
    let payload = &canonical[8..canonical.len() - 32];
    assert!(decode(payload, 3).is_err());
    assert!(decode(&payload[..payload.len() - 1], 0).is_err());
    let mut corrupt = payload.to_vec();
    corrupt[4..12].fill(0);
    assert!(decode(&corrupt, 0).is_err());
    assert!(decode(&corrupt, 1).is_ok());
    for seed in [0, 72_841, 0x95eb_4087_4a2d_0193, u64::MAX] {
        let pack = compile(seed);
        assert_ne!(canonical, pack);
        compare(&pack[8..pack.len() - 32]);
    }
    compare(payload);
}

#[cfg(test)]
fn compare(payload: &[u8]) {
    let communities = [0, 1, 2].map(|id| decode(payload, id).unwrap());
    for people in &communities {
        assert_eq!(people.len(), FAMILIES);
        for (index, skin) in people.iter().enumerate() {
            assert!(
                people[..index]
                    .iter()
                    .all(|other| other.mesh.points != skin.mesh.points)
            );
        }
    }
    for i in 0..FAMILIES {
        for (a, b) in [(0, 1), (0, 2), (1, 2)] {
            let left = &communities[a][i];
            let right = &communities[b][i];
            assert_eq!(left.bind, right.bind);
            assert_eq!(left.handles, right.handles);
            assert_eq!(left.scale, right.scale);
            assert_eq!(left.mass_kg, right.mass_kg);
            let vertices = |s: &Skin, joint: Joint| {
                s.mesh
                    .points
                    .iter()
                    .zip(&s.joints)
                    .filter(|(_, js)| js[0] == joint as u16)
                    .map(|(&p, _)| p)
                    .collect::<Vec<_>>()
            };
            for joint in [HandL, HandR, FingersL, BootL, BootR, Load, Goods] {
                assert_eq!(vertices(left, joint), vertices(right, joint));
            }
            for joint in [Blink, IrisL, IrisR, BrowL, BrowR] {
                let xy = |s| {
                    vertices(s, joint)
                        .into_iter()
                        .map(|[x, y, _]| [x, y])
                        .collect::<Vec<_>>()
                };
                assert_eq!(xy(left), xy(right));
            }
            assert_ne!(vertices(left, Head), vertices(right, Head));
            assert_ne!(vertices(left, Hip), vertices(right, Hip));
            assert_ne!(left.mesh.colors, right.mesh.colors);
        }
    }
}
