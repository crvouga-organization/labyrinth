use super::*;

fn occupant(home: Dwelling, id: usize, job: Job) -> Resident {
    Resident {
        id: id as u8,
        job,
        body: Actor {
            alive: true,
            pos: home.bed,
            y: home.floor,
            yaw: p(home.outward.z, -home.outward.x).yaw(),
            ..default()
        },
        ..default()
    }
}

fn at_time(
    motion: &mut ActorMotion,
    rig: &Rig,
    seed: u64,
    person: &Resident,
    t: f32,
) -> [Transform; JOINTS] {
    let frame = motion.sample(person, rig.scale, 0., 1. / 60.);
    let solved = motion.solve(frame, rig, seed, t, None);
    solved.map(|joint| frame.root * joint)
}

#[test]
fn every_home_supports_the_observed_headwear_boot_heels_and_parked_load() {
    let mut cultures = [None, None, None];
    for &seed in worlds::installed() {
        let group = biome::island(seed).people() as usize;
        let skins = cultures[group].get_or_insert_with(|| read(seed).unwrap());
        for (i, skin) in skins.iter().take(RESIDENTS).enumerate() {
            let rig = Rig::from_skin(i, skin);
            let h = lanes::dwelling(seed, i);
            let mut r = occupant(h, i, Job::Sleep);
            let pose = at_time(&mut ActorMotion::default(), &rig, seed, &r, 0.);
            let low = |j: Joint| {
                let k = j as usize;
                skin.mesh
                    .points
                    .iter()
                    .zip(&skin.joints)
                    .filter(|(_, js)| js[0] as usize == k)
                    .map(|(point, _)| pose[k].transform_point(Vec3::from(*point) - rig.pivots[k]))
                    .min_by(|a, b| a.y.total_cmp(&b.y))
                    .unwrap()
            };
            let head = low(Head);
            let q = p(head.x, -head.z);
            let pillow = 0.5 * Dwelling::BED_LENGTH - Dwelling::PILLOW_INSET;
            assert!((h.across(q) - pillow).abs() < 0.156, "{seed} {i} {q:?}");
            assert!((h.depth(q) - h.depth(h.bed)).abs() < 0.316);
            assert!((head.y - h.floor - Dwelling::PILLOW_TOP).abs() < 0.001);
            assert!((low(Load).y - h.floor).abs() < 0.001);
            for boot in [BootL, BootR] {
                assert!((low(boot).y - h.floor - Dwelling::BED_TOP).abs() < 0.001);
            }
            assert!(pose[Blink as usize].scale.y < 0.025);
            // Same resident, heading and support. Waiting at home does
            // not trigger sleep. A stale Sleep on the street is also safe.
            r.job = Job::Rest;
            let waiting = at_time(&mut ActorMotion::default(), &rig, seed, &r, 0.);
            assert!(waiting[Head as usize].translation.y > h.floor + 1.1);
            r.job = Job::Sleep;
            r.body.pos = h.approach;
            r.body.y = h.height(seed, h.approach);
            let outside = at_time(&mut ActorMotion::default(), &rig, seed, &r, 0.);
            assert!(outside[Head as usize].translation.y > r.body.y + 1.);
        }
    }
}

#[test]
fn interrupted_turn_in_and_waking_keep_both_lengths_and_head_continuity() {
    let seed = worlds::installed()[0];
    for (i, skin) in read(seed).unwrap().iter().take(RESIDENTS).enumerate() {
        let rig = Rig::from_skin(i, skin);
        let home = lanes::dwelling(seed, i);
        let mut motion = ActorMotion::default();
        let mut r = occupant(home, i, Job::Rest);
        let mut last = None::<Vec3>;
        for frame in 0..210 {
            r.job = match frame {
                1..=26 | 48..=147 => Job::Sleep,
                _ => Job::Rest,
            };
            let pose = at_time(&mut motion, &rig, seed, &r, frame as f32 / 60.);
            let head = pose[Head as usize].translation;
            if let Some(old) = last {
                assert!(old.distance(head) < 0.11, "resident {i}, frame {frame}");
            }
            last = Some(head);
            if frame == 147 {
                assert!(motion.bed.settled());
            }
            for chain in LEGS.into_iter().chain(ARMS) {
                for segment in chain.windows(2) {
                    let (a, b) = (segment[0] as usize, segment[1] as usize);
                    let span = pose[a].translation.distance(pose[b].translation);
                    let bind = rig.pivots[a].distance(rig.pivots[b]) * rig.scale;
                    assert!((span - bind).abs() < 0.001, "{i} {frame} {a} {span} {bind}");
                }
            }
        }
        assert!(!motion.bed.active());
        assert!(last.unwrap().y > home.floor + 1.1);
    }
}

#[test]
fn extra_height_draws_the_heels_in_without_shortening_the_shins() {
    let seed = worlds::installed()[0];
    let mut skins = read(seed).unwrap();
    let mut touched = 0;
    for (i, skin) in skins.iter_mut().take(RESIDENTS).enumerate() {
        // Only the height changes, to the largest legal skin scale.
        skin.scale = 1.18;
        let rig = Rig::from_skin(i, skin);
        let h = lanes::dwelling(seed, i);
        let r = occupant(h, i, Job::Sleep);
        let pose = at_time(&mut ActorMotion::default(), &rig, seed, &r, 0.);
        for [_, shin, boot] in LEGS {
            let ankle = pose[boot as usize];
            let sole = ankle.transform_point(feet::TOE);
            let clearance = h.across(p(sole.x, -sole.z)) + 0.5 * Dwelling::BED_LENGTH;
            assert!(clearance > -0.001);
            touched += usize::from(clearance.abs() < 0.001);
            let expected = rig.pivots[shin as usize].distance(rig.pivots[boot as usize]);
            let length = ankle.translation.distance(pose[shin as usize].translation);
            assert!((length - expected * rig.scale).abs() < 0.001);
        }
    }
    assert!(touched > 0);
}
