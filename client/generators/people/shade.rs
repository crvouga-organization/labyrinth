//! Bake short-range contact shading under turned hems, curls, buckles and
//! cuffs. Related to Bunnell's disk approximation in GPU Gems 2, chapter 14.
//! Emitters must move with the receiver so a raised arm leaves no shadow
//! behind on a coat. The sun and any cast shadows still belong to Bevy.
use super::*;
use std::collections::BTreeMap;

pub(super) fn cavities(skin: &mut Skin) {
    const R: f32 = 0.063;
    let mesh = &mut skin.mesh;
    let mut area = vec![0_f32; mesh.len()];
    let points: Vec<_> = mesh.points.iter().copied().map(Vec3::from).collect();
    for tri in mesh.indices.as_chunks::<3>().0 {
        let a = points[tri[0] as usize];
        let b = points[tri[1] as usize];
        let c = points[tri[2] as usize];
        let patch = (b - a).cross(c - a).length() / (6. * PI);
        for &vertex in tri {
            area[vertex as usize] += patch;
        }
    }
    let mut cells: BTreeMap<_, Vec<usize>> = BTreeMap::new();
    let cell = |i: usize| {
        let grid = (points[i] / R).floor().as_ivec3();
        let j = usize::from(skin.weights[i][1] > 0.5);
        (skin.joints[i][j] as usize, grid.x, grid.y, grid.z)
    };
    for i in 0..points.len() {
        cells.entry(cell(i)).or_default().push(i);
    }
    for (i, &q) in points.iter().enumerate() {
        let (joint, x, y, z) = cell(i);
        if (BrowL as usize..=Mouth as usize).contains(&joint) {
            continue;
        }
        let n = Vec3::from(mesh.normals[i]);
        let mut loss = 0.;
        for xx in x - 1..=x + 1 {
            for yy in y - 1..=y + 1 {
                for zz in z - 1..=z + 1 {
                    let Some(batch) = cells.get(&(joint, xx, yy, zz)) else {
                        continue;
                    };
                    for &j in batch {
                        let d = points[j] - q;
                        let d2 = d.length_squared();
                        if d2 > R * R || d2 < 0.000002 || d.dot(n) < 0.001 {
                            continue;
                        }
                        let direction = d / d2.sqrt();
                        let incoming = direction.dot(n);
                        let projected = direction.dot(Vec3::from(mesh.normals[j])).abs();
                        let angular = 1. - (d2 / (area[j] + d2)).sqrt();
                        loss += incoming * projected * angular * (1. - d2 / (R * R));
                    }
                }
            }
        }
        let ink = loss.min(0.48);
        for (channel, intensity) in mesh.colors[i][..3].iter_mut().zip([0.81, 0.73, 0.57]) {
            *channel *= 1. - ink * intensity;
        }
    }
}
