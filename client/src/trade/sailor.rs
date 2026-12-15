//! The visiting sailor keeps the community's actual fitted limbs. A
//! purchase frees a hand from the shelf, extends it towards the buyer
//! and brings it back. Sleeping takes both feet through the open hatch.
use super::*;
use lab_paint::people::{
    ARMS,
    Joint::{self, *},
    LEGS,
};
use std::f32::consts::{FRAC_PI_2, PI, TAU};

type Pose = [Transform; JOINTS];

fn reach(
    pose: &mut Pose,
    rig: &Visitor,
    [a, b, c]: [Joint; 3],
    socket: Vec3,
    target: Transform,
    pole: Vec3,
) {
    // The same two-segment construction as locals/pose/grip. Clamp a
    // request from a tall shelf to the fitted sailor's arm span.
    let pivot = |j: Joint| rig.pivots[j as usize];
    let first = pivot(a).distance(pivot(b));
    let last = pivot(b).distance(pivot(c));
    let line = target.translation - socket;
    let length = line
        .length()
        .clamp((first - last).abs() + 0.001, first + last - 0.001);
    let axis = line.normalize_or(-Y);
    let bend = (pole - axis * pole.dot(axis)).normalize_or(X);
    let along = 0.5 * (length + (first * first - last * last) / length);
    let joint = socket + axis * along + bend * (first * first - along * along).max(0.).sqrt();
    let tip = socket + axis * length;
    for (i, q, end) in [(a, socket, joint), (b, joint, tip)] {
        pose[i as usize] = Transform::from_translation(q)
            .with_rotation(Quat::from_rotation_arc(-Y, (end - q).normalize_or(-Y)));
    }
    pose[c as usize] = target.with_translation(tip);
}

fn attention(game: &Game, port: &Port) -> Option<f32> {
    let facing = forward(port.yaw);
    game.view
        .players
        .iter()
        .filter(|p| p.online && p.life == Life::Awake)
        .map(|p| p.body.pos - port.point)
        .filter(|d| {
            d.len() < 3.8
                && d.dot(facing) > 0.15
                && game
                    .map
                    .visible(port.point, port.point + *d, &game.view, 1.5)
        })
        .min_by(|a, b| a.dot(*a).total_cmp(&b.dot(*b)))
        .map(|d| {
            (d.z * facing.x - d.x * facing.z)
                .atan2(d.dot(facing))
                .clamp(-0.72, 0.72)
        })
}

pub(super) fn pose(
    rig: &Visitor,
    station: &Station,
    game: &Game,
    rest: f32,
    age: Option<f32>,
    seconds: f32,
) -> (Transform, Pose) {
    let watch = on_watch(game.view.clock);
    let age = age.filter(|_| watch);
    let voice = age
        .and_then(|s| {
            crate::sound::ResidentVoice::onset(sailor(station.seed), Job::Tend, Job::Greet)?
                .envelope(s)
        })
        .map_or(0., |(_, open)| open);
    let pass = age.map_or(0., |s| smooth(s, 0., 0.26) * (1. - smooth(s, 0.48, 1.06)));
    let gaze = if watch {
        attention(game, station.port)
    } else {
        None
    };
    solve(rig, station, rest, seconds, Gaze { voice, pass, gaze })
}

#[derive(Default)]
struct Gaze {
    voice: f32,
    pass: f32,
    gaze: Option<f32>,
}

fn solve(
    rig: &Visitor,
    station: &Station,
    rest: f32,
    seconds: f32,
    cue: Gaze,
) -> (Transform, Pose) {
    let mut pose = [Transform::IDENTITY; JOINTS];
    let bind = |joint: Joint| rig.pivots[joint as usize];
    let start = station.seller.translation;
    let side = start.x.signum();
    let feet = v(side * skiff::BUNK, -0.225, -skiff::FOOT);
    let step = smooth(rest, 0.16, 0.51);
    let lie = smooth(rest, 0.52, 0.83);
    let crossing = 4. * step * (1. - step);
    let face_bow = smooth(rest, 0., 0.16);
    let rotation = station.seller.rotation.slerp(Quat::IDENTITY, face_bow)
        * Quat::from_rotation_x(lie * FRAC_PI_2);
    let root =
        Transform::from_translation(start.lerp(feet, step) + Y * (0.08 * crossing + 0.115 * lie))
            .with_rotation(rotation)
            .with_scale(Vec3::splat(rig.scale));
    let breath = seconds * (1.35 / rig.scale) + rig.pivots[Head as usize].y;
    let inhale = breath.sin();
    let awake = 1. - face_bow;
    let hip =
        Transform::from_translation(bind(Hip) - Y * (0.012 + 0.051 * crossing + 0.046 * cue.pass));
    pose[Hip as usize] = hip;
    for leg in LEGS {
        let boot = bind(leg[2]);
        let progress = if boot.x.signum() == -side {
            smooth(rest, 0.16, 0.38)
        } else {
            smooth(rest, 0.27, 0.51)
        };
        // Hold a raised boot clear of the coaming until the heel has
        // passed the rim. The second foot lands lower on the bunk.
        let lift = 1. - (2. * progress - 1.).powi(6);
        let offset =
            ((feet - start) * (progress - step) + Y * (0.435 * lift - 0.08 * crossing)) / rig.scale;
        let foot = Transform::from_translation(boot + offset)
            .with_rotation(Quat::from_rotation_x(0.14 * lift - 0.17 * lie));
        let socket = hip.transform_point(bind(leg[0]) - bind(Hip));
        reach(&mut pose, rig, leg, socket, foot, v(boot.x, -0.06, -1.));
    }

    let work = awake * (1. - cue.pass);
    let lean = -0.12 * work - 0.32 * cue.pass - 0.19 * crossing;
    let chest = Transform::from_translation(
        hip.transform_point(bind(Chest) - bind(Hip)) + Y * 0.005 * inhale,
    )
    .with_rotation(Quat::from_rotation_y(0.19 * side * work) * Quat::from_rotation_x(lean));
    pose[Chest as usize] = chest;
    let glance = cue.gaze.unwrap_or(0.57 * side * (1. - cue.pass));
    let pitch = if cue.gaze.is_some() {
        0.05 - 0.12 * cue.pass
    } else {
        -0.36 * work
    };
    let face = Transform::from_translation(chest.transform_point(bind(Head) - bind(Chest)))
        .with_rotation(
            Quat::from_rotation_y(awake * glance + 0.19 * lie)
                * Quat::from_rotation_x(pitch + 0.024 * inhale),
        );
    pose[Head as usize] = face;
    let local = |j: Joint| face * Transform::from_translation(bind(j) - bind(Head));
    let blink = ((breath * 0.92 + 0.6 * (breath * 0.49).sin()).rem_euclid(TAU) - PI).abs();
    let open = ((blink * 6.3).min(1.) * (1. - lie)).max(0.018);
    pose[Blink as usize] = local(Blink).with_scale(v(1., open, 1.));
    for eye in [IrisL, IrisR] {
        let y = (bind(Blink).y - bind(eye).y) * (1. - open);
        pose[eye as usize] = local(eye)
            * Transform::from_xyz(-0.005 * glance, y, 0.008 * (1. - open))
                .with_scale(v(1., open, 1.));
    }
    for brow in [BrowL, BrowR] {
        pose[brow as usize] = local(brow) * Transform::from_xyz(0., 0.007 * cue.pass, 0.);
    }
    pose[Mouth as usize] = local(Mouth)
        * Transform::from_xyz(0., -0.003 * cue.voice, 0.).with_scale(v(
            1. + 0.17 * cue.pass,
            0.75 + cue.voice,
            1.,
        ));
    let wind = gust(station.port.point, seconds) * awake;
    for j in [Scarf, Tip] {
        let mut cloth = chest * Transform::from_translation(bind(j) - bind(Chest));
        cloth.rotation *= Quat::from_rotation_z(wind * if j == Tip { 0.24 } else { 0.09 });
        pose[j as usize] = cloth;
    }

    // Hide the occupation-specific basket bound into the reused skin.
    for j in [Goods, Load] {
        pose[j as usize] = hip.with_scale(Vec3::splat(0.001));
    }
    for arm in ARMS {
        let socket = chest.transform_point(bind(arm[0]) - bind(Chest));
        let sign = bind(arm[0]).x.signum();
        let home = v(0.125 * sign, 0.815, -0.115);
        let work = if sign == -side {
            let shelf = station.rack.translation + v(side * 0.445, 0.12, -0.09);
            shelf.lerp(v(sign * 0.17, 1.08, -0.63), cue.pass) / rig.scale
        } else {
            v(sign * 0.24, 0.875 + 0.023 * inhale, -0.255)
        };
        let hand = Transform::from_translation(home.lerp(work, awake))
            .with_rotation(Quat::from_rotation_x(-0.45 - 0.64 * cue.pass));
        reach(&mut pose, rig, arm, socket, hand, v(sign * 0.58, -1., 0.63));
    }
    pose[FingersL as usize] = pose[HandL as usize]
        * Transform::from_translation(bind(FingersL) - bind(HandL))
            .with_rotation(Quat::from_rotation_z(-0.71 * cue.pass));
    (root, pose)
}

#[test]
fn fitted_sailors_keep_both_limb_lengths_and_fit_below_deck() {
    for &seed in worlds::installed() {
        if commerce::site(seed).channel != Channel::Boat {
            continue;
        }
        let station = Station::new(seed);
        let cast = crate::locals::read(seed).unwrap();
        let skin = &cast[sailor(seed)];
        let rig = Visitor {
            pivots: skin.bind.map(Vec3::from),
            scale: skin.scale,
        };
        for i in 0..=40 {
            let rest = i as f32 / 40.;
            let cue = Gaze {
                pass: if i == 0 { 1. } else { 0. },
                ..default()
            };
            let (root, pose) = solve(&rig, &station, rest, 2.2, cue);
            for limb in ARMS.into_iter().chain(LEGS) {
                for joint in limb.windows(2) {
                    let (a, b) = (joint[0] as usize, joint[1] as usize);
                    let span = pose[a].translation.distance(pose[b].translation);
                    assert!((span - rig.pivots[a].distance(rig.pivots[b])).abs() < 0.0001);
                }
            }
            if i == 0 {
                assert_eq!(root.translation, station.seller.translation);
            }
            if i == 40 {
                let head = root.transform_point(pose[Head as usize].translation);
                assert!(head.y < 0. && head.z > 0.8 && head.z < 1.75);
                for j in [Head, Chest, Hip, BootL, BootR, HandL, HandR] {
                    let q = root.transform_point(pose[j as usize].translation);
                    assert!(
                        (q.x - root.translation.x).abs() < 0.37 && q.y < 0.2,
                        "{seed} {j:?} {q:?}"
                    );
                }
            }
        }
    }
}
