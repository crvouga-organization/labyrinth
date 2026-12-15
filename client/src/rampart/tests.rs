use super::*;
use std::collections::BTreeSet;

fn world([x, y, z]: [f32; 3]) -> Vec3 {
    v(x, y, -z)
}

#[test]
fn each_moving_relief_fits_the_physical_slab() {
    for &seed in wire::worlds::installed() {
        for (i, g) in valley::gates(seed).iter().enumerate() {
            let (x, z) = axes(g);
            let b = door(i, g);
            let mut low = LIFT;
            let mut high = 0.0_f32;
            for &point in &b.points {
                let a = world(point);
                assert!(a.dot(x).abs() <= g.half_width - 0.0099);
                assert!(a.dot(z).abs() <= 0.8001);
                low = low.min(a.y);
                high = high.max(a.y);
            }
            assert!(low.abs() < 0.0001 && (high - LIFT - 1.).abs() < 0.0001);
            assert!(b.len() <= 1700);
        }
    }
}

// Test complete triangles on separating planes, including both endpoints
// of travel. Three outside vertices alone can still span the opening.
fn clear(b: &Paint, gate: &Portal) {
    let (x, z) = axes(gate);
    let origin = v(gate.center.x, gate.base, gate.center.z);
    for t in b.indices.as_chunks::<3>().0 {
        let q = t.map(|j| world(b.points[j as usize]) - origin);
        let outside = |axis: Vec3, d: f32| {
            [axis, -axis]
                .iter()
                .any(|&a| q.iter().all(|p| p.dot(a) >= d - 0.001))
        };
        assert!(
            outside(x, gate.half_width)
                || (q.iter().all(|p| p.y >= LIFT) && outside(z, 0.8))
                || q.iter().all(|p| p.y >= LIFT * 2. + 1.),
            "moving volume pierced: {q:?}"
        );
    }
}

#[test]
fn both_frames_leave_the_passage_and_complete_sweep_clear() {
    for &seed in wire::worlds::installed() {
        let walls = valley::walls(seed);
        let profiles = stone::profiles(seed);
        for (i, g) in valley::gates(seed).iter().enumerate() {
            for detail in [true, false] {
                let mut b = Paint::default();
                frame(&mut b, i, g, walls, detail);
                clear(&b, g);
                for face in [-1., 1.] {
                    let c = lamp_center(seed, i, face);
                    assert!(b.points.iter().any(|&q| (world(q) - c).length() < 0.45));
                }
            }
            for (r, profile) in walls
                .iter()
                .zip(profiles.clone())
                .filter(|(r, _)| abutment(g, r).is_some())
            {
                assert_eq!(profile.growth, 0);
                let (a, b) = pair(seed, r, profile);
                clear(&a, g);
                clear(&b, g);
            }
        }
    }
}

fn pair(seed: u64, block: &Block, fit: bedding::Fit) -> (Paint, Paint) {
    let (mut a, mut b) = (Paint::default(), Paint::default());
    stone::place(block, fit, &valley::lock::site(seed), &mut a, &mut b);
    (a, b)
}

#[test]
fn lock_walls_back_both_guides_without_sharing_their_faces() {
    for &seed in wire::worlds::installed() {
        let lock = valley::lock::site(seed);
        for g in [lock.gate, lock.shortcut] {
            let across = p(g.outward.z, -g.outward.x);
            let mut sides = [false; 2];
            for (r, profile) in valley::walls(seed)
                .iter()
                .zip(stone::profiles(seed))
                .filter(|(r, _)| abutment(&g, r).is_some())
            {
                let center = (r.center - g.center).dot(across);
                sides[usize::from(center > 0.)] = true;
                let outer = center.abs() + bedding::axes(r).0.len();
                let (near, far) = pair(seed, r, profile);
                for mesh in [near, far] {
                    let mut low = f32::INFINITY;
                    let mut high = f32::NEG_INFINITY;
                    let mut top = f32::NEG_INFINITY;
                    for point in mesh.points {
                        let q = world(point);
                        let d = (p(q.x, q.z) - g.center).dot(across) * center.signum();
                        low = low.min(d);
                        high = high.max(d);
                        top = top.max(q.y);
                    }
                    assert!(
                        (low - g.half_width - 0.012).abs() < 0.0001
                            && (high - outer).abs() < 0.0001
                            && (top - r.top).abs() < 0.0001,
                        "world {seed} {g:?} {r:?} span {low}..{high}, crown {top}"
                    );
                }
            }
            assert_eq!(sides, [true, true], "world {seed} {g:?}");
        }
    }
}

fn check_fit(seed: u64, r: &Block, profile: bedding::Fit) {
    let (a, b) = pair(seed, r, profile);
    assert!(a.indices.len() <= 224 * 3 && b.indices.len() == 28 * 3);
    for (mesh, pad) in [(&a, 0.131), (&b, 0.0001)] {
        let mut crown = f32::NEG_INFINITY;
        let mut skirt = f32::INFINITY;
        for &pt in &mesh.points {
            let v = world(pt);
            assert!(v.is_finite() && r.contains(p(v.x, v.z), pad));
            crown = crown.max(v.y);
            skirt = skirt.min(v.y);
        }
        assert!((crown - r.top).abs() < 0.001, "{r:?}, crown {crown}");
        for i in -16..=16 {
            for end in [-1., 1.] {
                let t = i as f32 / 16.;
                for (u, w) in [(end, t), (t, end)] {
                    let q = r.center + p(u * r.half.x, w * r.half.z);
                    assert!(
                        skirt <= region::height(seed, q.x, q.z) - 0.235,
                        "open skirt {seed} {q:?}"
                    );
                }
            }
        }
        assert!(mesh.colors.iter().all(|c| c[3] == 1.));
        assert!(mesh.normals.iter().any(|n| n[1] > 0.3 && n[1] < 0.98));
        for t in mesh.indices.as_chunks::<3>().0 {
            let [a, b, c] = t.map(|index| Vec3::from(mesh.points[index as usize]));
            let n = Vec3::from(mesh.normals[t[0] as usize]);
            assert!(
                (b - a).cross(c - a).dot(n) > 0.,
                "inverted face {seed} {r:?} {t:?}"
            );
            // Check the edge as drawn, including the small taper inside
            // the surveyed footprint, against the ground on this page.
            for (u, v) in [(a, b), (b, c), (c, a)] {
                if u.y == skirt && v.y == skirt {
                    for t in [0., 0.25, 0.5, 0.75, 1.] {
                        let q = u.lerp(v, t);
                        assert!(
                            q.y < region::height(seed, q.x, -q.z),
                            "visible skirt {seed} {q:?}"
                        );
                    }
                }
            }
        }
    }
}

#[test]
fn fit_short_long_sloping_and_rotated_runs() {
    for &seed in wire::worlds::installed() {
        // Exercise real short, long and rotated runs. The compiler also
        // probes artificial slopes and fractional offsets independently.
        let profiles = stone::profiles(seed);
        let walls = valley::walls(seed);
        let mut forms = BTreeSet::new();
        for (r, fit) in walls.iter().zip(profiles) {
            let axis = r.half.x > r.half.z;
            let length = r.half.x.max(r.half.z);
            if !forms.insert((axis, [2.5, 4.5, 8.].partition_point(|&a| a < length))) {
                continue;
            }
            check_fit(seed, r, fit);
            let (near, far) = pair(seed, r, fit);
            let (again, distant) = pair(seed, r, fit);
            assert_eq!(near.points, again.points);
            assert_eq!(far.colors, distant.colors);
        }
    }
}

fn check_batches(seed: u64) {
    let mut expected = BTreeSet::new();
    let walls = valley::walls(seed);
    expected.extend(walls.iter().map(|b| region::key(b.center)));
    let gates = valley::gates(seed);
    expected.extend(gates.iter().map(|g| region::key(g.center)));
    let mut count = [0, 0];
    batches(
        &Layout {
            seed,
            ..Default::default()
        },
        |center, near, far| {
            let tile = region::key(center);
            assert!(expected.remove(&tile));
            assert_eq!(region::corner(tile) + p(16., 16.), center);
            assert!(near.len() > far.len() && far.len() != 0);
            count[0] += near.indices.len() / 3;
            count[1] += far.indices.len() / 3;
        },
    );
    assert!(expected.is_empty());
    let long = walls.iter().filter(|r| r.half.x.max(r.half.z) > 8.).count();
    assert!(count[0] <= (walls.len() - long) * 168 + long * 224 + gates.len() * 700);
    assert!(count[1] <= walls.len() * 28 + gates.len() * 180);
    eprintln!(
        "{seed}: {} blocks, {} near / {} far triangles",
        walls.len(),
        count[0],
        count[1]
    );
}

#[test]
fn one_pair_per_occupied_tile() {
    // Exercise every gate direction in this release. The extended sweep
    // below covers all remaining layouts without assuming seed aliases.
    let mut directions = BTreeSet::new();
    for &seed in wire::worlds::installed() {
        let n = valley::gates(seed)[0].outward;
        if directions.insert((n.x as i8, n.z as i8)) {
            check_batches(seed);
        }
    }
}

#[test]
#[ignore = "extended survey of every placement and both meshes"]
fn every_surveyed_block() {
    for &seed in wire::worlds::installed() {
        check_batches(seed);
        for (r, fit) in valley::walls(seed).iter().zip(stone::profiles(seed)) {
            check_fit(seed, r, fit);
        }
    }
}
