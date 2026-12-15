use super::*;

fn animal(seed: u64, x: f32, z: f32) -> wire::Actor {
    wire::Actor {
        pos: wire::p(x, z),
        y: wire::region::height(seed, x, z),
        alive: true,
        ..wire::Actor::default()
    }
}

fn legs(i: usize, joint: Joint) -> Part {
    Part::Leg {
        side: SIDES[i % 2],
        fore: SIDES[i / 2],
        joint,
    }
}

#[test]
fn walk_and_trot_have_stationary_contacts_and_clear_the_ground() {
    let mut highest_stretch = 1_f32;
    let mut contacts = 0;
    for (hunter, speed) in [
        (false, 0.51),
        (false, 1.7),
        (false, 2.72),
        (true, 0.52),
        (true, 2.6),
    ] {
        let mut pinned = 0;
        let mut n = 0;
        for &seed in wire::worlds::installed().iter().step_by(13) {
            let mut view = wire::View::default();
            let mut motion = Motion::default();
            let mut before = [Vec3::ZERO; 4];
            for frame in 0..240 {
                let t = frame as f32 / 60.;
                let packet_time = (frame / 2) as f32 / wire::HZ as f32;
                let actor = animal(seed, 0., 11. + packet_time * speed);
                if hunter {
                    view.hunter = actor;
                } else {
                    view.goat = actor;
                }
                // The movement flag alone never drives a step.
                motion.update(&view, hunter, t, seed);
                let mut grounded = 0;
                for (i, last) in before.iter_mut().enumerate() {
                    let leg = motion.pose(legs(i, Joint::Lower)).unwrap();
                    let foot = motion.pose(legs(i, Joint::End)).unwrap();
                    assert!(leg.rotation.is_normalized());
                    let ankle = leg.transform_point(-Y * LEG);
                    assert!(ankle.distance(foot.translation) < 0.00002);
                    highest_stretch = highest_stretch.max(leg.scale.y / leg.scale.x);
                    let p = foot.translation;
                    let gap = p.y - wire::region::height(seed, p.x, -p.z);
                    let depth = gap * (foot.rotation * Y).y / foot.scale.y;
                    let pad = if hunter { 0.065 } else { 0.05 };
                    grounded += usize::from(depth <= pad + 0.002);
                    if frame > 60 {
                        n += 1;
                        if *last == p {
                            pinned += 1;
                            contacts += 1;
                            assert!((depth - pad).abs() < 0.00001);
                        }
                    }
                    *last = p;
                }
                if speed < 1. {
                    assert!(
                        grounded >= 2,
                        "only {grounded} grounded feet on walk frame {frame}"
                    );
                }
            }
        }
        let ratio = pinned as f32 / n as f32;
        eprintln!("hunter {hunter} at {speed} m/s, stance {ratio:.3}");
        if speed < 1. {
            assert!((0.48..0.79).contains(&ratio));
        } else {
            assert!((0.28..0.62).contains(&ratio));
        }
    }
    eprintln!("{contacts} stationary contacts, greatest segment ratio {highest_stretch}");
    assert!(highest_stretch < 1.12);
}

#[test]
fn wrapping_a_heading_does_not_startle_the_animal() {
    let seed = wire::worlds::installed()[0];
    for hunter in [false, true] {
        let mut a = Motion::default();
        let mut b = Motion::default();
        let mut view = wire::View::default();
        for frame in 0..80 {
            let time = frame as f32 / 60.;
            let mut body = animal(seed, 0., 14.);
            body.yaw = PI - 0.1 + time * 0.75;
            view.goat = body;
            view.hunter = body;
            a.update(&view, hunter, time, seed);
            body.yaw = (body.yaw + PI).rem_euclid(TAU) - PI;
            view.goat = body;
            view.hunter = body;
            b.update(&view, hunter, time, seed);
            for part in [Part::Head, Part::Body] {
                let x = a.pose(part).unwrap();
                let y = b.pose(part).unwrap();
                let error = (x.rotation * F).distance(y.rotation * F);
                assert!(
                    error < 0.002,
                    "hunter={hunter} changed gaze on frame {frame}, error={error}"
                );
            }
        }
    }
}

#[test]
fn fruit_drives_the_muzzle_and_jaw_and_alarm_breaks_contact() {
    let seed = wire::worlds::id(0);
    let mut view = wire::View {
        goat: animal(seed, 0., 14.),
        apple: Some(wire::p(0., 14.52)),
        feeding: true,
        ..wire::View::default()
    };
    let mut motion = Motion::default();
    let mut opening = 0_f32;
    for frame in 0..60 {
        motion.update(&view, false, frame as f32 / 60., seed);
        let head = motion.pose(Part::Head).unwrap();
        let jaw = motion.pose(Part::Jaw).unwrap();
        let bite = head.transform_point(F * 0.267 - Y * 0.152);
        let q = view.apple.unwrap();
        let target = at(q, wire::region::height(seed, q.x, q.z) + 0.12);
        assert!(bite.distance(target) < 0.08, "{bite} at {q:?}");
        opening = opening.max(head.rotation.angle_between(jaw.rotation));
    }
    assert!(opening > 0.11);
    let ear = motion.pose(Part::Ear(-1.)).unwrap().rotation;
    view.scared = true;
    for frame in 60..90 {
        motion.update(&view, false, frame as f32 / 60., seed);
    }
    let head = motion.pose(Part::Head).unwrap();
    let jaw = motion.pose(Part::Jaw).unwrap();
    assert!(head.translation.y - view.goat.y > 0.88);
    assert!(head.rotation.angle_between(jaw.rotation) < 0.01);
    assert!(ear.angle_between(motion.pose(Part::Ear(-1.)).unwrap().rotation) > 0.5);
}

#[test]
fn orientation_leads_the_chest_and_respawn_releases_old_footprints() {
    let seed = wire::worlds::id(wire::worlds::COUNT - 1);
    let mut motion = Motion::default();
    let mut view = wire::View {
        hunter: animal(seed, 0., 14.),
        ..wire::View::default()
    };
    motion.update(&view, true, 0., seed);
    view.hunter.yaw = 0.82;
    motion.update(&view, true, 0.033, seed);
    let nose = motion.pose(Part::Head).unwrap().rotation * F;
    let chest = motion.pose(Part::Body).unwrap().rotation * F;
    assert!(nose.x > chest.x + 0.15);
    view.hunter.alive = false;
    motion.update(&view, true, 0.066, seed);
    assert!(motion.pose(Part::Body).is_none());
    view.hunter = animal(seed, 3., 18.);
    motion.update(&view, true, 0.1, seed);
    for i in 0..4 {
        let foot = motion.pose(legs(i, Joint::End)).unwrap();
        assert!((foot.translation.x - 3.).abs() < 0.20);
        assert!((foot.translation.z + 18.).abs() < 0.41);
    }
}

#[test]
fn two_animated_animals_fit_the_part_and_mesh_budget() {
    let mut parts = 0;
    let mut triangles = 0;
    for (mesh, f) in models() {
        if matches!(f.role, Role::Traveler(_)) {
            continue;
        }
        parts += 1;
        triangles += mesh.indices.len() / 3;
        assert!(mesh.points.iter().flatten().all(|x| x.is_finite()));
        assert!(mesh.normals.iter().flatten().all(|x| x.is_finite()));
    }
    eprintln!("{parts} parts with {triangles} triangles");
    assert!(parts <= 39 && triangles <= 5000);
}
