//! A single baked kit with independent transforms for the moving parts.
use crate::paint::Paint;
use bincode::Options;
use lab_paint::tide;

pub fn read() -> Result<[Paint; 7], String> {
    for_seed(0)
}

pub fn for_seed(seed: u64) -> Result<[Paint; 7], String> {
    let data = wire::content::read(
        "harbor",
        include_bytes!("../../content/current/harbor.pack"),
        tide::MAGIC,
        tide::LIMIT,
    )?;
    let mut bank = data.as_ref();
    let codec = bincode::DefaultOptions::new()
        .with_fixint_encoding()
        .with_limit(tide::LIMIT as u64)
        .reject_trailing_bytes();
    let mut meshes: [Paint; 6] = codec
        .deserialize_from(&mut bank)
        .map_err(|e| e.to_string())?;
    for mesh in &mut meshes {
        mesh.detail = codec
            .deserialize_from(&mut bank)
            .map_err(|e| e.to_string())?;
        if (!mesh.detail.is_empty() && mesh.detail.len() != mesh.len())
            || mesh.detail.iter().flatten().any(|v| !v.is_finite())
        {
            return Err("bad surface assignments in harbor.pack".into());
        }
    }
    let page = tide::select(bank, seed).ok_or("invalid harbor page directory")?;
    let sea: tide::Tide = codec.deserialize(page).map_err(|e| e.to_string())?;
    for b in &meshes {
        if b.indices.is_empty()
            || !b.indices.len().is_multiple_of(3)
            || b.normals.len() != b.len()
            || b.colors.len() != b.len()
            || b.indices.iter().any(|&n| n as usize >= b.len())
            || b.points
                .iter()
                .chain(b.normals.iter())
                .flatten()
                .any(|f| !f.is_finite())
            || b.colors.iter().flatten().any(|f| !f.is_finite())
        {
            return Err("invalid geometry in harbor.pack".into());
        }
    }
    let [mut pier, boat, mut light, relic, clasp, mut glass] = meshes;
    let dock = wire::harbor::pier(seed).center;
    let tower = wire::harbor::beacon(seed);
    pier.translate(lab_paint::v(dock.x, 0., dock.z));
    let base = lab_paint::v(
        tower.x,
        wire::harbor::light_height(seed) - wire::harbor::LIGHT,
        tower.z,
    );
    light.translate(base);
    glass.translate(base);
    let water = sea.paint().ok_or("invalid water geometry in harbor.pack")?;
    Ok([pier, boat, light, relic, clasp, glass, water])
}

#[test]
fn the_lantern_meets_both_rims_and_sits_inside_every_mullion() {
    use std::f32::consts::TAU;
    use tide::{LENS_HALF, LENS_RADIUS, MULLION_RADIUS, MULLIONS};
    use wire::{harbor, p};

    let seed = wire::worlds::installed()[0];
    let [_, _, tower, _, _, glass, _] = for_seed(seed).unwrap();
    let origin = harbor::beacon(seed);
    let height = harbor::light_height(seed);
    assert_eq!(glass.indices.len(), 2 * MULLIONS * 6);
    for &[x, y, z] in &glass.points {
        assert!(((y - height).abs() - LENS_HALF).abs() < 0.001);
        assert!((p(x, -z).dist(origin) - LENS_RADIUS).abs() < 0.001);
        assert!(
            tower.points.contains(&[x, y, z]),
            "open seam at {x}, {y}, {z}"
        );
    }
    // Each metal bar must overlap the pane radius at both ends.
    for i in 0..MULLIONS {
        let a = TAU * i as f32 / MULLIONS as f32;
        let radial = p(a.cos(), a.sin());
        for sign in [-1., 1.] {
            let mut near = f32::INFINITY;
            let mut far = f32::NEG_INFINITY;
            for &[x, y, z] in &tower.points {
                let end = sign * (y - height) - LENS_HALF;
                let q = p(x, -z) - origin;
                if (0.01..0.11).contains(&end) && q.dist(radial * MULLION_RADIUS) < 0.08 {
                    near = near.min(q.dot(radial));
                    far = far.max(q.dot(radial));
                }
            }
            assert!(
                near < LENS_RADIUS && far > LENS_RADIUS,
                "mullion {i}, end {sign}"
            );
        }
    }
}
