//! Fit the moving assemblies to their foundations, then share identical
//! castings across both gates and all shores. Only the pose changes in play.
use lab_paint::{Paint, Vec3, X, Y, Z, tint, v, winch::*};
use std::{collections::BTreeMap, f32::consts::TAU};
use wire::{
    valley::{
        self, Portal,
        lock::{DEPTH, HEIGHT, LIFT, PAN, PAN_TOP, PRELOAD_KG, RATE, ROLL, RUN, STOP, Site, site},
    },
    worlds,
};

mod bronze;
mod court;
mod tower;

const INK: u32 = 0x212329;
const IRON: u32 = 0x394646;
const RED: u32 = 0x8f4c2f;
// Bright work faces the sky and picks up its light. Keep the protected
// outlines and recesses matte instead of turning the whole rig to gold.
const BURNISHED: u8 = 13;
const PENNY: u32 = 0xde9551;
const LIP: u32 = 0xffda89;
const SEA: u32 = 0x2e6964;
const SALT: u32 = 0x83c3ae;
const FIBRE: u32 = 0xa6794b;

fn survey(seed: u64, s: Site, spur: bool) -> Tower {
    let p = if spur { s.shortcut } else { s.gate };
    // Seat the trunnions just beyond the actual jambs of each course.
    // No wall search is needed to animate these parts.
    let depth = valley::walls(seed)
        .iter()
        .filter_map(|r| lab_paint::bedding::abutment(&p, r))
        .map(|(along, depth)| depth + along.abs())
        .fold(0.94_f32, f32::max);
    let side = (s.plate.x - s.gate.center.x).signum() * if spur { -1. } else { 1. };
    Tower { spur, side, depth }
}

fn build(seed: u64) -> Vec<(Paint, Tower, Piece)> {
    let s = site(seed);
    let mut parts = Vec::with_capacity(16);
    for spur in [false, true] {
        let t = survey(seed, s, spur);
        let p = t.portal(s);
        let mut b = tower::frame(t, p);
        let mut add = |piece, paint| parts.push((paint, t, piece));
        if !spur {
            court::build(&mut b, t, s);
            add(Piece::Gauge, bronze::needle());
            add(Piece::Sled, court::ballast());
        }
        add(Piece::Frame, b);
        add(Piece::Shutter, tower::shutter(t, p));
        add(Piece::Wheel, bronze::wheel());
        add(Piece::Pawl, bronze::pawl(t));
        add(Piece::Weight, tower::weight(spur));
        for end in [false, true] {
            let mut line = Paint::default();
            line.spar(Vec3::ZERO, -Y, 0.036, 0.036, FIBRE, 6);
            add(Piece::Rope(end), line);
        }
    }
    parts
}

pub fn bake() -> Vec<u8> {
    let mut data = vec![0; directory()];
    let mut meshes = Vec::new();
    let mut seen = BTreeMap::new();
    let mut peak = 0;
    for (i, &seed) in worlds::installed().iter().enumerate() {
        let begin = data.len() as u32;
        data[4 * i..4 * i + 4].copy_from_slice(&begin.to_le_bytes());
        let mut mounts = Vec::with_capacity(PARTS);
        let mut tris = 0;
        let mut bytes = 0;
        for (mesh, tower, piece) in build(seed) {
            assert!(
                mesh.points
                    .iter()
                    .chain(&mesh.normals)
                    .flatten()
                    .all(|x| x.is_finite())
            );
            assert!(mesh.indices.iter().all(|i| (*i as usize) < mesh.len()));
            tris += mesh.indices.len() / 3;
            let record = bincode::serialize(&(&mesh, &mesh.detail)).unwrap();
            bytes += record.len();
            let digest = *blake3::hash(&record).as_bytes();
            let (start, end) = *seen.entry(digest).or_insert_with(|| {
                let at = meshes.len();
                meshes.extend_from_slice(&record);
                (at as u32, meshes.len() as u32)
            });
            mounts.push(Mount {
                tower,
                piece,
                start,
                end,
            });
        }
        peak = peak.max(tris);
        assert!(
            tris <= 14_000 && bytes <= 2_000_000,
            "over budget on {seed}: {tris} triangles and {bytes} bytes"
        );
        let page = Page {
            seed,
            mounts: mounts.try_into().unwrap(),
        };
        bincode::serialize_into(&mut data, &page).unwrap();
        let end = data.len() as u32;
        data[4 * i + 4..4 * i + 8].copy_from_slice(&end.to_le_bytes());
    }
    data.extend_from_slice(&meshes);
    assert!(
        data.len() + 40 <= LIMIT,
        "oversized winch bank: {}",
        data.len() + 40
    );
    for &seed in worlds::installed() {
        let actual = read(&data, seed).unwrap();
        for ((mesh, t, p), (original, rig, piece)) in actual.iter().zip(build(seed)) {
            assert_eq!((*t, *p), (rig, piece));
            assert_eq!(mesh.points, original.points);
            assert_eq!(mesh.indices, original.indices);
            assert_eq!(mesh.normals, original.normals);
            assert_eq!(mesh.colors, original.colors);
            assert_eq!(mesh.detail, original.detail);
        }
    }
    eprintln!(
        "winch: {} unique meshes across {} islands, {peak} triangles max, {} bytes",
        seen.len(),
        worlds::installed().len(),
        data.len() + 40
    );
    let mut out = MAGIC.to_vec();
    out.extend(data);
    out.extend(blake3::hash(&out).as_bytes());
    out
}

#[test]
fn repeatable_and_rejects_mixed_or_truncated_pages() {
    let bank = bake();
    assert_eq!(bank, bake());
    let data = &bank[8..bank.len() - 32];
    let &seed = worlds::installed().first().unwrap();
    let i = worlds::slot(seed) * 4;
    let at = u32::from_le_bytes(data[i..i + 4].try_into().unwrap()) as usize;
    assert!(read(&data[..at], seed).is_err());
    let mut mixed = data.to_vec();
    mixed[at] ^= 1;
    assert!(read(&mixed, seed).is_err());
}
