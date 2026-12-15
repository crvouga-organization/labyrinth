//! The mill consumes compiled geometry and a shared hydraulic clock.
//! Only the axle and water leaving the moving boards are animated here.
use super::paint::{Paint, Vec3, v};
use bevy::prelude::{Quat, Transform};
use wire::{
    inlet, p,
    port::current::{Drive, drive},
    valley::PAGES,
};

#[path = "../generators/mill/format.rs"]
mod stock;

const BUNDLED: &[u8] = include_bytes!("../../content/current/mill.pack");

#[derive(Clone, Copy, Debug)]
pub(super) struct Part {
    page: u8,
    motion: Motion,
}

#[derive(Clone, Copy, Debug)]
enum Motion {
    Shaft,
    Wake { rising: bool },
    Drops(u8),
}

fn hub(d: Drive) -> Vec3 {
    v(d.center.x, d.axle, -d.center.z)
}

pub(super) fn build(seed: u64) -> Vec<(Paint, Option<Part>)> {
    let data = wire::content::read("mill", BUNDLED, stock::MAGIC, stock::LIMIT)
        .expect("invalid mill inventory");
    let page = (seed % PAGES as u64) as u8;
    let motion = |motion| Some(Part { page, motion });
    let mut pieces = Vec::with_capacity(stock::STOCK + 1);
    pieces.push((stock::mesh(&data, stock::STOCK + page as usize), None));
    let mut bearings = stock::mesh(&data, 1);
    let d = drive(seed);
    bearings.translate(v(d.center.x, d.axle, d.center.z));
    pieces.push((bearings, None));
    pieces.push((stock::mesh(&data, 0), motion(Motion::Shaft)));
    for j in 0..4 {
        pieces.push((
            stock::mesh(&data, 2 + j),
            motion(Motion::Wake { rising: j >= 2 }),
        ));
    }
    for j in 0..stock::GROUPS {
        pieces.push((stock::mesh(&data, 6 + j), motion(Motion::Drops(j as u8))));
    }
    pieces
}

impl Part {
    pub(super) fn pose(self, seconds: f32) -> Transform {
        let seed = self.page as u64;
        let d = drive(seed);
        match self.motion {
            Motion::Shaft => Transform::from_translation(hub(d))
                .with_rotation(Quat::from_rotation_x(d.angle(seconds))),
            Motion::Wake { rising } => wake(seed, d, seconds, rising),
            Motion::Drops(group) => drops(seed, d, seconds, group),
        }
    }
}

/// Advect the contact curl over the local gradient. Quaternions rotate
/// stored -Z into the downstream direction on the Bevy side.
fn wake(seed: u64, d: Drive, seconds: f32, rising: bool) -> Transform {
    let (phase, angle) = if rising {
        (d.lift_phase(seconds), d.exit)
    } else {
        (d.phase(seconds), -d.entry)
    };
    let elapsed = phase * d.pitch() / d.radians_per_second.abs();
    let hit = d.center + p(0., d.flow.z.signum() * d.radius * angle.sin());
    let at = hit + d.flow * elapsed;
    let Some(stage) = inlet::water(seed, at) else {
        return hidden(d);
    };
    let down = inlet::stage(seed, at + d.flow).unwrap_or(stage);
    let tilt = (down - stage).atan2(d.flow.x.hypot(d.flow.z));
    let bearing = (-d.flow.x).atan2(d.flow.z);
    let rise = (phase * 8.).min(1.);
    let fade = ((1. - phase) * 2.8).min(1.);
    let y = stage - 0.028 * (1. - rise * fade) + 0.004;
    Transform {
        translation: v(at.x, y, -at.z),
        rotation: Quat::from_rotation_y(bearing) * Quat::from_rotation_x(tilt),
        scale: v(
            0.71 + phase * 0.78,
            0.63 + rise * 0.26,
            0.24 + rise * fade * 0.84,
        ),
    }
}

fn hidden(d: Drive) -> Transform {
    Transform::from_translation(hub(d)).with_scale(Vec3::splat(0.0001))
}

/// Each strand releases from the previous board, inherits its tangential
/// velocity and falls until it meets the channel again. No free-running
/// particle timer, fixed splash point or independent sound loop.
fn drops(seed: u64, d: Drive, seconds: f32, group: u8) -> Transform {
    let speed = d.radians_per_second.abs();
    let period = d.pitch() / speed;
    let elapsed = d.lift_phase(seconds) * period;
    let cycles = 4.;
    let offset = (group as f32 + 0.6) / stock::GROUPS as f32;
    let age = (cycles * elapsed / period - offset).rem_euclid(1.) * period / cycles;
    let release = elapsed - age;
    if release < 0. {
        return hidden(d);
    }
    let theta = d.exit + speed * release;
    let x = d.center.x + d.flow.x * age;
    let z = d.center.z + d.flow.z.signum() * d.radius * (theta.sin() + speed * theta.cos() * age);
    let y =
        d.axle - d.radius * theta.cos() + d.radius * speed * theta.sin() * age - 4.905 * age * age;
    if y <= inlet::stage(seed, p(x, z)).unwrap_or(d.axle) - 0.033 {
        return hidden(d);
    }
    let amount = 1. - release / period * 0.64;
    Transform::from_translation(v(x, y, -z)).with_scale(v(1., (0.5 + age * 5.) * amount, amount))
}

#[cfg(test)]
mod tests;
