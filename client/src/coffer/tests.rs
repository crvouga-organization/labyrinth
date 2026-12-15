use super::*;
use wire::{Actor, harbor, p, worlds};

fn fixture() -> (Layout, View) {
    let map = Layout {
        seed: worlds::id(0),
        prize: p(0., 47.),
        ..Layout::default()
    };
    let mut view = View::default();
    view.cargo.item = Actor {
        pos: map.prize,
        y: footing(&map).y + REST,
        alive: true,
        ..Actor::default()
    };
    (map, view)
}

#[test]
fn one_changed_lid_tick_moves_the_cover_and_keeps_the_same_prize_clear() {
    let (map, closed) = fixture();
    let base = footing(&map);
    let pivot = base + v(0., RIM, -H.z);
    let cover = Hinge {
        pivot,
        piece: Piece::Cover,
    };
    let pull = Hinge {
        pivot,
        piece: Piece::Pull,
    };
    let wood = joinery::cover();
    let ring = joinery::pull();
    let mut previous = -1.;
    for tick in 0..=OPEN {
        let mut view = closed.clone();
        view.crossing.lid = tick;
        let angle = travel(&view);
        assert!(angle > previous && angle == lid_angle(tick));
        previous = angle;
        let lid = cover.pose(angle);
        let handle = pull.pose(angle);
        assert_eq!(lid.translation, pivot);
        assert_eq!(handle.rotation, Quat::IDENTITY);
        assert_eq!(
            handle.translation,
            lid.transform_point(v(0., PULL_HEIGHT, 2. * H.z + PIN))
        );
        assert_eq!(view.cargo.item.pos, closed.cargo.item.pos);
        assert_eq!(view.cargo.item.y, closed.cargo.item.y);

        // In the moving lid frame, every corner of a box enclosing the
        // entire rolled cylinder stays below the roof and inside the front
        // wall until it clears the opening. Include the initial settle gap.
        for h in [REST, REST + 2. * harbor::HALF_HEIGHT + 0.015] {
            for z in [-harbor::RADIUS, harbor::RADIUS] {
                let q = lid.rotation.inverse() * (base + v(0., h, z) - pivot);
                assert!(q.y < CROWN - RIM - WALL);
                assert!(q.z < 2. * H.z - WALL);
                if q.y > 0. {
                    assert!(q.z > WALL);
                }
            }
        }
        for (mesh, tr) in [(&wood, lid), (&ring, handle)] {
            for &point in &mesh.points {
                let q = tr.transform_point(Vec3::from(point)) - base;
                assert!(q.x.abs() <= 0.67 && (-1.23..=0.57).contains(&q.z));
                assert!((0.0..=1.55).contains(&q.y), "sweep at {tick} {q:?}");
                if (REST..=REST + 2. * harbor::HALF_HEIGHT + 0.015).contains(&q.y) {
                    assert!(
                        q.x.hypot(q.z) > harbor::RADIUS,
                        "interference at {tick} {q:?}"
                    );
                }
            }
        }
    }
    let lip = v(0., 0., 2. * H.z);
    let shut = cover.pose(travel(&closed)).transform_point(lip);
    let open = cover.pose(previous).transform_point(lip);
    assert!((shut.z - base.z - H.z).abs() < 0.001);
    assert!(open.z < pivot.z && open.y > shut.y + 0.9);
}

#[test]
fn a_saved_carrier_or_a_won_voyage_cannot_close_the_empty_case() {
    let (_, mut view) = fixture();
    assert_eq!(travel(&view), 0.);
    for grip in [
        Grip::Player(0),
        Grip::Resident(0),
        Grip::Stowing(0),
        Grip::Secured,
    ] {
        view.cargo.grip = grip;
        assert_eq!(travel(&view), lid_angle(OPEN));
    }
    view.cargo.grip = Grip::Free;
    view.found = true;
    assert_eq!(travel(&view), lid_angle(OPEN));
    view.found = false;
    view.won = true;
    assert_eq!(travel(&view), lid_angle(OPEN));
}

#[test]
fn the_open_box_has_a_resting_surface_and_no_second_relic() {
    let case = joinery::case();
    let mut count = 0;
    for mesh in [&case, &joinery::cover(), &joinery::pull()] {
        assert!(mesh.points.iter().flatten().all(|v| v.is_finite()));
        assert!(mesh.normals.iter().flatten().all(|v| v.is_finite()));
        assert!(mesh.indices.iter().all(|&i| (i as usize) < mesh.len()));
        count += mesh.indices.len() / 3;
    }
    assert!(count < 3500, "{count} triangles");
    assert!(
        case.points
            .iter()
            .any(|&[_, y, _]| (y - REST).abs() < 0.0001)
    );
    assert!(
        case.points
            .iter()
            .all(|&[x, y, z]| { y <= REST + 0.002 || x.hypot(z) > harbor::RADIUS })
    );
}
