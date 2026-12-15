//! The workshop ships one fitted skin per resident. Look, cloth, grip and
//! stance follow live measurements. Only joint transforms change each frame.
use super::*;
use bevy::{
    camera::primitives::Aabb,
    mesh::{
        VertexAttributeValues,
        skinning::{SkinnedMesh, SkinnedMeshInverseBindposes},
    },
};
use bincode::Options;
use lab_paint::people::{Joint::*, *};
use std::f32::consts::{PI, TAU};

mod attention;
mod feet;
mod pose;
use pose::{ActorMotion, Frame};

const SIDES: [f32; 2] = [-1., 1.];

pub(super) fn read() -> std::result::Result<Vec<Skin>, String> {
    let data = wire::content::read(
        "people",
        include_bytes!("../../content/current/people.pack"),
        FORMAT,
        LIMIT,
    )?;
    let mut cursor = std::io::Cursor::new(data.as_ref());
    let mut people = Vec::with_capacity(FAMILIES);
    for index in 0..FAMILIES {
        let skin: Skin = bincode::DefaultOptions::new()
            .with_fixint_encoding()
            .with_limit(LIMIT as u64)
            .deserialize_from(&mut cursor)
            .map_err(|error| format!("people.pack resident {index} ({error})"))?;
        if !skin.valid() {
            return Err(format!(
                "people.pack invalid resident {index}. Run python3 tools/content.py check"
            ));
        }
        people.push(skin);
    }
    if cursor.position() != data.len() as u64 || RESIDENTS > FAMILIES {
        return Err(
            "people.pack unexpected household count. Run python3 tools/content.py check".into(),
        );
    }
    Ok(people)
}

struct Rig {
    index: usize,
    pivots: [Vec3; JOINTS],
    handles: [Vec3; 2],
    scale: f32,
    mass_kg: f32,
}

impl Rig {
    /// A loop above the rim can suspend the empty load below a single
    /// wrist. The handles on the other vessels are at their sides.
    fn can_sling(&self) -> bool {
        self.handles[1].y > 0.075
    }

    fn from_skin(index: usize, skin: &Skin) -> Self {
        Self {
            index,
            pivots: skin.bind.map(Vec3::from),
            handles: skin.handles.map(Vec3::from),
            scale: skin.scale,
            mass_kg: skin.mass_kg,
        }
    }
}

#[derive(Component)]
pub(super) struct Performer {
    rig: Rig,
    motion: ActorMotion,
    pending: f32,
}

#[derive(Component)]
pub(super) struct Bone;

#[derive(Resource)]
pub(super) struct EyeLevels([f32; RESIDENTS]);

pub(super) fn spawn(
    commands: &mut Commands,
    meshes: &mut Assets<Mesh>,
    surface: &Handle<Surface>,
    poses: &mut Assets<SkinnedMeshInverseBindposes>,
) {
    let skins = read().expect("validated resident skins");
    commands.insert_resource(EyeLevels(std::array::from_fn(|i| {
        skins[i].bind[Blink as usize][1] * skins[i].scale
    })));
    for (index, skin) in skins.into_iter().take(RESIDENTS).enumerate() {
        let rig = Rig::from_skin(index, &skin);
        let joint_data = skin.joints;
        let inverse_bindposes = poses.add(
            rig.pivots
                .map(|pivot| Mat4::from_translation(-pivot))
                .to_vec(),
        );
        let joints = rig
            .pivots
            .map(|pivot| {
                commands
                    .spawn((District, Bone, Transform::from_translation(pivot)))
                    .id()
            })
            .to_vec();
        let mesh = skin
            .mesh
            .mesh()
            .with_inserted_attribute(
                Mesh::ATTRIBUTE_JOINT_INDEX,
                VertexAttributeValues::Uint16x4(joint_data),
            )
            .with_inserted_attribute(Mesh::ATTRIBUTE_JOINT_WEIGHT, skin.weights);
        commands.spawn((
            District,
            Mesh3d(meshes.add(mesh)),
            MeshMaterial3d(surface.clone()),
            SkinnedMesh {
                inverse_bindposes,
                joints,
            },
            Aabb::from_min_max(v(-0.95, -0.25, -1.22), v(0.95, 2.15, 0.83)),
            Visibility::Hidden,
            Performer {
                rig,
                motion: ActorMotion::default(),
                pending: 0.,
            },
        ));
    }
}

pub(super) fn animate(
    game: Res<Game>,
    eye_levels: Res<EyeLevels>,
    mut contacts: ResMut<light::Contacts>,
    time: Res<Time>,
    mut cast: Query<
        (
            &mut Performer,
            &SkinnedMesh,
            &mut Transform,
            &mut Visibility,
        ),
        Without<Bone>,
    >,
    mut bones: Query<&mut Transform, With<Bone>>,
) {
    let seconds = game.view.tick as f32 / HZ as f32;
    for (mut performer, skin, mut world, mut visible) in &mut cast {
        let Performer {
            rig,
            motion,
            pending,
        } = performer.as_mut();
        let resident = &game.residents[rig.index];
        let body = resident.body;
        if !body.alive || resident.id as usize != rig.index {
            if *visible != Visibility::Hidden {
                *visible = Visibility::Hidden;
                *motion = ActorMotion::default();
            }
            continue;
        }
        // Beyond conversational distance update the palette less frequently.
        // The authority and local perception remain independent of the camera.
        *pending += time.delta_secs();
        let distance_sq = game.eye.distance_squared(at(body.pos, body.y));
        if *visible != Visibility::Hidden
            && distance_sq > 36. * 36.
            && *pending
                < if distance_sq > 96. * 96. {
                    0.125
                } else {
                    0.035
                }
        {
            continue;
        }
        let dt = std::mem::take(pending).clamp(0.0001, 0.15);
        let held = game.view.cargo.grip == harbor::Grip::Resident(resident.id);
        let load = if held {
            harbor::MASS
        } else {
            resident.load_kg as f32
        };
        let frame = motion.sample(resident, rig.scale, load, dt);
        motion.glance.social(resident, &game, &eye_levels.0);
        motion.observe(resident, &game, dt);
        let cargo = held.then(|| {
            let item = game.view.cargo.item;
            let center = at(item.pos, item.y + harbor::HALF_HEIGHT);
            frame.root.rotation.inverse() * (center - frame.root.translation) / rig.scale
        });
        let pose = motion.solve(frame, rig, game.map.seed, seconds, cargo);
        for (side, [_, _, boot]) in LEGS.into_iter().enumerate() {
            let sole = frame.root * pose[boot as usize];
            let center = sole.transform_point(feet::SOLE_CENTER);
            contacts.place(rig.index, side == 1, center, feet::SOLE_RADIUS * rig.scale);
        }
        *world = frame.root;
        if *visible == Visibility::Hidden {
            *visible = Visibility::Inherited;
        }
        for (&id, local) in skin.joints.iter().zip(pose) {
            *bones
                .get_mut(id)
                .expect("a resident owns the whole skeleton") = frame.root * local;
        }
    }
}

#[cfg(test)]
mod tests;
