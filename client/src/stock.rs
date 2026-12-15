//! Sheep and open-ended shelter. The server supplies the path, action and
//! call. The client fits four hoof plants and the muzzle to the same ground.
use super::*;
use wire::stock::{self as survey, COUNT, Pose, SIZE, Sheep};

mod coat;
mod gait;
mod shelter;
use gait::Motion;

#[derive(Clone, Copy)]
enum Part {
    Fleece,
    Neck,
    Face,
    Jaw,
    Ear(f32),
    Tail,
    Upper(usize),
    Lower(usize),
    Hoof(usize),
}

fn parts() -> impl Iterator<Item = Part> {
    use Part::*;
    [Fleece, Neck, Face, Jaw, Ear(-1.), Ear(1.), Tail]
        .into_iter()
        .chain((0..4).flat_map(|i| [Upper(i), Lower(i), Hoof(i)]))
}

#[derive(Component)]
pub(super) struct Wool(usize, Part);

pub(super) fn spawn(
    commands: &mut Commands,
    meshes: &mut Assets<Mesh>,
    surface: &Handle<Surface>,
    seed: u64,
) {
    commands.spawn((
        District,
        Mesh3d(meshes.add(shelter::build(seed).mesh())),
        MeshMaterial3d(surface.clone()),
    ));
    shelter::fill(commands, meshes, surface, seed);
    // The four limbs use identical joints in mirrored poses. Share their
    // mesh handles so the render pass can instance the repeated parts.
    let hoof = meshes.add(coat::paint(seed, 0, Part::Hoof(0)).mesh());
    for i in 0..COUNT {
        let upper = [0, 2].map(|k| meshes.add(coat::paint(seed, i, Part::Upper(k)).mesh()));
        let lower = meshes.add(coat::paint(seed, i, Part::Lower(0)).mesh());
        for part in parts() {
            let mesh = match part {
                Part::Hoof(_) => hoof.clone(),
                Part::Upper(k) => upper[k / 2].clone(),
                Part::Lower(_) => lower.clone(),
                _ => meshes.add(coat::paint(seed, i, part).mesh()),
            };
            commands.spawn((
                District,
                Wool(i, part),
                Mesh3d(mesh),
                MeshMaterial3d(surface.clone()),
                Visibility::Hidden,
            ));
        }
    }
}

pub(super) fn animate(
    g: Res<Game>,
    time: Res<Time>,
    mut flock: Local<[Motion; COUNT]>,
    mut parts: Query<(&Wool, &mut Transform, &mut Visibility)>,
    mut hay: Query<(&shelter::Heap, &mut Transform, &mut Visibility), Without<Wool>>,
) {
    for (heap, mut transform, mut show) in &mut hay {
        heap.level(g.fodder_grams, &mut transform, &mut show);
    }
    let eye = p(g.eye.x, -g.eye.z);
    let visible = std::array::from_fn::<_, COUNT, _>(|i| {
        let sheep = g.sheep[i];
        if sheep.pose == Pose::Absent || sheep.pos.dist(eye) > 145. {
            flock[i].district = None;
            return false;
        }
        flock[i].update(
            i,
            sheep,
            time.delta_secs(),
            g.map.seed,
            &g.view,
            g.fodder_grams,
        );
        true
    });
    for (wool, mut transform, mut show) in &mut parts {
        if visible[wool.0] {
            *transform = flock[wool.0].pose(wool.1);
            if *show != Visibility::Inherited {
                *show = Visibility::Inherited;
            }
        } else if *show != Visibility::Hidden {
            *show = Visibility::Hidden;
        }
    }
}
