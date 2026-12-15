//! A lined coffer around the single cargo body. The authority provides
//! both the hinge travel and the actual prize. No loot is drawn here.
use super::{District, Game, at, paint::*};
use bevy::prelude::*;
use wire::{
    Layout, View,
    harbor::Grip,
    region,
    voyage::{CHEST_HALF as H, CROWN, OPEN, REST, RIM, WALL, lid_angle},
};

mod joinery;
#[cfg(test)]
mod tests;

// Coordinates on the closed lid, measured from its rear hinge. The mesh
// builder uses survey +Z. World-space transforms use Bevy -Z.
const PULL_HEIGHT: f32 = 0.083;
const PIN: f32 = 0.029;

#[derive(Clone, Copy)]
enum Piece {
    Cover,
    Pull,
}

#[derive(Component)]
pub(super) struct Hinge {
    pivot: Vec3,
    piece: Piece,
}

fn footing(m: &Layout) -> Vec3 {
    at(m.prize, region::height(m.seed, m.prize.x, m.prize.z))
}

fn travel(view: &View) -> f32 {
    // An older saved game can already have the prize in someone's hands
    // or on deck without an opening animation to replay.
    let taken = view.found || view.won || view.cargo.grip != Grip::Free;
    lid_angle(if taken { OPEN } else { view.crossing.lid })
}

impl Hinge {
    fn pose(&self, angle: f32) -> Transform {
        let cover =
            Transform::from_translation(self.pivot).with_rotation(Quat::from_rotation_x(-angle));
        match self.piece {
            Piece::Cover => cover,
            // A free brass drop hangs vertically from the turning pin.
            Piece::Pull => Transform::from_translation(cover.transform_point(v(
                0.,
                PULL_HEIGHT,
                2. * H.z + PIN,
            ))),
        }
    }
}

pub(super) fn spawn(
    commands: &mut Commands,
    meshes: &mut Assets<Mesh>,
    surface: &Handle<Surface>,
    m: &Layout,
) {
    let base = footing(m);
    commands.spawn((
        District,
        Mesh3d(meshes.add(joinery::case().mesh())),
        MeshMaterial3d(surface.clone()),
        Transform::from_translation(base),
    ));
    for (piece, mesh) in [
        (Piece::Cover, joinery::cover()),
        (Piece::Pull, joinery::pull()),
    ] {
        let hinge = Hinge {
            pivot: base + v(0., RIM, -H.z),
            piece,
        };
        commands.spawn((
            District,
            Mesh3d(meshes.add(mesh.mesh())),
            MeshMaterial3d(surface.clone()),
            hinge.pose(0.),
            hinge,
        ));
    }
}

pub(super) fn update(g: Res<Game>, mut parts: Query<(&Hinge, &mut Transform)>) {
    let angle = travel(&g.view);
    for (hinge, mut tr) in &mut parts {
        let pose = hinge.pose(angle);
        if *tr != pose {
            *tr = pose;
        }
    }
}
