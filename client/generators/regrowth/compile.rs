//! Succession follows rock exposure, shelter, failed mortar and competition.
//! Each seed proposal gets its own stream. A rejected stone cannot move a
//! meadow, affect the coast or change the order in which a gate is tested.
use lab_paint::Dice;
use std::f32::consts::TAU;
use wire::{
    P, basin, grove, harbor, haven, p, region,
    regrowth::{self, FERN, Instance, ROCK, SHRUB, TREE},
    stream,
    valley::{self, grid},
};

use lab_paint::bower;
mod fit;
#[path = "../meadow/littoral.rs"]
#[allow(dead_code)]
mod littoral;
#[path = "../../../wire/generators/grove/passage.rs"]
mod passage;
#[path = "../meadow/yards.rs"]
mod yards;
use fit::*;
use lab_paint::skerries;

const BOWER: &[u8] = include_bytes!("../../../content/current/bower.pack");
const STONE: &[u8] = include_bytes!("../../../content/current/skerries.pack");

fn sources() -> (Vec<bower::Plant>, Vec<skerries::Outcrop>) {
    let plants = bower::load(BOWER);
    assert_eq!(plants.len(), 3);
    for (plant, kind) in plants.iter().zip(bower::Kind::ALL) {
        assert_eq!(plant.kind, kind);
        assert!(plant.height.is_finite() && plant.radius > 0.);
    }
    let body = wire::content::read("skerries", STONE, skerries::MAGIC, skerries::LIMIT).unwrap();
    let stones = skerries::decode(&body).unwrap();
    assert_eq!(stones.len() + ROCK as usize, regrowth::FORMS);
    (plants, stones)
}

fn write_bounds(
    bytes: &mut Vec<u8>,
    plants: &[bower::Plant],
    stones: &[skerries::Outcrop],
) -> [f32; regrowth::FORMS] {
    let mut footprints = Vec::with_capacity(regrowth::FORMS);
    let mut record = |h: f32, r: f32, solid: f32| {
        footprints.push(solid);
        assert!(h.is_finite() && r.is_finite() && h > 0. && (0. ..=r + 0.001).contains(&solid));
        for m in [h, r, solid] {
            bytes.extend(m.to_le_bytes());
        }
    };
    for (model, plant) in plants.iter().enumerate() {
        let trunk = if model == TREE as usize {
            // Retain the human-height stem of both detail levels. The
            // importer rejects crowns intruding into this trunk envelope.
            let stem = plant
                .near
                .points
                .iter()
                .chain(&plant.far.points)
                .filter(|v| v[1] <= 2.15)
                .map(|&[x, _, z]| x.hypot(z))
                .fold(0., f32::max);
            assert!((0.1..=0.56).contains(&stem), "unusable tree stem {stem}");
            stem
        } else {
            0.
        };
        record(plant.height, plant.radius, trunk);
    }
    for stone in stones {
        let reach = stone
            .far
            .points
            .iter()
            .map(|&[x, _, z]| x.hypot(z))
            .fold(0., f32::max);
        record(stone.height, stone.radius, reach);
    }
    footprints.try_into().unwrap()
}

fn write_meshes(bytes: &mut Vec<u8>, stones: &[skerries::Outcrop]) {
    for stone in stones {
        let mesh = &stone.far;
        bytes.extend((mesh.points.len() as u16).to_le_bytes());
        bytes.extend(((mesh.indices.len() / 3) as u16).to_le_bytes());
        // Reverse the render convention once. Flipping Z also reverses winding.
        for &[x, y, z] in &mesh.points {
            for value in [x, y, -z] {
                bytes.extend(value.to_le_bytes());
            }
        }
        for tri in mesh.indices.chunks_exact(3) {
            for index in [tri[0], tri[2], tri[1]] {
                bytes.extend(u16::try_from(index).unwrap().to_le_bytes());
            }
        }
    }
}
fn encode(bytes: &mut Vec<u8>, root: Instance) {
    for v in [root.pos.x, root.pos.z, root.base] {
        bytes.extend(v.to_le_bytes());
    }
    bytes.extend(((root.yaw.rem_euclid(TAU) * (65536. / TAU)).round() as u32 as u16).to_le_bytes());
    bytes.extend([(root.scale * 16.).round() as u8, root.model]);
}
pub fn bake() -> Vec<u8> {
    let (plants, stones) = sources();
    let mut bank = regrowth::MAGIC.to_vec();
    let solids = write_bounds(&mut bank, &plants, &stones);
    write_meshes(&mut bank, &stones);
    let mut body = Vec::new();
    for &seed in wire::worlds::installed() {
        let mut bins = vec![Vec::new(); regrowth::CELLS];
        let mut totals = [0; regrowth::FORMS];
        let mut restored = 0;
        let mut survey = Survey::grow(seed, &plants, &stones);
        let established = grove::X
            .flat_map(|x| grove::Z.flat_map(move |z| grove::trees(seed, (x, z))))
            .map(|tree| (tree.pos, tree.radius()));
        let disk = |root: &Instance| (root.pos, solids[root.model as usize] * root.scale);
        let trail = passage::plan(seed, established, survey.iter().map(disk));
        let total = survey.len();
        survey.retain(|root| !trail.conflicts(disk(root)));
        if total != survey.len() {
            println!(
                "world {seed} habitat passage took priority over {} solid proposals",
                total - survey.len()
            );
        }
        let mut bank_plants = 0;
        for root in survey {
            let tile = region::key(root.pos);
            let address = regrowth::address(tile).expect("outside island survey");
            totals[root.model as usize] += 1;
            if root.model == TREE && valley::works(seed, root.pos) {
                restored += 1;
            }
            if wire::terrain::town::inside(seed, root.pos) {
                assert!(matches!(root.model, SHRUB | FERN));
                bank_plants += 1;
            }
            bins[address].push(root);
        }
        let n: usize = totals.iter().sum();
        assert!(bank_plants <= 32, "riparian plant cap exceeded on {seed}");
        println!(
            "page {seed} candidates retained {n} by form {totals:?} including {restored} intramural trees and {bank_plants} port bank plants"
        );
        assert!(totals.iter().all(|&n| n > 0) && n < 5100);
        for bin in bins {
            bank.extend(((body.len() / 16) as u32).to_le_bytes());
            for root in bin {
                encode(&mut body, root);
            }
        }
    }
    bank.extend(((body.len() / 16) as u32).to_le_bytes());
    bank.extend(body);
    bank.extend(blake3::hash(&bank).as_bytes());
    assert!(bank.len() <= regrowth::LIMIT);
    bank
}
pub fn build() {
    std::fs::write(std::env::args_os().nth(1).expect("regrowth OUTPUT"), bake()).unwrap();
}
