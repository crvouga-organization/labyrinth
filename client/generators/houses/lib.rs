//! Metre-scale bays built once for each lot. No Bevy or desktop dependency.
mod front;
type Point = [f32; 3];
#[derive(Clone, Copy, Debug)]
pub struct Lot {
    pub half: f32,
    pub height: f32,
    pub seed: u64,
    pub sage: bool,
    pub downhill: bool,
}
pub const VARIANTS: u64 = 4;
pub fn lots(seed: u64) -> Vec<Lot> {
    wire::terrain::homes()
        .into_iter()
        .enumerate()
        .map(|(i, house)| {
            let p = house.center;
            Lot {
                half: house.half.z,
                height: house.top - wire::ground(p.x, p.z),
                seed: wire::stream(seed, i as u64 + 101),
                sage: matches!(i, 0 | 3 | 5 | 6 | 8),
                downhill: p.z + wire::COUNTRY > -50.,
            }
        })
        .collect()
}
#[derive(Default)]
pub struct Facade {
    pub faces: Vec<(u32, Vec<Point>)>,
}
fn add(a: Point, b: Point) -> Point {
    std::array::from_fn(|i| a[i] + b[i])
}
fn scale(a: Point, k: f32) -> Point {
    a.map(|x| x * k)
}
fn cross([x, y, z]: Point, [a, b, c]: Point) -> Point {
    [y * c - z * b, z * a - x * c, x * b - y * a]
}
fn len(a: Point) -> f32 {
    (a[0] * a[0] + a[1] * a[1] + a[2] * a[2]).sqrt()
}

impl Facade {
    fn face(&mut self, p: &[Point], c: u32) {
        assert!(p.len() >= 3 && c <= 0xffffff);
        self.faces.push((c, p.to_vec()))
    }
    // Extrude once offline. The gallery and the baked artifact share the same polygons.
    fn solid(&mut self, o: Point, axes: [Point; 3], c: u32) {
        for i in 0..3 {
            for s in [-0.5, 0.5] {
                let q = add(o, scale(axes[i], s));
                let a = scale(axes[(i + 1) % 3], s);
                let b = scale(axes[(i + 2) % 3], 0.5);
                self.face(
                    &[[-1., -1.], [1., -1.], [1., 1.], [-1., 1.]]
                        .map(|[x, y]| add(q, add(scale(a, x), scale(b, y)))),
                    c,
                );
            }
        }
    }
    fn slab(&mut self, q: Point, [w, h, d]: Point, c: u32) {
        assert!(w > 0. && h > 0. && d > 0., "inverted slab {q:?}");
        self.solid(q, [[w, 0., 0.], [0., h, 0.], [0., 0., d]], c)
    }
    fn beam(&mut self, a: Point, b: Point, t: f32, c: u32) {
        let along = add(b, scale(a, -1.));
        let r = cross(
            along,
            if along[2].abs() < 0.9 * len(along) {
                [0., 0., 1.]
            } else {
                [0., 1., 0.]
            },
        );
        let r = scale(r, t / len(r));
        self.solid(
            scale(add(a, b), 0.5),
            [along, r, scale(cross(along, r), 1. / len(along))],
            c,
        )
    }
    pub fn triangles(&self) -> usize {
        self.faces.iter().map(|(_, p)| p.len() - 2).sum()
    }
    pub fn make(lot: Lot) -> Self {
        let mut b = Self::default();
        front::facade(&mut b, lot);
        for (_, p) in &b.faces {
            for &[x, y, z] in p {
                assert!(
                    x.abs() <= lot.half + 0.09
                        && (-0.08..=lot.height + 0.10).contains(&y)
                        && (-0.09..=0.53).contains(&z),
                    "outside facade envelope at {x},{y},{z} in {lot:?}. Check front.rs and run cargo test -p houses"
                );
            }
            for w in p[1..].windows(2) {
                let a = add(w[0], scale(p[0], -1.));
                let c = add(w[1], scale(p[0], -1.));
                assert!(
                    len(cross(a, c)) > 1e-8,
                    "degenerate face at {p:?} in {lot:?}"
                );
            }
        }
        assert!(
            (12..=1800).contains(&b.triangles()),
            "{} triangles in {lot:?}. Trim secondary details and run cargo test -p houses",
            b.triangles()
        );
        b
    }
}
pub fn bake(seed: u64) -> Vec<u8> {
    let lots: Vec<_> = lots(seed)
        .into_iter()
        .map(|lot| Facade::make(lot).faces)
        .collect();
    bincode::serialize(&lots).unwrap()
}
#[test]
fn district_batch() {
    assert_eq!(bake(7), bake(7));
    assert_ne!(bake(7), bake(8));
    let mut peak = 0;
    for seed in 0..100 {
        for lot in lots(seed) {
            peak = peak.max(Facade::make(lot).triangles());
        }
    }
    println!("1000 elevations, peak {peak} triangles");
}
