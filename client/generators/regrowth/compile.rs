//! Succession follows rock exposure, shelter, failed mortar and competition.
//! Each seed proposal gets its own stream. A rejected stone cannot move a
//! meadow, affect the coast or change the order in which a gate is tested.
use lab_paint::Dice;
use std::f32::consts::TAU;
use wire::{
    P, basin, country, grove, harbor, haven, p, region,
    regrowth::{self, FERN, Instance, ROCK, SHRUB, TREE},
    stream,
    valley::{self, grid},
};

use lab_paint::bower;
mod fit;
use lab_paint::skerries;
use fit::*;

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
fn bake() -> Vec<u8> {
    let (plants, stones) = sources();
    let mut bank = regrowth::MAGIC.to_vec();
    write_meshes(&mut bank, &stones);
    let mut body = Vec::new();
    for seed in 0..valley::PAGES as u64 {
        let mut bins = vec![Vec::new(); regrowth::CELLS];
        let mut totals = [0; regrowth::FORMS];
        let mut restored = 0;
        let survey = Survey::grow(seed, &plants, &stones);
        for root in survey {
            let tile = region::key(root.pos);
            let address = regrowth::address(tile).expect("outside island survey");
            totals[root.model as usize] += 1;
            if root.model == TREE && valley::works(seed, root.pos) {
                restored += 1;
            }
            bins[address].push(root);
        }
        let n: usize = totals.iter().sum();
        println!(
            "page {seed} candidates retained {n} by form {totals:?} including {restored} intramural trees"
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
