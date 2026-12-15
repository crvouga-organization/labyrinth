use super::*;

fn worker(index: usize) -> Resident {
    let mut r = Resident {
        id: index as u8,
        job: Job::Walk,
        ..default()
    };
    r.body.alive = true;
    r.body.moving = true;
    r
}

#[test]
fn every_fitting_has_continuous_skin_and_valid_inverse_binds() {
    let skins = read().unwrap();
    assert_eq!(skins.len(), FAMILIES);
    for skin in &skins {
        let mut influenced = [false; JOINTS];
        let mut blended = 0;
        for (joints, weights) in skin.joints.iter().zip(&skin.weights) {
            for (&j, &w) in joints.iter().zip(weights) {
                influenced[j as usize] |= w > 0.;
            }
            if weights[0] > 0. && weights[1] > 0. {
                blended += 1;
            }
        }
        for j in LEGS.iter().chain(&ARMS).flatten() {
            assert!(influenced[*j as usize]);
        }
        assert!(blended > 300, "only {blended} vertices blend across seams");
        let first = skin
            .mesh
            .points
            .iter()
            .map(|p| p[1])
            .fold(f32::INFINITY, f32::min);
        let last = skin
            .mesh
            .points
            .iter()
            .map(|p| p[1])
            .fold(f32::NEG_INFINITY, f32::max);
        assert!((0.0..0.01).contains(&first) && (1.6..2.1).contains(&last));
    }
}

#[test]
fn load_moves_the_pelvis_back_and_lowers_a_basket_without_moving_the_boots() {
    let rig = Rig::from_skin(1, &read().unwrap()[1]);
    let mut worker = worker(1);
    worker.body.pos = village(-0.5, -11.);
    worker.body.y = wire::region::height(7, worker.body.pos.x, worker.body.pos.z);
    worker.body.moving = false;
    worker.job = Job::Tend;
    let pose = |kg| {
        let mut actor = ActorMotion::default();
        let f = actor.sample(&worker, rig.scale, kg, 1. / 60.);
        actor.solve(f, &rig, 7, 4., None)
    };
    let unloaded = pose(0.);
    let heavy = pose(13.);
    for j in [BootL, BootR] {
        assert_eq!(unloaded[j as usize], heavy[j as usize]);
    }
    let translation = |j: Joint| heavy[j as usize].translation - unloaded[j as usize].translation;
    assert!(translation(Hip).z > 0.035);
    assert!(translation(Load).y < -0.04);
    for (i, arm) in ARMS.into_iter().enumerate() {
        let contact = heavy[Load as usize].transform_point(rig.handles[i]);
        assert!(contact.distance(heavy[arm[2] as usize].translation) < 0.077);
    }
}

#[test]
fn empty_basket_hangs_under_one_handle_and_lifts_to_receive_a_load() {
    let skins = read().unwrap();
    for i in [0, 1, 4, 9, 11] {
        let rig = Rig::from_skin(i, &skins[i]);
        let mut worker = worker(i);
        worker.body.pos = village(-0.5, -11.);
        worker.body.y = wire::port::floor(7, worker.body.pos);
        let mut actor = ActorMotion::default();
        let mut last = Vec3::ZERO;
        for n in 0..90 {
            let kg = if n < 10 { 0. } else { 5. };
            let f = actor.sample(&worker, rig.scale, kg, 1. / 60.);
            let pose = actor.solve(f, &rig, 7, n as f32 / 60., None);
            let basket = pose[Load as usize];
            let handle = basket.transform_point(rig.handles[1]);
            let wrist = pose[HandR as usize].translation;
            if n == 0 {
                let horizontal = (handle - basket.translation).with_y(0.);
                assert!(horizontal.length() < 0.01);
                assert!(basket.translation.x > 0.33);
            }
            if n > 0 {
                assert!(basket.translation.distance(last) < 0.09);
            }
            if n == 89 {
                assert!(basket.translation.x.abs() < 0.025);
                let other = basket.transform_point(rig.handles[0]);
                assert!(other.distance(pose[HandL as usize].translation) < 0.068);
            }
            assert!(
                handle.distance(wrist) < 0.074,
                "{n} hand distance {}",
                handle.distance(wrist)
            );
            last = basket.translation;
        }
    }
}

#[test]
fn both_hands_follow_the_measured_relic_even_mid_greeting() {
    let skins = read().unwrap();
    for i in [5, 8] {
        let rig = Rig::from_skin(i, &skins[i]);
        let mut worker = worker(i);
        worker.body.pos = village(-0.5, -11.);
        worker.body.y = wire::port::floor(7, worker.body.pos);
        worker.body.moving = false;
        worker.job = Job::Greet;
        worker.phase = 0.38;
        let mut actor = ActorMotion::default();
        for x in [-0.059, 0., 0.059] {
            let f = actor.sample(&worker, rig.scale, harbor::MASS, 1. / 60.);
            let center = v(
                x,
                harbor::GRIP_BASE + harbor::HALF_HEIGHT,
                -harbor::LOCAL_HANDS,
            );
            let pose = actor.solve(f, &rig, 7, 4., Some(center / rig.scale));
            for hand in [HandL, HandR] {
                let reach = pose[hand as usize].translation * rig.scale - center;
                assert!((reach.with_y(0.).length() - harbor::RADIUS).abs() < 0.019);
                assert!((reach.y - 0.059).abs() < 0.01);
            }
            for joint in [Load, Goods] {
                assert!(pose[joint as usize].scale.max_element() < 0.002);
            }
        }
    }
}

#[test]
fn a_greeting_or_a_scare_may_only_use_a_free_hand() {
    for (i, skin) in read().unwrap().iter().enumerate() {
        let rig = Rig::from_skin(i, skin);
        let mut r = worker(i);
        r.body.moving = false;
        r.body.pos = village(-0.5, -11.);
        r.body.y = wire::port::floor(7, r.body.pos);
        for kg in [0., 1., 9.] {
            for job in [Job::Greet, Job::Startled] {
                r.job = job;
                r.phase = 0.34;
                let mut actor = ActorMotion::default();
                let f = actor.sample(&r, rig.scale, kg, 1. / 60.);
                let pose = actor.solve(f, &rig, 7, 3., None);
                let open = pose[HandL as usize]
                    .rotation
                    .angle_between(pose[FingersL as usize].rotation);
                if kg == 0. && rig.can_sling() {
                    assert!(open > 0.6, "free hand {i} is clenched");
                } else {
                    assert!(open < 0.002, "gripping fingers {i} released");
                }
                for (k, j) in [HandL, HandR].into_iter().enumerate() {
                    let grip = pose[Load as usize].transform_point(rig.handles[k]);
                    let distance = grip.distance(pose[j as usize].translation);
                    if k == 0 && kg == 0. && rig.can_sling() {
                        assert!(distance > 0.3, "free arm {i} did not react");
                    } else {
                        assert!(
                            distance < 0.072,
                            "resident {i} released hand {k} by {distance} m"
                        );
                    }
                }
            }
        }
    }
}

#[test]
fn turning_into_a_climb_shortens_the_first_step_and_keeps_the_grip() {
    let skins = read().unwrap();
    let mut worst_clearance = 1f32;
    let mut worst_grip = 0f32;
    let mut worst_drift = 0f32;
    // Drive a start, a tight turn and a stop with authority-rate samples.
    // The client poses twice between samples. Test both turning directions.
    for (i, kg) in [(5, 0.), (8, 6.), (10, 10.)] {
        let rig = Rig::from_skin(i, &skins[i]);
        for sign in SIDES {
            let mut r = worker(i);
            let mut actor = ActorMotion::default();
            let mut last = [Vec3::ZERO; 2];
            let seed = 72841;
            r.body.pos = p(wire::lane(-66.), -66. - COUNTRY);
            for tick in 0..120 {
                let t = tick as f32 / HZ as f32;
                r.body.yaw = sign * (4.35 * t - 2.54).clamp(-2.54, 0.);
                let speed = ((t - 0.18) * 2.35)
                    .clamp(0., 1.39)
                    .min(((2.6 - t) * 3.5).max(0.));
                let moved = speed / HZ as f32;
                r.body.pos = r.body.pos + forward(r.body.yaw) * moved;
                r.body.y = wire::port::floor(seed, r.body.pos);
                r.body.moving = moved > 0.003;
                r.phase = (r.phase + moved / 1.31).fract();
                for _ in 0..2 {
                    let f = actor.sample(&r, rig.scale, kg, 0.5 / HZ as f32);
                    let pose = actor.solve(f, &rig, seed, t, None);
                    let toes = [BootL, BootR].map(|j| {
                        f.root
                            .transform_point(pose[j as usize].transform_point(feet::TOE))
                    });
                    if tick > 0 {
                        let drift = toes[0].distance(last[0]).min(toes[1].distance(last[1]));
                        worst_drift = worst_drift.max(drift);
                    }
                    worst_clearance = worst_clearance.min(pose[Hip as usize].translation.y);
                    for (k, j) in [HandL, HandR].into_iter().enumerate() {
                        let grip = pose[Load as usize].transform_point(rig.handles[k]);
                        worst_grip = worst_grip.max(grip.distance(pose[j as usize].translation));
                    }
                    last = toes;
                }
            }
        }
    }
    assert!(worst_clearance > 0.68, "lowest pelvis {worst_clearance} m");
    assert!(
        worst_grip < 0.072,
        "greatest wrist to handle separation {worst_grip} m"
    );
    assert!(
        worst_drift < 0.001,
        "largest contact displacement {worst_drift} m"
    );
}

#[test]
fn steps_on_the_bank_hold_one_support_through_stop_and_turn() {
    let skins = read().unwrap();
    let mut worst = 0_f32;
    let mut worst_reach = 0_f32;
    let mut samples = 0;
    for seed in [7, 19837, 72841] {
        for hz in [30, 60, 120] {
            for index in [1, 2, 10] {
                let rig = Rig::from_skin(index, &skins[index]);
                let mut actor = ActorMotion::default();
                let mut last = [Vec3::ZERO; 2];
                let mut lifted = [false; 2];
                let mut r = worker(index);
                let mut soles = [Vec3::ZERO; 2];
                for frame in 0..hz * 7 {
                    let t = frame as f32 / hz as f32;
                    let walk = t.min(4.8);
                    let z = -67.5 + walk * 1.32 - 0.35 * ((t - 4.8) * 2.).clamp(0., 1.);
                    r.body.pos = p(wire::lane(z), z - COUNTRY);
                    r.body.y = wire::port::floor(seed, r.body.pos);
                    r.body.yaw = (p(wire::lane(z + 0.1), z + 0.1) - p(wire::lane(z), z)).yaw()
                        + 2.17 * (t - 4.8).clamp(0., 1.);
                    r.phase = (t * 1.12).fract();
                    r.job = if t < 4.8 { Job::Walk } else { Job::Startled };
                    r.body.moving = t < 4.8;
                    let f = actor.sample(&r, rig.scale, 9., 1. / hz as f32);
                    let pose = actor.solve(f, &rig, seed, t, None);
                    for bone in &pose {
                        assert!(
                            bone.translation.is_finite()
                                && bone.rotation.is_finite()
                                && bone.scale.is_finite()
                        );
                    }
                    for (i, [a, b, c]) in LEGS.into_iter().enumerate() {
                        let ankle = pose[c as usize];
                        let q = f.root.transform_point(ankle.translation);
                        let h = q.y - wire::port::floor(seed, p(q.x, -q.z));
                        assert!(h > 0.047 && h < 0.33, "clearance {h} at {frame} on {seed}");
                        soles[i] = f.root.transform_point(ankle.transform_point(feet::TOE));
                        lifted[i] |= h > 0.132;
                        let shin = pose[b as usize].translation.distance(ankle.translation);
                        let thigh = pose[a as usize]
                            .translation
                            .distance(pose[b as usize].translation);
                        for (actual, from, to) in [(shin, b, c), (thigh, a, b)] {
                            let target =
                                rig.pivots[from as usize].distance(rig.pivots[to as usize]);
                            worst_reach = worst_reach.max((actual - target).abs());
                        }
                    }
                    if frame > 0 {
                        let drift = soles[0].distance(last[0]).min(soles[1].distance(last[1]));
                        worst = worst.max(drift);
                        samples += 1;
                    }
                    last = soles;
                }
                assert_eq!(lifted, [true, true]);
            }
        }
    }
    println!("{samples} samples, worst support drift {worst} m, worst reach error {worst_reach} m");
    assert!(worst < 0.001);
    assert!(worst_reach < 0.012);
}
