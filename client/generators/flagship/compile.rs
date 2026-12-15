//! One shipwright's kit in local deck metres. No island-dependent geometry.
use lab_paint::*;
use std::f32::consts::{PI, TAU};
use wire::{
    P, flagship as ship,
    harbor::{self, HALF_HEIGHT},
};

use lab_paint::flagship as format;
mod gallery;
mod hull;
mod rig;
mod stores;
// A recovered Tideglass is the very object the expedition brought back.
#[allow(dead_code)]
#[path = "../harbor/tideglass.rs"]
mod tideglass;

const PITCH: u32 = 0x192e3b;
const BOTTLE: u32 = 0x11565c;
const BRONZE: u32 = 0xad5b2f;
const IVORY: u32 = 0xfbe3ba;
const LINE: u32 = 0xae8153;
const RED: u32 = 0xae3925;
const TEAK: u32 = 0xbb7343;
const WEATHERED: u32 = 0x774937;

fn point(q: P, y: f32) -> Vec3 {
    v(q.x, y, q.z)
}

fn radial(angle: f32) -> Vec3 {
    v(angle.cos(), 0., angle.sin())
}

fn ring(b: &mut Paint, center: Vec3, u: Vec3, w: Vec3, r: f32, width: f32, sides: usize, c: u32) {
    let edge = |i: usize| {
        let a = TAU * i as f32 / sides as f32;
        center + (u * a.cos() + w * a.sin()) * r
    };
    for i in 0..sides {
        b.beam(edge(i), edge(i + 1), width, c);
    }
}

fn rope(b: &mut Paint, start: Vec3, end: Vec3, sag: f32, width: f32, color: u32) {
    let span = start.distance(end);
    let steps = (span * 1.3).ceil().clamp(2., 8.) as usize;
    let mut a = start;
    for i in 1..=steps {
        let t = i as f32 / steps as f32;
        let q = start.lerp(end, t) - Y * (4. * t * (1. - t) * sag);
        b.beam(a, q, width, color);
        a = q;
    }
}

fn make(seed: u64) -> [Paint; format::PARTS] {
    let mut kit = std::array::from_fn(|_| Paint::default());
    hull::build(&mut kit[0], &mut Dice(wire::stream(seed, 1)));
    stores::build(&mut kit[1], &mut Dice(wire::stream(seed, 2)));
    rig::spars(&mut kit[2]);
    rig::sails(&mut kit[3]);
    gallery::build(&mut kit[4]);
    tideglass::carve(&mut kit[format::GLASS]);
    for j in 0..format::VARIANTS {
        gallery::seal(&mut kit[format::SEALS + j], j);
    }
    for j in 0..10 {
        gallery::numeral(&mut kit[format::NUMERALS + j], j);
    }
    kit
}

fn validate(kit: &[Paint; format::PARTS]) {
    let mut total = 0;
    for (i, part) in kit.iter().enumerate() {
        total += part.indices.len() / 3;
        assert!(
            part.normals
                .iter()
                .all(|&q| (Vec3::from(q).length() - 1.).abs() < 0.001)
        );
        if i >= format::FIXED {
            continue;
        }
        for &[x, y, neg_z] in &part.points {
            let z = -neg_z;
            let passage = z > 1.65 && x.abs() < 0.94;
            let turn = (3.58..5.34).contains(&z) && (0.0..2.04).contains(&x);
            assert!(
                !(y > 0.035 && y < 2.04 && (passage || turn)),
                "part {i} obstructs carrying lane at {x} {y} {z}"
            );
            assert!(y >= harbor::SEA - harbor::DECK - ship::DRAFT - 0.001);
        }
    }
    println!(
        "home schooner {total} triangles across {} pieces",
        kit.len()
    );
    assert!(total < 46_000);
}

pub fn build() {
    let mut args = std::env::args().skip(1);
    let out = args.next().unwrap();
    let seed = args.next().unwrap().parse().unwrap();
    let kit = make(seed);
    validate(&kit);
    let mut data = format::MAGIC.to_vec();
    bincode::serialize_into(&mut data, &kit).unwrap();
    for part in &kit {
        bincode::serialize_into(&mut data, &part.detail).unwrap();
    }
    format::read(&data[8..]).expect("round trip flagship geometry");
    data.extend(blake3::hash(&data).as_bytes());
    assert!(
        data.len() <= format::LIMIT,
        "schooner exceeds budget: {} bytes",
        data.len()
    );
    std::fs::write(out, data).unwrap();
}

#[test]
fn wear_does_not_move_the_crew_or_cargo_contacts() {
    for seed in [0, 1927, u64::MAX] {
        validate(&make(seed));
    }
}
