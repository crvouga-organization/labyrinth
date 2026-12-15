//! Head and shoulder turntable for checking ordinary variation. It uses
//! the exported vertex streams and a simple diffuse key. Judge the final
//! skin and movement in the game, where the real lighting and skeleton live.
use super::*;

const CELL: usize = 416;
const WIDTH: usize = CELL * 4;
const HEIGHT: usize = CELL * FAMILIES.div_ceil(4);

pub fn review(directory: &std::path::Path, seed: u64, payload: &[u8]) {
    for (id, habitat) in Habitat::ALL.into_iter().enumerate() {
        let people = decode(payload, id as u8).unwrap();
        for yaw in [0., 33., -68.] {
            paint(directory, seed, habitat, &people, yaw);
        }
    }
}

fn paint(directory: &std::path::Path, seed: u64, habitat: Habitat, people: &[Skin], yaw: f32) {
    let mut pixels = vec![[0x20, 0x32, 0x3d]; WIDTH * HEIGHT];
    let mut depth = vec![f32::NEG_INFINITY; WIDTH * HEIGHT];
    let (sin, cos) = yaw.to_radians().sin_cos();
    let rotate = |q: Vec3| v(q.x * cos - q.z * sin, q.y, -q.z * cos - q.x * sin);
    let sun = v(-0.46, 0.71, 0.54).normalize();
    for (index, skin) in people.iter().enumerate() {
        let p = &skin.mesh;
        let x0 = (index % 4) * CELL;
        let y0 = (index / 4) * CELL;
        let project = |i: u32| {
            let pt = rotate(Vec3::from(p.points[i as usize]));
            v(
                x0 as f32 + (0.5 + pt.x * 1.58) * CELL as f32,
                y0 as f32 + (0.55 - (pt.y - 1.546) * 1.58) * CELL as f32,
                pt.z,
            )
        };
        let normal = |i: u32| rotate(Vec3::from(p.normals[i as usize]));
        let rgb = |i: u32| Vec3::from_slice(&p.colors[i as usize][..3]);
        for &[ia, ib, ic] in p.indices.as_chunks::<3>().0 {
            let [a, b, c] = [ia, ib, ic].map(project);
            let lo = a.min(b).min(c).floor();
            let hi = a.max(b).max(c).ceil();
            let d = b - a;
            let e = c - a;
            let det = d.x * e.y - d.y * e.x;
            if det.abs() < 0.001 {
                continue;
            }
            for y in y0.max(lo.y as usize)..(y0 + CELL).min(hi.y as usize) {
                for x in x0.max(lo.x as usize)..(x0 + CELL).min(hi.x as usize) {
                    let px = x as f32 + 0.5 - a.x;
                    let py = y as f32 + 0.5 - a.y;
                    let u = (px * e.y - py * e.x) / det;
                    let w = (d.x * py - d.y * px) / det;
                    let t = 1. - u - w;
                    if u < 0. || w < 0. || t < 0. {
                        continue;
                    }
                    let z = t * a.z + u * b.z + w * c.z;
                    let slot = x + y * WIDTH;
                    if z <= depth[slot] {
                        continue;
                    }
                    let n = (t * normal(ia) + u * normal(ib) + w * normal(ic)).normalize_or_zero();
                    let col = t * rgb(ia) + u * rgb(ib) + w * rgb(ic);
                    let light = 0.55 + 0.11 * n.y + 0.74 * n.dot(sun).max(0.);
                    pixels[slot] = (col * light)
                        .to_array()
                        .map(|c| (255. * c.max(0.).powf(1. / 2.2)) as u8);
                    depth[slot] = z;
                }
            }
        }
    }
    let mut output = format!("P6\n{WIDTH} {HEIGHT}\n255\n").into_bytes();
    output.extend(pixels.into_iter().flatten());
    let path = directory.join(format!("people-{seed}-{habitat:?}-{yaw}.ppm"));
    std::fs::write(path, output).unwrap();
}
