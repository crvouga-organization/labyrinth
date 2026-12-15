use super::*;

/// Exercise the largest legal pier-to-bank step on each shore. The
/// authority can change height in a single tick and advance the phase by
/// that vertical distance. The carrier should lower over several frames.
#[test]
fn lowering_a_load_down_a_step_is_continuous() {
    let skins = read().unwrap();
    let mut peak = 0_f32;
    let mut count = 0;
    for &seed in wire::worlds::installed() {
        let pier = harbor::pier(seed);
        let floor = |at| wire::port::floor(seed, at);
        for side in SIDES {
            let direction = p(side, 0.);
            let step = (0..(pier.half.z * 20.) as i32)
                .map(|row| pier.center + p(side * pier.half.x, row as f32 * 0.1 - pier.half.z))
                .map(|at| {
                    (
                        floor(at - direction * 0.01) - floor(at + direction * 0.01),
                        at,
                    )
                })
                .filter(|(h, _)| (0.08..=0.28).contains(h))
                .max_by(|a, b| a.0.total_cmp(&b.0));
            let Some((drop, edge)) = step else {
                continue;
            };
            for (i, skin) in skins.iter().enumerate().skip(1).step_by(3) {
                let rig = Rig::from_skin(i, skin);
                let mut actor = ActorMotion::default();
                let mut r = worker(i);
                r.body.yaw = direction.yaw();
                r.phase = (i % 4) as f32 * 0.25;
                r.body.pos = edge - direction;
                r.body.y = floor(r.body.pos);
                let mut previous = None::<f32>;
                for tick in 0..48 {
                    let travel = 1.23 / HZ as f32;
                    r.body.pos = r.body.pos + direction * travel;
                    let y = floor(r.body.pos);
                    r.phase = (r.phase + travel.hypot(y - r.body.y) / 1.26).fract();
                    r.body.y = y;
                    let dt = 0.5 / HZ as f32;
                    for _ in 0..2 {
                        let f = actor.sample(&r, rig.scale, 6., dt);
                        let pose = actor.solve(f, &rig, seed, tick as f32 / HZ as f32, None);
                        let y = f.root.transform_point(pose[Hip as usize].translation).y;
                        if let Some(old) = previous {
                            let speed = (y - old).abs() / dt;
                            assert!(
                                speed < 3.,
                                "{seed} resident {i}, {drop} m step at {edge:?}, {speed} m/s"
                            );
                            peak = peak.max(speed);
                            count += 1;
                        }
                        previous = Some(y);
                    }
                }
            }
        }
    }
    assert!(count > 0, "no legal pier-to-shore step was exercised");
    println!("{count} pier samples, maximum vertical hip velocity {peak} m/s");
}
