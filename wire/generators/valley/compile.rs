//! Stitch the cliff passage to the old waterworks. The joints in a reach
//! share an axis and course height. A drainage cut or a slipped end leaves
//! a side route. Preserve a surveyed cartway, never store a solution.
use wire::{
    country, harbor, stream,
    valley::{PAGES, PORTALS},
};

type Stone = [i16; 5];

pub(super) fn generate(seed: u64) -> Vec<Stone> {
    let gate = PORTALS[0];
    let mouth = gate.center.z as i16;
    let mut courses = Vec::new();
    for hand in [-1i16, 1] {
        let key = stream(seed, if hand < 0 { 902 } else { 903 });
        let mut stone = |a: i16, b: i16, c: i16, d: i16, h| {
            let (l, r) = if hand < 0 { (-c, -a) } else { (a, c) };
            courses.push([l, b, r, d, h]);
        };
        // Key the abutments into the cliffs. Keep the outer face of each
        // casting above the walkable opening on both sides.
        let height = 45 + (key % 12) as i16;
        stone(gate.half_width as i16, mouth - 4, 17, mouth + 4, height);
        stone(15, mouth - 3, 35, mouth + 6, height + 8);
        stone(30, mouth - 1, 54, mouth + 9, height - 5);
        stone(50, mouth + 1, 89, mouth + 8, height + 11);
        for j in 0..10 {
            let dice = stream(key, j);
            let a = mouth + j as i16 * 30 + 5;
            let b = a + 30;
            let axis = (a + b) / 2;
            let trace = (country::trail(axis as f32) * hand as f32).round() as i16;
            let relief = country::survey(seed, 0., axis as f32).round() as i16;
            let h = 48 + relief + (dice % 29) as i16;
            let low = 20 + trace + ((dice >> 8) % 13) as i16;
            let end = 72 + ((dice >> 12) % 24) as i16;
            // Keep a lateral crossing through the wet valley and the oak.
            if !(a..=b).contains(&-218) {
                let cut = if dice & 3 == 0 { 10 } else { 0 };
                stone(low, a, low + 8, b - cut, h);
                let spur = if dice & 4 == 0 {
                    low + 4
                } else {
                    (low - 10).max(14)
                };
                stone(spur, a + 2, low + 17, a + 9, h + 4);
                stone(low + 16, a + 3, end, a + 10, h - 12);
            }
            stone(end - 5, a + 15, end + 6, b + 3, h - 5);
            if dice & 8 != 0 {
                stone(end - 21, a + 18, end + 34, a + 26, h + 9);
            }
        }
    }
    // Close the cistern behind the district. No trigger plane at its back.
    courses.push([-16, 55, 16, 65, 57]);
    courses
}
fn validate(walls: &[Stone]) {
    assert!((70..=190).contains(&walls.len()));
    for &[l, b, r, t, h] in walls {
        assert!(l < r && b < t && (24..=110).contains(&h));
        for z in b..=t.min(8) {
            let center = country::trail(z as f32);
            let pad = harbor::RADIUS + 0.8;
            assert!(
                center + pad < l as f32 || center - pad > r as f32,
                "insufficient room for a laden traveller at z={z}"
            );
        }
    }
}
pub fn build() {
    let mut bytes = b"MILLv003".to_vec();
    for seed in 0..PAGES {
        let walls = generate(seed as u64);
        validate(&walls);
        bytes.extend((walls.len() as i16).to_le_bytes());
        for word in walls.into_iter().flatten() {
            bytes.extend(word.to_le_bytes());
        }
    }
    let digest = blake3::hash(&bytes);
    bytes.extend(digest.as_bytes());
    std::fs::write(std::env::args().nth(1).unwrap(), bytes).unwrap();
}
#[test]
fn every_casting_has_clearance_on_both_approaches() {
    for seed in 0..PAGES {
        let batch = generate(seed as u64);
        validate(&batch);
        assert_eq!(batch, generate(seed as u64));
        assert_ne!(batch, generate(seed as u64 + 1));
    }
}
