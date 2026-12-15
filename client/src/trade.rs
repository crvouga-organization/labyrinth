//! Goods are an observation of the hold's replicated inventory. Land
//! sellers are ordinary residents. A visiting skiff brings a sailor with
//! the same fitted skin as the local community and a separate skeleton.
use super::*;
use bevy::{
    camera::primitives::Aabb,
    mesh::skinning::{SkinnedMesh, SkinnedMeshInverseBindposes},
};
use lab_paint::people::JOINTS;
use wire::commerce::{Channel, Port};

mod goods;
mod sailor;
mod skiff;

/// Free fall from the buyer's fingers to the inside of the coin case,
/// sqrt(2 * (0.292 - 0.097) / 9.81). Checked against the animated drop.
pub(super) const PAYMENT_SECONDS: f32 = 0.199_387_45;

/// Coin centre at impact, in the island's horizontal frame and world
/// elevation. The offline sound mix has no ECS or rendering resources.
pub(super) fn payment_slot(seed: u64, tick: u64) -> (P, f32) {
    use std::sync::OnceLock;
    struct Slot {
        local: Vec3,
        water: Option<skiff::Water>,
    }
    static SLOTS: [OnceLock<Slot>; worlds::COUNT] = [const { OnceLock::new() }; worlds::COUNT];
    let slot = SLOTS[worlds::slot(seed)].get_or_init(|| {
        let station = Station::new(seed);
        Slot {
            local: (station.seller * station.rack).transform_point(goods::IMPACT),
            water: station.water,
        }
    });
    let q = slot.water.as_ref().map_or(slot.local, |water| {
        water
            .pose(tick as f32 / HZ as f32)
            .transform_point(slot.local)
    });
    (p(q.x, -q.z), q.y)
}

#[derive(Component)]
pub(super) struct Visitor {
    pivots: [Vec3; JOINTS],
    scale: f32,
}

#[derive(Component)]
pub(super) struct Link;

/// The sound mix can use the same fitting for the sailor's register.
pub(super) fn sailor(seed: u64) -> usize {
    (stream(seed, 0x736b_6966_6665_7201) % RESIDENTS as u64) as usize
}

/// Called while the residents are fitting their skins. Keep the original
/// vertex buffers and inverse binds, even at a port whose houses are empty.
#[allow(clippy::too_many_arguments)]
pub(super) fn visitor(
    commands: &mut Commands,
    seed: u64,
    index: usize,
    mesh: Handle<Mesh>,
    surface: &Handle<Surface>,
    inverse_bindposes: Handle<SkinnedMeshInverseBindposes>,
    pivots: [Vec3; JOINTS],
    scale: f32,
) {
    if index != sailor(seed) || commerce::site(seed).channel != Channel::Boat {
        return;
    }
    let joints = pivots
        .map(|pivot| {
            commands
                .spawn((District, Link, Transform::from_translation(pivot)))
                .id()
        })
        .to_vec();
    commands.spawn((
        District,
        Mesh3d(mesh),
        MeshMaterial3d(surface.clone()),
        SkinnedMesh {
            inverse_bindposes,
            joints,
        },
        Aabb::from_min_max(v(-0.85, -0.32, -1.05), v(0.85, 2.25, 0.75)),
        Visitor { pivots, scale },
    ));
}

#[derive(Component, Clone, Copy)]
pub(super) enum Piece {
    Hull,
    Hatch,
    Line(f32),
    Rack,
    Parcel(u8),
    Coin,
}

/// A new snapshot or a checkpoint can begin with any number of parcels.
/// A sale needs an observed reduction at the same station.
#[derive(Default)]
struct Sales {
    previous: Option<(u64, u8)>,
    paid: Option<u64>,
}

impl Sales {
    fn update(&mut self, tick: u64, stores: u8) -> bool {
        if self.previous == Some((tick, stores)) {
            return false;
        }
        if let Some((last, old)) = self.previous.replace((tick, stores)) {
            if tick < last || stores > old {
                self.paid = None;
            } else if stores < old {
                self.paid = Some(tick);
            }
        }
        true
    }

    fn age(&self, tick: u64) -> Option<f32> {
        let age = tick.checked_sub(self.paid?)? as f32 / HZ as f32;
        (age < 1.2).then_some(age)
    }
}

#[derive(Resource)]
pub(super) struct Station {
    seed: u64,
    port: &'static Port,
    seller: Transform,
    rack: Transform,
    water: Option<skiff::Water>,
    sales: Sales,
}

impl Station {
    fn new(seed: u64) -> Self {
        let port = commerce::site(seed);
        let seller = if let Some(hull) = port.hull {
            at(port.point - hull.center, 0.)
        } else {
            at(port.point, port::floor(seed, port.point))
        };
        let rack = match port.counter() {
            Some(table) => v(0., table.height, -table.forward),
            // The narrow skiff trades over the gunwale. Keep both the
            // table and the sailor aboard, with the bunk clear aft.
            None => v(-seller.x.signum() * 1.13, 0.79, -0.018),
        };
        // Keep the payment slot at the near end on either side of the
        // pier. It must remain reachable when the seller goes below.
        let turn = if port.hull.is_some() && seller.x < 0. {
            Quat::from_rotation_y(std::f32::consts::PI)
        } else {
            Quat::IDENTITY
        };
        Self {
            seed,
            port,
            seller: Transform::from_translation(seller)
                .with_rotation(Quat::from_rotation_y(-port.yaw)),
            rack: Transform::from_translation(rack).with_rotation(turn),
            water: port.hull.map(|hull| skiff::Water::new(seed, hull)),
            sales: Sales::default(),
        }
    }
}

pub(super) fn spawn(
    commands: &mut Commands,
    meshes: &mut Assets<Mesh>,
    surface: &Handle<Surface>,
    seed: u64,
) {
    let station = Station::new(seed);
    let port = station.port;
    let palette = biome::island(seed).palette();
    let mut draw = |piece, mesh| {
        commands.spawn((
            District,
            piece,
            Mesh3d(mesh),
            MeshMaterial3d(surface.clone()),
            Visibility::Hidden,
        ));
    };
    if let Some(hull) = port.hull {
        let side = station.seller.translation.x.signum();
        draw(
            Piece::Hull,
            meshes.add(skiff::build(hull, side, palette, port.ledger.exposure).mesh()),
        );
        draw(Piece::Hatch, meshes.add(skiff::lid(side, palette).mesh()));
        let line = meshes.add(skiff::line().mesh());
        for end in [-1., 1.] {
            draw(Piece::Line(end), line.clone());
        }
    }
    draw(
        Piece::Rack,
        meshes.add(goods::rack(&station, palette).mesh()),
    );
    draw(Piece::Coin, meshes.add(goods::coin().mesh()));
    let parcel = meshes.add(goods::parcel(port, palette).mesh());
    for i in 0..port.provisions {
        draw(Piece::Parcel(i as u8), parcel.clone());
    }
    commands.insert_resource(station);
}

/// At dusk the sailor takes the steps down into the bunk. The ship can
/// receive payment through the same slot while the hatch is closed.
fn rest(clock: u32) -> f32 {
    let elapsed = clock.saturating_sub(DUSK).min(DAY.saturating_sub(clock));
    (elapsed as f32 / (7 * HZ) as f32).min(1.)
}

pub(super) fn on_watch(clock: u32) -> bool {
    rest(clock) == 0.
}

fn smooth(t: f32, start: f32, end: f32) -> f32 {
    let u = ((t - start) / (end - start)).clamp(0., 1.);
    u * u * (3. - 2. * u)
}

pub(super) fn animate(
    game: Res<Game>,
    mut station: ResMut<Station>,
    mut pieces: Query<(&Piece, &mut Transform, &mut Visibility), Without<Visitor>>,
    mut visitor: Query<(&Visitor, &SkinnedMesh, &mut Transform), Without<Piece>>,
    mut links: Query<&mut Transform, (With<Link>, Without<Piece>, Without<Visitor>)>,
) {
    let tick = game.view.tick;
    let stores = game.view.crossing.stores;
    if game.map.seed != station.seed || !station.sales.update(tick, stores) {
        return;
    }
    let seconds = tick as f32 / HZ as f32;
    let age = station.sales.age(tick);
    let rest = rest(game.view.clock);
    let deck = station
        .water
        .as_ref()
        .map_or(Transform::IDENTITY, |s| s.pose(seconds));
    let rack = deck * station.seller * station.rack;
    for (piece, mut transform, mut visible) in &mut pieces {
        let pose = match *piece {
            Piece::Hull => Some(deck),
            Piece::Hatch => Some(deck * skiff::hinge(station.seller.translation.x.signum(), rest)),
            Piece::Line(end) => Some(skiff::moor(
                deck,
                harbor::pier(station.seed).center,
                station.seller.translation.x.signum(),
                end,
            )),
            Piece::Rack => Some(rack),
            Piece::Parcel(i) => (i < stores).then(|| rack * goods::slot(i)),
            Piece::Coin => age.and_then(goods::payment).map(|coin| rack * coin),
        };
        if let Some(pose) = pose {
            if *transform != pose {
                *transform = pose;
            }
            if *visible != Visibility::Inherited {
                *visible = Visibility::Inherited;
            }
        } else if *visible != Visibility::Hidden {
            *visible = Visibility::Hidden;
        }
    }
    for (rig, skin, mut world) in &mut visitor {
        let (root, bones) = sailor::pose(rig, &station, &game, rest, age, seconds);
        *world = deck * root;
        for (&id, bone) in skin.joints.iter().zip(bones) {
            *links.get_mut(id).expect("sailor joint") = *world * bone;
        }
    }
}

#[cfg(test)]
mod tests;
