//! The home ship is one precompiled kit. Changing island moves the entire
//! kit to that surveyed anchorage. Only the saved hold changes the gallery.
use super::*;
use wire::flagship as ship;

use format::{GLASS, NUMERALS, PARTS, SEALS, TROPHIES, VARIANTS};
use lab_paint::flagship as format;

fn load() -> std::result::Result<[Paint; PARTS], String> {
    let body = wire::content::read(
        "flagship",
        include_bytes!("../../content/current/flagship.pack"),
        format::MAGIC,
        format::LIMIT,
    )?;
    format::read(&body)
}

pub(super) fn check() -> std::result::Result<(), String> {
    load().map(drop)
}

#[derive(Debug, PartialEq, Eq, Clone, Copy)]
struct Record {
    total: u32,
    islands: [Option<u64>; TROPHIES],
}

impl Record {
    fn new(total: u32, recent: impl Iterator<Item = u64>, seated: bool) -> Self {
        // Five saved entries allow all four existing mounts to survive the
        // award. Withhold the newest one while it is still in the deck jaws.
        let mut islands = [None; TROPHIES];
        let mut previous = None;
        let mut used = 0;
        for id in recent {
            let next = if seated {
                previous.replace(id)
            } else {
                Some(id)
            };
            if let Some(id) = next {
                if used == TROPHIES {
                    islands.rotate_left(1);
                } else {
                    used += 1;
                }
                islands[used - 1] = Some(id);
            }
        }
        Self { total, islands }
    }

    /// Hand-set decimal strokes on the plaque, centred even after a carry.
    /// The full tally outlasts the four most recent trophies on the rack.
    fn digit(self, place: usize) -> Option<(usize, f32)> {
        let last = self.total.checked_ilog10().unwrap_or(0) as usize;
        if place > last {
            return None;
        }
        let value = (self.total / 10u32.pow(place as u32)) % 10;
        Some((value as usize, (0.5 * last as f32 - place as f32) * 0.127))
    }
}

#[derive(Component)]
pub(super) struct Gallery {
    previous: Option<Record>,
    ship: Vec3,
    glasses: [Entity; TROPHIES],
    seals: [Entity; TROPHIES],
    places: [Entity; 10],
    kit: [Handle<Mesh>; PARTS],
}

#[derive(Component)]
pub(super) struct Inlay;

pub(super) fn spawn(
    commands: &mut Commands,
    meshes: &mut Assets<Mesh>,
    surface: &Handle<Surface>,
    seed: u64,
) {
    let kit = load()
        .expect("python3 tools/content.py bake flagship")
        .map(|paint| meshes.add(paint.mesh()));
    let ship = at(ship::origin(seed), harbor::DECK);
    for piece in &kit[..format::FIXED] {
        commands.spawn((
            District,
            Mesh3d(piece.clone()),
            MeshMaterial3d(surface.clone()),
            Transform::from_translation(ship),
        ));
    }
    let mut fitting = |mesh: usize, center: P, y: f32| {
        commands
            .spawn((
                District,
                Inlay,
                Mesh3d(kit[mesh].clone()),
                MeshMaterial3d(surface.clone()),
                Transform::from_translation(ship + at(center, y)),
                Visibility::Hidden,
            ))
            .id()
    };
    let glasses = std::array::from_fn(|i| fitting(GLASS, format::mount(i), format::SHELF));
    let seals = std::array::from_fn(|i| {
        let center = format::mount(i) + p(ship::GALLERY.half.x + 0.013, 0.);
        fitting(SEALS, center, 0.665)
    });
    let places = std::array::from_fn(|_| fitting(NUMERALS, ship::GALLERY.center, format::TALLY));
    commands.spawn((
        District,
        Gallery {
            previous: None,
            ship,
            glasses,
            seals,
            places,
            kit,
        },
    ));
}

pub(super) fn update(
    g: Res<Game>,
    mut galleries: Query<&mut Gallery>,
    mut pieces: Query<(&mut Visibility, &mut Transform, &mut Mesh3d), With<Inlay>>,
) {
    let hold = &g.view.hold;
    let seated = g.view.won && g.view.cargo.grip == harbor::Grip::Secured;
    let record = Record::new(hold.count(), hold.recent(), seated);
    for mut gallery in &mut galleries {
        if gallery.previous == Some(record) {
            continue;
        }
        gallery.previous = Some(record);
        for (i, island) in record.islands.into_iter().enumerate() {
            let visibility = if island.is_some() {
                Visibility::Inherited
            } else {
                Visibility::Hidden
            };
            let (mut visible, mut tr, _) = pieces.get_mut(gallery.glasses[i]).unwrap();
            *visible = visibility;
            if let Some(id) = island {
                tr.rotation = Quat::from_rotation_y((wire::stream(id, 94) % 1047) as f32 * 0.001);
            }
            let (mut visible, _, mut seal) = pieces.get_mut(gallery.seals[i]).unwrap();
            *visible = visibility;
            if let Some(id) = island {
                // An old island may no longer be installed. The maker's mark
                // uses its complete identity without looking up terrain.
                let mark = (wire::stream(id, 93) % VARIANTS as u64) as usize;
                seal.0 = gallery.kit[SEALS + mark].clone();
            }
        }
        for (place, &entity) in gallery.places.iter().enumerate() {
            let (mut visible, mut tr, mut glyph) = pieces.get_mut(entity).unwrap();
            if let Some((digit, offset)) = record.digit(place) {
                let center = ship::GALLERY.center + p(ship::GALLERY.half.x + 0.018, offset);
                tr.translation = gallery.ship + at(center, format::TALLY);
                glyph.0 = gallery.kit[NUMERALS + digit].clone();
                *visible = Visibility::Inherited;
            } else {
                *visible = Visibility::Hidden;
            }
        }
    }
}

#[test]
fn the_display_retains_high_ids_and_counts_beyond_the_four_mounts() {
    let empty = Record::new(0, std::iter::empty(), false);
    assert_eq!(empty.islands, [None; TROPHIES]);
    assert_eq!(empty.digit(0), Some((0, 0.)));
    let old = [0, 32, 1, u64::MAX];
    let stored = Record::new(9, old.into_iter(), false);
    assert_eq!(stored.islands, old.map(Some));
    let history = [0, 32, 1, u64::MAX, 33];
    let seated = Record::new(10, history.into_iter(), true);
    assert_eq!(seated.islands, stored.islands);
    assert_eq!(seated.total, 10);
    assert_eq!(Record::new(1, [0].into_iter(), true).islands, empty.islands);
    let gained = Record::new(10, history.into_iter(), false);
    assert_eq!(gained.islands[..3], stored.islands[1..]);
    assert_eq!(gained.digit(0).unwrap().0, 0);
    assert_eq!(gained.digit(1).unwrap().0, 1);
    assert!(gained.digit(2).is_none());
    let full = Record::new(u32::MAX, old.into_iter(), false);
    assert_eq!(full.digit(9).unwrap().0, 4);
    assert_eq!(full.digit(0).unwrap().0, 5);
}

#[test]
fn the_installed_home_kit_decodes_as_one_ship() {
    check().unwrap();
    assert!(format::read(&[]).is_err());
}
