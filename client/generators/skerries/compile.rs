//! Offline island palette, footing and topology checks. No glTF or image
//! decoder is needed to reproduce a release from the compact scan measurements.
use crate::bank::{self, Kind, Outcrop};
use lab_paint::{Paint, Vec3, v};
use std::collections::BTreeSet;

const SCANS: &[u8] = include_bytes!("scans.bin");

// Measured diffuse value, green cast, upward slope, signed relief and
// proximity to the embedded foot. These are local, independent of sun azimuth.
fn pigment(samples: [u8; 5]) -> [u8; 5] {
    let [value, green, up, relief, foot] = samples.map(|v| v as f32 / 255.);
    let relief = 2. * relief - 1.;
    let recess = (-relief).max(0.);
    let tone =
        (0.46 + 0.60 * (2. * value - 1.) + 0.17 * relief + 0.14 * up - 0.15 * foot).clamp(0., 1.);
    // Indigo clefts through slate to the split limestone on exposed lips.
    let stops = [
        (0., v(38., 57., 71.)),
        (0.28, v(76., 86., 91.)),
        (0.52, v(129., 123., 113.)),
        (0.76, v(168., 148., 117.)),
        (1., v(226., 198., 135.)),
    ];
    let &[(lo, a), (hi, b)] = stops
        .array_windows()
        .find(|pair| tone <= pair[1].0)
        .unwrap();
    let stone = a.lerp(b, (tone - lo) / (hi - lo));
    let lichen = green * (0.32 + 0.68 * up);
    let moss = v(42., 57., 42.) + v(115., 110., 38.) * tone.max(0.08);
    let [r, g, b] = stone
        .lerp(moss, 0.85 * lichen)
        .to_array()
        .map(|c| c.round() as u8);
    let contact = 0.49 * recess + 0.42 * foot;
    let damp = 0.32 * recess + 0.45 * foot + 0.16 * lichen;
    [
        r,
        g,
        b,
        (contact * 255.).round() as u8,
        (damp * 255.).round() as u8,
    ]
}

fn grade() -> Vec<u8> {
    let mut body = SCANS.to_vec();
    // Both formats share the frame and indexed shape. Replace just the five
    // measured channels with RGB, occlusion and water retention.
    let (&mut count, mut rest) = body.split_first_mut().unwrap();
    for _ in 0..count {
        rest = &mut rest[3..]; // kind and embed depth
        for _ in bank::BUDGET {
            let n = u16::from_le_bytes(rest[..2].try_into().unwrap()) as usize;
            let tris = u16::from_le_bytes(rest[2..4].try_into().unwrap()) as usize;
            let (vertices, tail) = rest[4..].split_at_mut(bank::VERTEX_BYTES * n);
            for vertex in vertices.as_chunks_mut::<{ bank::VERTEX_BYTES }>().0 {
                let samples: &mut [u8; 5] = (&mut vertex[9..]).try_into().unwrap();
                *samples = pigment(*samples);
            }
            rest = &mut tail[6 * tris..];
        }
    }
    assert!(rest.is_empty());
    body
}

// Shoot a vertical line through each probe. The nearest intersections above
// and below the intended ground line must enclose it with 80 mm to spare.
fn footing(paint: &Paint, bury: f32) {
    for x in [-0.15, 0., 0.15] {
        for z in [-0.15, 0., 0.15] {
            let mut below = f32::NEG_INFINITY;
            let mut above = f32::INFINITY;
            let mut winding = 0.;
            for tri in paint.indices.as_chunks::<3>().0 {
                let [a, b, c] = tri.map(|i| Vec3::from(paint.points[i as usize]));
                let (ab, ac, q) = (b - a, c - a, v(x, 0., z) - a);
                let area = ab.cross(ac).y;
                if area == 0. {
                    continue;
                }
                let s = q.cross(ac).y / area;
                let t = ab.cross(q).y / area;
                if s < 0. || t < 0. || s + t > 1. {
                    continue;
                }
                let y = a.y + s * ab.y + t * ac.y;
                if y > bury {
                    above = above.min(y);
                    winding += area.signum();
                } else {
                    below = below.max(y);
                }
            }
            assert!(
                winding == 1. && below < bury - 0.08 && above > bury + 0.08,
                "unsupported foot at ({x}, {z}): {below}..{above} around {bury}"
            );
        }
    }
}

fn solid(paint: &Paint, rock: &Outcrop) -> f32 {
    let mut edges = BTreeSet::new();
    let mut volume = 0.;
    let mut min = Vec3::splat(f32::INFINITY);
    let mut max = -min;
    for (i, &point) in paint.points.iter().enumerate() {
        let p = Vec3::from(point);
        min = min.min(p);
        max = max.max(p);
        assert!(p.x.hypot(p.z) <= rock.radius + 1e-6);
        assert!((Vec3::from(paint.normals[i]).length() - 1.).abs() < 1e-5);
        let [surface, damp] = paint.detail[i];
        assert!((1. ..=1.5).contains(&surface) && (0. ..=1.).contains(&damp));
        assert_eq!(paint.colors[i][3], 1.);
    }
    assert_eq!(min, v(-1., 0., -rock.half_depth));
    assert_eq!(max, v(1., rock.height, rock.half_depth));
    for tri in paint.indices.as_chunks::<3>().0 {
        let [a, b, c] = tri.map(|i| Vec3::from(paint.points[i as usize]));
        let cross = (b - a).cross(c - a);
        assert!(cross.length() > 1e-6);
        volume += a.dot(cross);
        for &i in tri {
            assert!(cross.dot(Vec3::from(paint.normals[i as usize])) > 0.);
        }
        // Weld only for this check. A split normal must not open a seam.
        let [a, b, c] = [a, b, c].map(|p| p.to_array().map(f32::to_bits));
        for edge in [(a, b), (b, c), (c, a)] {
            assert!(
                edges.insert(edge),
                "multiple faces on the same directed edge"
            );
        }
    }
    assert!(
        edges.iter().all(|&(a, b)| edges.contains(&(b, a))),
        "open mesh"
    );
    assert!(volume > 0.);
    footing(paint, rock.bury);
    volume / 6.
}

fn certify(body: &[u8]) {
    let forms = bank::decode(body).expect("invalid skerries");
    for kind in [Kind::Crag, Kind::Ledge, Kind::Talus] {
        assert!(forms.iter().any(|form| form.kind == kind));
    }
    for rock in forms {
        let near = solid(&rock.near, &rock);
        let far = solid(&rock.far, &rock);
        assert!((near - far).abs() < 0.08 * near);
        assert!(rock.near.indices.len() >= 4 * rock.far.indices.len());
        println!(
            "{:?}  {:.3} m high, half-depth {:.3}, radius {:.3}, bury {:.3} m, {}/{} triangles",
            rock.kind,
            rock.height,
            rock.half_depth,
            rock.radius,
            rock.bury,
            rock.near.indices.len() / 3,
            rock.far.indices.len() / 3
        );
    }
}

fn pack() -> Vec<u8> {
    let body = grade();
    certify(&body);
    let mut bytes = bank::MAGIC.to_vec();
    bytes.extend(body);
    bytes.extend(blake3::hash(&bytes).as_bytes());
    assert!(bytes.len() <= bank::LIMIT);
    bytes
}

pub fn build() {
    std::fs::write(std::env::args_os().nth(1).expect("output path"), pack()).unwrap();
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn same_scan_keeps_water_in_a_cleft_and_bleaches_on_a_ridge() {
        let cleft = pigment([128, 70, 100, 0, 30]);
        let rim = pigment([128, 70, 100, 255, 30]);
        assert!(rim[0] > cleft[0] + 40);
        assert!(rim[3] < cleft[3] && rim[4] < cleft[4]);
        let lichen = pigment([128, 255, 100, 255, 30]);
        assert!(lichen[0] < rim[0] && lichen[4] > rim[4]);
        let bright = pigment([200, 70, 100, 255, 30]);
        assert!(bright[0] > rim[0]);
        assert_eq!(bright[3..], rim[3..]);
    }

    #[test]
    fn release_reader_preserves_both_solids_and_rejects_damage() {
        let bytes = pack();
        let read = |data| wire::content::read("skerries", data, bank::MAGIC, bank::LIMIT);
        let body = read(bytes.clone().leak()).unwrap();
        assert_eq!(&*body, grade());
        let mut corrupt = bytes;
        corrupt[18] ^= 1;
        assert!(read(corrupt.leak()).is_err());
        assert!(bank::decode(&body[..body.len() - 1]).is_err());
        let mut invalid = body.to_vec();
        invalid[4..6].fill(255);
        assert!(bank::decode(&invalid).is_err());
        invalid = body.to_vec();
        invalid.push(0);
        assert!(bank::decode(&invalid).is_err());
    }
}
