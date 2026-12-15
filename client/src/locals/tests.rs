use super::*;

mod contact;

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
fn a_full_turn_of_heading_cannot_twist_a_carrier_away_from_their_feet() {
    let rig = Rig::from_skin(3, &read(7).unwrap()[3]);
    let mut motions = [ActorMotion::default(), ActorMotion::default()];
    let mut r = worker(3);
    r.body.pos = wire::terrain::town::stall(0);
    let dt = 1. / HZ as f32;
    for tick in 0..100 {
        let yaw = PI - 0.24 + tick as f32 * 0.018;
        r.body.pos = r.body.pos + forward(yaw) * dt;
        r.body.y = wire::port::floor(0, r.body.pos);
        r.phase = (r.phase + dt / 1.26).fract();
        let mut solve = |i: usize, heading: f32| {
            r.body.yaw = heading;
            let frame = motions[i].sample(&r, rig.scale, 10., dt);
            motions[i].solve(frame, &rig, 0, tick as f32 * dt, None)
        };
        let a = solve(0, yaw);
        let b = solve(1, yaw - TAU);
        for part in [Chest, Head, Load, HandL, HandR] {
            let (x, y) = (a[part as usize], b[part as usize]);
            let error = (x.rotation * Z).distance(y.rotation * Z);
            assert!(
                error < 0.002,
                "{part:?} turned on wrap at {yaw} radians: {error}"
            );
            assert!(x.translation.distance(y.translation) < 0.002);
        }
    }
}

#[test]
fn both_irises_face_out_of_the_skull() {
    for (id, skin) in read(7).unwrap().iter().enumerate() {
        for iris in [IrisL, IrisR] {
            let mut gaze = 0.;
            let mut points = 0;
            for (normal, joints) in skin.mesh.normals.iter().zip(&skin.joints) {
                if joints[0] as usize == iris as usize {
                    gaze -= normal[2];
                    points += 1;
                }
            }
            assert!(gaze > 0.45 * points as f32, "resident {id} {iris:?}");
        }
    }
}

#[test]
fn a_loaded_carrier_braces_for_the_next_foothold_before_contact() {
    // A controlled pose comparison on two collision surfaces. This does
    // not send a villager to the waterworks during play.
    let rig = Rig::from_skin(4, &read(7).unwrap()[4]);
    let mut climb = ActorMotion::default();
    let mut level = ActorMotion::default();
    let mut r = worker(4);
    let mut lifted = false;
    let dt = 1. / 60.;
    for i in 0..90 {
        let distance = i as f32 * dt;
        r.phase = (distance / 1.24).fract();
        let mut walk = |motion: &mut ActorMotion, z: f32| {
            r.body.pos = p(0., z + distance);
            r.body.y = wire::port::floor(0, r.body.pos);
            let frame = motion.sample(&r, rig.scale, 12., dt);
            motion.solve(frame, &rig, 0, distance, None)
        };
        let flat = walk(&mut level, RAMP_END + 3.);
        let slope = walk(&mut climb, RAMP_START - 0.64);
        if climb.feet.rise > 0.007 && climb.feet.grade.abs() < 0.002 {
            let pitch = |pose: &[Transform; JOINTS]| (pose[Chest as usize].rotation * Y).z;
            assert!(pitch(&slope) < pitch(&flat) - 0.004);
            lifted = true;
        }
    }
    assert!(
        lifted,
        "no uphill prediction before the support sole reached the ramp"
    );
}

#[test]
fn a_reply_opens_the_lips_only_during_the_audible_vowel() {
    let id = RESIDENTS - 1;
    let rig = Rig::from_skin(id, &read(7).unwrap()[id]);
    let mut r = worker(id);
    r.body.moving = false;
    r.body.pos = wire::terrain::town::stall(0);
    r.body.y = wire::port::floor(0, r.body.pos);
    let dt = 1. / HZ as f32;
    for job in [Job::Greet, Job::Startled] {
        let cue = crate::sound::ResidentVoice::onset(id, Job::Walk, job).unwrap();
        let mut actor = ActorMotion::default();
        r.job = Job::Walk;
        actor.sample(&r, rig.scale, 0., dt);
        r.job = job;
        // Keep the greeting gesture at onset to isolate the voice.
        let mut widest = 0_f32;
        for tick in 0..=HZ {
            let time = tick as f32 * dt;
            let frame = actor.sample(&r, rig.scale, 0., dt);
            let pose = actor.solve(frame, &rig, 0, time, None);
            let jaw = pose[Mouth as usize].scale.y;
            widest = widest.max(jaw);
            let audible = cue.envelope(time).is_some_and(|(_, open)| open > 0.20);
            assert_eq!(jaw > 1., audible, "{time}s, {job:?} opens {jaw}");
        }
        assert!(widest > 1.9);
        // Joining a live reply in progress must not repeat its onset.
        let mut newcomer = ActorMotion::default();
        for tick in 0..=HZ {
            let frame = newcomer.sample(&r, rig.scale, 0., dt);
            let pose = newcomer.solve(frame, &rig, 0, tick as f32 * dt, None);
            assert!(pose[Mouth as usize].scale.y < 1.);
        }
    }
}

#[test]
fn every_fitting_has_continuous_skin_and_valid_inverse_binds() {
    let skins = read(7).unwrap();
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
    let rig = Rig::from_skin(1, &read(7).unwrap()[1]);
    let mut worker = worker(1);
    worker.body.pos = wire::terrain::town::stall(7);
    worker.body.y = wire::port::floor(7, worker.body.pos);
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
    let gaze = |pose: &[Transform; JOINTS]| (pose[Head as usize].rotation * Vec3::NEG_Z).y;
    assert!(gaze(&heavy) < gaze(&unloaded) - 0.01);
    for (i, arm) in ARMS.into_iter().enumerate() {
        let contact = heavy[Load as usize].transform_point(rig.handles[i]);
        assert!(contact.distance(heavy[arm[2] as usize].translation) < 0.077);
    }
}

#[test]
fn empty_basket_hangs_under_one_handle_and_lifts_to_receive_a_load() {
    let skins = read(7).unwrap();
    let mut baskets = 0;
    for (i, skin) in skins.iter().enumerate() {
        let rig = Rig::from_skin(i, skin);
        if !rig.can_sling() {
            continue;
        }
        baskets += 1;
        let mut worker = worker(i);
        worker.body.pos = wire::terrain::town::stall(7);
        worker.body.y = wire::port::floor(7, worker.body.pos);
        let mut actor = ActorMotion::default();
        let mut last = Vec3::ZERO;
        for n in 0..90 {
            let kg = if n < 10 { 0. } else { 5. };
            let f = actor.sample(&worker, rig.scale, kg, 1. / 60.);
            let pose = actor.solve(f, &rig, 7, n as f32 / 60., None);
            let basket = pose[Load as usize];
            let fill = pose[Goods as usize].scale.x;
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
            if fill > 0.008 {
                let other = basket.transform_point(rig.handles[0]);
                assert!(
                    other.distance(pose[HandL as usize].translation) < 0.08,
                    "goods arrived before the second hand, {i} at frame {n}"
                );
            }
            if n == 65 {
                assert!(fill > 0.80, "basket was never filled");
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
    assert!(baskets > 0, "the wardrobe contains no high-loop carrier");
}

#[test]
fn both_hands_follow_the_measured_relic_even_mid_greeting() {
    let skins = read(7).unwrap();
    for i in [5, 8] {
        let rig = Rig::from_skin(i, &skins[i]);
        let mut worker = worker(i);
        worker.body.pos = wire::terrain::town::stall(7);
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
fn a_turning_carrier_reaches_around_the_actual_relic() {
    let skins = read(7).unwrap();
    let mut worst = 0f32;
    for i in [5, 8] {
        let rig = Rig::from_skin(i, &skins[i]);
        let mut worker = worker(i);
        worker.body.pos = wire::terrain::town::stall(7);
        worker.body.y = wire::port::floor(7, worker.body.pos);
        // The simulated body can lag the torso during a turn or a step.
        for turn in -13..=13 {
            let angle = Quat::from_rotation_y(turn as f32 * 0.1);
            for distance in [-0.09, 0., 0.08] {
                for rise in [-0.12, 0., 0.12] {
                    let center = angle
                        * v(
                            0.,
                            harbor::GRIP_BASE + harbor::HALF_HEIGHT + rise,
                            -harbor::LOCAL_HANDS - distance,
                        );
                    let mut actor = ActorMotion::default();
                    let f = actor.sample(&worker, rig.scale, harbor::MASS, 1. / 60.);
                    let pose = actor.solve(f, &rig, 7, 1., Some(center / rig.scale));
                    for hand in [HandL, HandR] {
                        let reach = pose[hand as usize].translation * rig.scale - center;
                        let radial = reach.with_y(0.).length() - harbor::RADIUS;
                        worst = worst.max(radial.abs()).max((reach.y - 0.059).abs());
                    }
                }
            }
        }
    }
    assert!(worst < 0.025, "largest turn grip error {worst} m");
}

#[test]
fn a_greeting_or_a_scare_may_only_use_a_free_hand() {
    for (i, skin) in read(7).unwrap().iter().enumerate() {
        let rig = Rig::from_skin(i, skin);
        let mut r = worker(i);
        r.body.moving = false;
        r.body.pos = wire::terrain::town::stall(7);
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

// Walk the actual path out of the port. The freight lane can double back
// on itself, so odometry follows the polyline rather than latitude.
fn up_bank(seed: u64, mut metres: f32) -> (P, f32) {
    let path = wire::terrain::town::route(seed);
    for pair in path.windows(2) {
        let direction = pair[1] - pair[0];
        let run = direction.len();
        if run > 0. && metres <= run {
            return (pair[0] + direction * (metres / run), direction.yaw());
        }
        metres -= run;
    }
    panic!("bank walk overshot port {seed} by {metres} m");
}

#[test]
fn turning_into_a_climb_shortens_the_first_step_and_keeps_the_grip() {
    let skins = read(7).unwrap();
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
            let seed = wire::worlds::installed()[0];
            let (start, heading) = up_bank(seed, 1.);
            r.body.pos = start;
            for tick in 0..120 {
                let t = tick as f32 / HZ as f32;
                r.body.yaw = heading + sign * (4.35 * t - 2.54).clamp(-2.54, 0.);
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
    let skins = read(7).unwrap();
    let mut worst = 0_f32;
    let mut worst_reach = 0_f32;
    let mut samples = 0;
    for &seed in wire::worlds::installed().iter().take(3) {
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
                    let distance = walk * 1.32 - 0.35 * ((t - 4.8) * 2.).clamp(0., 1.);
                    let (q, heading) = up_bank(seed, distance);
                    r.body.pos = q;
                    r.body.y = wire::port::floor(seed, r.body.pos);
                    r.body.yaw = heading + 2.17 * (t - 4.8).clamp(0., 1.);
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
