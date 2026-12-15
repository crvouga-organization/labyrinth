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

impl Figure {
    pub(super) fn contact(&self, map: &mut light::Contacts, foot: &Transform) {
        let Part::Leg {
            side,
            fore,
            joint: Joint::End,
        } = self.part
        else {
            return;
        };
        // Use the toe offsets and projected areas of the three meshes.
        let hind = usize::from(fore < 0.);
        let quadrupeds = RESIDENTS + MAX;
        let (pair, toe, radius) = match self.role {
            Role::Traveler(i) => (RESIDENTS + i, 0.054, 0.134),
            Role::Goat => (quadrupeds + hind, 0.013, 0.069),
            Role::Hunter => (quadrupeds + 2 + hind, 0.037, 0.094),
        };
        map.place(
            pair,
            side > 0.,
            foot.transform_point(F * toe),
            radius * foot.scale.x,
        );
    }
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
    Jaw,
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
            add(Part::Jaw);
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

/// One history per animal, shared by all its articulated parts. Update once
/// before the mesh query so iteration order cannot influence foot contacts.
#[derive(Default)]
pub(super) struct AnimalMotion {
    goat: animals::Motion,
    hunter: animals::Motion,
}

impl AnimalMotion {
    pub(super) fn update(&mut self, view: &wire::View, seconds: f32, seed: u64) {
        self.goat.update(view, false, seconds, seed);
        self.hunter.update(view, true, seconds, seed);
    }
}

pub(super) fn pose(
    f: &Figure,
    view: &wire::View,
    local: usize,
    seconds: f32,
    tr: &mut Transform,
    seed: u64,
    motion: &AnimalMotion,
) -> bool {
    let animal = match f.role {
        Role::Goat => &motion.goat,
        Role::Hunter => &motion.hunter,
        Role::Traveler(i) => {
            let player = view.players[i];
            if i == local || !player.online || player.life == Life::Dead || !player.body.alive {
                return false;
            }
            let actor = player.body;
            let root = Transform::from_translation(at(actor.pos, actor.y))
                .with_rotation(Quat::from_rotation_y(-actor.yaw));
            let Some(part) = travelers::pose(f.part, view, i, seconds, &root, seed) else {
                return false;
            };
            *tr = root * part;
            return true;
        }
    };
    let Some(part) = animal.pose(f.part) else {
        return false;
    };
    *tr = part;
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
    seed: u64,
) -> Transform {
    let ankle = plant(root, foot, seed);
    if matches!(joint, Joint::End) {
        return ankle;
    }
    limb(joint, hip, ankle.translation, bend, length)
}

// A deck or bridge can be above the survey's soil or river bed.
pub(super) fn plant(root: &Transform, foot: Vec3, seed: u64) -> Transform {
    plant_on(root, foot, |x, z| wire::port::floor(seed, wire::p(x, z)))
}

// Feet are authored in local space, with Y equal to sole depth plus swing.
// Average the gradient across a shoe so its pitch and roll change continuously
// as the heel crosses a triangle edge. Only world Z flips at the wire boundary.
fn plant_on(root: &Transform, foot: Vec3, h: impl Fn(f32, f32) -> f32) -> Transform {
    let world = root.transform_point(foot);
    let (x, z) = (world.x, -world.z);
    let r = 0.13;
    let up = v(h(x - r, z) - h(x + r, z), 2. * r, h(x, z + r) - h(x, z - r)).normalize();
    // Take up the small clearance of a capsule resting on a slope. Preserve
    // larger offsets when the body is airborne or standing on another object.
    let clearance = root.translation.y - h(root.translation.x, -root.translation.z);
    let support = clearance * ((clearance.abs() - 0.035) / 0.08).clamp(0., 1.);
    let y = (h(x, z) + support - root.translation.y) / root.scale.y + foot.y / up.y;
    Transform::from_xyz(foot.x, y, foot.z)
        .with_rotation(Quat::from_rotation_arc(Y, root.rotation.inverse() * up))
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

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn turning_feet_follow_both_axes_of_the_hill_and_keep_swing_clearance() {
        let seed = wire::worlds::id(0);
        let site = wire::inlet::site(seed);
        let floor = |x, z| wire::port::floor(seed, wire::p(x, z));
        for (q, yaw, scale) in [
            (wire::terrain::town::stall(seed), 0.62, 0.919),
            (site.bridge, 0., 1.),
            (wire::harbor::pier(seed).center, -1.48, 1.24),
            (site.exit, 0.35, 1.),
            (wire::terrain::town::well_side(seed), 1.57, 1.),
        ] {
            let root = Transform::from_xyz(q.x, floor(q.x, q.z) + 0.02, -q.z)
                .with_scale(Vec3::splat(scale))
                .with_rotation(Quat::from_rotation_y(yaw));
            for lift in [0., 0.12] {
                let foot = v(0.14, 0.081 + lift, -0.26);
                let pose = root * plant(&root, foot, seed);
                let q = pose.translation;
                let up = pose.rotation * Y;
                let distance = (q.y - floor(q.x, -q.z)) * up.y;
                assert!((distance - foot.y * scale).abs() < 1e-5);
                for tangent in [X, Z] {
                    let tip = pose.transform_point(tangent * 0.085 - Y * foot.y);
                    assert!(
                        (tip.y - floor(tip.x, -tip.z)).abs() < 0.015,
                        "{q} yaw {yaw}"
                    );
                }
            }
        }
    }

    #[test]
    fn roaming_soles_follow_the_seeded_surface_and_keep_body_clearance() {
        for &seed in wire::worlds::installed() {
            let h = |x, z| wire::port::floor(seed, wire::p(x, z));
            let road = wire::tracks::road(seed);
            for wire::P { x, z } in [
                road[road.len() / 3],
                wire::haven::site(seed).farm,
                wire::valley::lock::site(seed).plate,
            ] {
                for gap in [0., 0.73] {
                    let root = Transform::from_xyz(x, h(x, z) + gap, -z)
                        .with_rotation(Quat::from_rotation_y(0.62));
                    let foot = v(0.13, 0.083, -0.36);
                    let pose = root * leg(&root, Joint::End, Y, foot, F, 0.44, seed);
                    let p = pose.translation;
                    let normal = pose.rotation * Y;
                    let depth = (p.y - h(p.x, -p.z) - gap) * normal.y;
                    assert!((depth - foot.y).abs() < 1e-5, "seed {seed} at {p}");
                }
            }
        }
    }
}
