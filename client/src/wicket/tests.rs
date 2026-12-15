use super::*;
use wire::{p, region, valley};

#[test]
fn shutter_relief_stays_within_the_physical_leaf() {
    for i in 0..2 {
        let b = leaf(i);
        assert!(b.indices.len() / 3 <= 720);
        for [x, y, z] in b.points {
            assert!((PIN..=SPAN + 1e-5).contains(&x), "x={x}");
            assert!((-1e-5..=HEIGHT + 1e-5).contains(&y), "y={y}");
            assert!(z.abs() <= THICK * 0.5 + 1e-5, "z={z}");
        }
    }
}

#[test]
fn frames_and_ground_clear_the_swing_on_every_survey() {
    for &seed in wire::worlds::installed() {
        for &w in valley::wicket::sites(seed) {
            let b = frame(w);
            assert!(b.indices.len() / 3 <= 1_100);
            let down = v(w.outward.x, 0., w.outward.z);
            let along = Y.cross(down);
            let origin = v(w.center.x, w.base, w.center.z);
            // Every stationary triangle is above the door, behind the
            // uphill stop plane, outboard of a leaf, or inside a pin.
            // Check faces, not just vertices, to catch a spanning obstacle.
            let pad = THICK * 0.5 - 0.0004;
            for t in b.indices.as_chunks::<3>().0 {
                let corners = t.map(|i| {
                    let [x, y, z] = b.points[i as usize];
                    let q = v(x, y, -z) - origin;
                    v(q.dot(along), q.y, q.dot(down))
                });
                let clear = corners.iter().all(|q| q.y >= HEIGHT)
                    || corners.iter().all(|q| q.z <= -pad)
                    || [-1., 1.].into_iter().any(|sign| {
                        let x = |q: &Vec3| q.x * sign - (HALF - CLEAR);
                        corners.iter().all(|q| x(q) >= pad)
                            || corners.iter().all(|q| x(q).hypot(q.z) < PIN + 0.003)
                    });
                assert!(clear, "seed {seed}, blocked swing at {w:?}: {corners:?}");
            }
            // The leaf envelope includes the outermost hand rail.
            for i in 0..2 {
                let pin = w.hinge(i);
                for k in 0..=16 {
                    let tip = w.tip(i, FRAC_PI_2 * k as f32 / 16.);
                    let arm = (tip - pin).unit();
                    let edge = p(-arm.z, arm.x) * (THICK * 0.5);
                    for q in [tip + edge, tip - edge, pin + edge, pin - edge] {
                        let floor = region::height(seed, q.x, q.z);
                        assert!(floor < w.base, "seed {seed}, {w:?} at {q:?}");
                    }
                }
            }
        }
    }
}
