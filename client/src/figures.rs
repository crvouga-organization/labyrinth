//! Meshes use Paint's +Z forward. Joint positions below are in Bevy space, facing -Z.
use super::*;
use std::f32::consts::{PI, TAU};

mod animals;
mod travelers;

const F: Vec3 = Vec3::NEG_Z;
const SIDES: [f32; 2] = [-1., 1.];
const INK: u32 = 0x1c2030;

#[derive(Component)]
pub(super) struct Figure {
    role: Role,
    part: Part,
}

#[derive(Clone, Copy)]
enum Role {
    Goat,
    Hunter,
    Traveler(usize),
}

#[derive(Clone, Copy)]
enum Joint {
    Upper,
    Lower,
    End,
}

#[derive(Clone, Copy)]
enum Part {
    Body,
    Head,
    Neck,
    Ear(f32),
    Bell,
    Tail,
    Leg { side: f32, fore: f32, joint: Joint },
    Arm(f32, Joint),
    Strap(f32),
    Fruit,
}

pub(super) fn models() -> Vec<(Paint, Figure)> {
    let mut parts = Vec::new();
    for role in [Role::Goat, Role::Hunter]
        .into_iter()
        .chain((0..wire::MAX).map(Role::Traveler))
    {
        let mut add = |part| {
            let mut b = Paint::default();
            match role {
                Role::Traveler(i) => travelers::paint(&mut b, i, part),
                _ => animals::paint(&mut b, matches!(role, Role::Hunter), part),
            }
            parts.push((b, Figure { role, part }));
        };
        add(Part::Body);
        add(Part::Head);
        let human = matches!(role, Role::Traveler(_));
        if human {
            add(Part::Fruit);
        } else {
            add(Part::Neck);
            add(Part::Tail);
            if matches!(role, Role::Goat) {
                add(Part::Bell);
            }
        }
        for side in SIDES {
            if human {
                add(Part::Strap(side));
            } else {
                add(Part::Ear(side));
            }
            for joint in [Joint::Upper, Joint::Lower, Joint::End] {
                add(Part::Leg {
                    side,
                    fore: 1.,
                    joint,
                });
                if human {
                    add(Part::Arm(side, joint));
                } else {
                    add(Part::Leg {
                        side,
                        fore: -1.,
                        joint,
                    });
                }
            }
        }
    }
    parts
}

pub(super) fn pose(
    f: &Figure,
    view: &wire::View,
    local: usize,
    seconds: f32,
    tr: &mut Transform,
) -> bool {
    let (actor, scale) = match f.role {
        Role::Goat => (view.goat, 1.),
        Role::Hunter => (view.hunter, 1.24),
        Role::Traveler(i) => {
            let player = view.players[i];
            if i == local || !player.online || player.life == Life::Dead {
                return false;
            }
            (player.body, 1.)
        }
    };
    if !actor.alive {
        return false;
    }
    let root = Transform::from_translation(at(actor.pos, actor.y))
        .with_rotation(Quat::from_rotation_y(-actor.yaw))
        .with_scale(Vec3::splat(scale));
    let part = match f.role {
        Role::Traveler(i) => {
            let Some(part) = travelers::pose(f.part, view, i, seconds, &root) else {
                return false;
            };
            part
        }
        _ => animals::pose(f.part, view, matches!(f.role, Role::Hunter), seconds, &root),
    };
    *tr = root * part;
    true
}

// Decagonal sections along Y or Z. Each row gives distance along the spine,
// offset, half width, half depth and the colour up to the next row.
fn carve(b: &mut Paint, origin: Vec3, axis: Vec3, rows: &[(f32, f32, f32, f32, u32)]) {
    let across = if axis == Y { Z } else { Y };
    let section = |&(d, h, width, depth, _): &(_, _, _, _, _)| {
        let center = origin + axis * d + across * h;
        let ring: [Vec3; 10] = std::array::from_fn(|i| {
            let (s, c) = (i as f32 * TAU / 10.).sin_cos();
            center + X * (width * c) + across * (depth * s)
        });
        (center, ring)
    };
    let (mut a, mut rim) = section(&rows[0]);
    b.face(&rim, &[rows[0].4], -axis);
    for pair in rows.windows(2) {
        let (z, next) = section(&pair[1]);
        for i in 0..rim.len() {
            let j = (i + 1) % rim.len();
            b.face(
                &[rim[i], rim[j], next[j], next[i]],
                &[pair[0].4],
                rim[i] + rim[j] - a * 2.,
            );
        }
        rim = next;
        a = z;
    }
    b.face(&rim, &[rows.last().unwrap().4], axis);
}

fn petal(b: &mut Paint, base: Vec3, tip: Vec3, span: Vec3, ridge: Vec3, color: u32) {
    let mid = base.lerp(tip, 0.44);
    for s in SIDES {
        let edge = mid + span * s;
        for end in [base, tip] {
            b.face(
                &[end, edge, mid + ridge],
                &[color, tint(color, 0.85), color],
                ridge,
            );
        }
    }
}

// The planted half of a stride moves back at constant speed under the body.
// On the return stroke the toe clears the ground, easing into contact.
fn step(phase: f32, reach: f32, lift: f32) -> (f32, f32) {
    let t = phase.fract() * 2.;
    if t < 1. {
        (reach * (1. - 2. * t), 0.)
    } else {
        let u = t - 1.;
        (
            reach * (2. * u * u * (3. - 2. * u) - 1.),
            lift * (u * PI).sin().powi(2),
        )
    }
}

fn leg(
    root: &Transform,
    joint: Joint,
    hip: Vec3,
    foot: Vec3,
    bend: Vec3,
    length: f32,
) -> Transform {
    let z = -root.translation.z;
    let foot_z = z - (root.rotation * foot).z * root.scale.z;
    let ankle = foot + Y * ((wire::height(foot_z) - wire::height(z)) / root.scale.y);
    let mut pose = limb(joint, hip, ankle, bend, length);
    if matches!(joint, Joint::End) {
        // Sample across the sole so the shoe eases onto and off the mill road.
        let slope = (wire::height(foot_z + 0.1) - wire::height(foot_z - 0.1)) / 0.2;
        pose.rotation =
            root.rotation.inverse() * Quat::from_rotation_x(slope.atan()) * root.rotation;
    }
    pose
}

// A two-link limb with a fixed bend direction. Meshes run down -Y from
// each joint. Keep the sole anchored even as the pelvis rolls over it.
fn limb(joint: Joint, start: Vec3, end: Vec3, bend: Vec3, length: f32) -> Transform {
    if matches!(joint, Joint::End) {
        return Transform::from_translation(end);
    }
    let line = end - start;
    let axis = line.normalize_or_zero();
    let pole = (bend - axis * bend.dot(axis)).normalize_or_zero();
    let offset = (length * length - line.length_squared() * 0.25)
        .max(0.)
        .sqrt();
    let mid = (start + end) * 0.5 + pole * offset;
    let (a, b) = if matches!(joint, Joint::Upper) {
        (start, mid)
    } else {
        (mid, end)
    };
    segment(a, b, length)
}

fn segment(a: Vec3, b: Vec3, length: f32) -> Transform {
    let delta = b - a;
    Transform::from_translation(a)
        .with_rotation(Quat::from_rotation_arc(-Y, delta.normalize()))
        .with_scale(v(1., delta.length() / length, 1.))
}
