//! Physical front doors and the light behind the fitted glass. The resident's
//! crossing controls the hinge in both directions, including after a reload.
use super::{District, Game, Paint, Surface, Upload, at, light, v};
use bevy::{camera::visibility::VisibilityRange, prelude::*};
use std::f32::consts::FRAC_PI_2;
use wire::{HZ, Job, Resident, forward, gust, lanes::Dwelling, region};

mod fit;
pub(super) use fit::Entry;
#[cfg(test)]
mod tests;

pub(super) const RANGE: f32 = 73.;

#[derive(Component)]
pub(super) struct Door {
    id: usize,
    home: Dwelling,
    hand: f32,
    glass: Handle<StandardMaterial>,
}

pub(super) fn spawn(
    commands: &mut Commands,
    meshes: &mut Assets<Mesh>,
    surface: &Handle<Surface>,
    standard: &mut Assets<StandardMaterial>,
    seed: u64,
    entries: Vec<Entry>,
) {
    for mut entry in entries {
        let glass = standard.add(StandardMaterial {
            perceptual_roughness: 0.41,
            double_sided: true,
            cull_mode: None,
            ..default()
        });
        let center = entry.fit.center;
        let y = region::height(seed, center.x, center.z);
        if !entry.panes.points.is_empty() {
            entry.panes.translate(-v(center.x, y, center.z));
            commands.spawn((
                District,
                Mesh3d(meshes.add(entry.panes.mesh())),
                MeshMaterial3d(glass.clone()),
                Transform::from_translation(at(center, y)),
                VisibilityRange::abrupt(0., RANGE),
            ));
        }
        // The hinge can be farther from the eye than the origin of the
        // shell. Keep the recessed leaf until the distant boards cover it.
        let limit = RANGE + entry.hinge.distance(v(center.x, y, center.z));
        entry.leaf.translate(-entry.hinge);
        let mut leaf = commands.spawn((
            District,
            Door {
                id: entry.id,
                home: entry.home,
                hand: entry.fit.hand,
                glass: glass.clone(),
            },
            Mesh3d(meshes.add(entry.leaf.mesh())),
            MeshMaterial3d(surface.clone()),
            Transform::from_translation(entry.hinge.with_z(-entry.hinge.z)),
            VisibilityRange::abrupt(0., limit),
        ));
        if !entry.lights.points.is_empty() {
            entry.lights.translate(-entry.hinge);
            leaf.with_children(|c| {
                c.spawn((
                    Mesh3d(meshes.add(entry.lights.mesh())),
                    MeshMaterial3d(glass),
                    Transform::IDENTITY,
                    VisibilityRange::abrupt(0., limit),
                ));
            });
        }
    }
}

fn ease(t: f32) -> f32 {
    let t = t.clamp(0., 1.);
    t * t * (3. - 2. * t)
}

/// Opening fraction and hearth intensity. Feet in the sweep keep the
/// leaf open, even if a crossing is interrupted or a worker turns around.
fn response(home: Dwelling, resident: Resident, twilight: f32, seconds: f32) -> (f32, f32) {
    let actor = resident.body;
    if !actor.alive {
        return (0., 0.);
    }
    let depth = home.depth(actor.pos);
    let inside = home.at_home(actor.pos);
    let asleep = resident.job == Job::Sleep;
    let opening = if asleep || home.across(actor.pos).abs() >= Dwelling::HALF_OPENING {
        0.
    } else {
        let facing = forward(actor.yaw).dot(home.outward).abs();
        let outer = home.depth(home.approach);
        let sweep = Dwelling::LEAF_INSET + 2. * Dwelling::HALF_OPENING + 0.28;
        if depth < -0.28 && (resident.job == Job::Tend || facing < 0.58) {
            0.
        } else {
            let front = ease((depth - outer) / (-0.28 - outer));
            let back = ease((home.depth(home.bed) - depth) / (home.depth(home.bed) - sweep));
            front.min(back)
        }
    };
    let glow = if inside && twilight > 0. {
        // A banked fire remains after the lamp goes out. The outside
        // draught reaches the flame only through an open door.
        let draft = opening * gust(home.door, seconds).abs().min(1.);
        let occupied = ease((depth - Dwelling::LEAF_INSET) / 0.37);
        twilight * occupied * (1. - 0.18 * draft) * if asleep { 0.14 } else { 1. }
    } else {
        0.
    };
    (opening, glow)
}

fn swing(hand: f32, open: f32) -> Quat {
    // Survey Z is reflected on upload. A mirrored house reverses the hinge.
    Quat::from_rotation_y(-hand * FRAC_PI_2 * open)
}

pub(super) fn update(
    g: Res<Game>,
    mut doors: Query<(&Door, &mut Transform)>,
    mut materials: ResMut<Assets<StandardMaterial>>,
) {
    let (amber, dark) = light::day_phase(g.view.clock);
    let twilight = (amber + dark).clamp(0., 1.);
    let seconds = g.view.tick as f32 / HZ as f32;
    for (door, mut pose) in &mut doors {
        let (open, glow) = response(door.home, g.residents[door.id], twilight, seconds);
        let rotation = swing(door.hand, open);
        if pose.rotation != rotation {
            pose.rotation = rotation;
        }
        let emission = LinearRgba::rgb(115. * glow, 43. * glow, 9. * glow);
        if materials
            .get(&door.glass)
            .is_some_and(|m| m.emissive != emission)
            && let Some(glass) = materials.get_mut(&door.glass)
        {
            glass.emissive = emission;
        }
    }
}
