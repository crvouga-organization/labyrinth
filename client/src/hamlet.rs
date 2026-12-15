//! The offline estuary bake supplies the land, public works and river.
//! Houses share their construction kit and have independent visibility bounds.
use super::paint::*;
use super::thresholds::Entry;
pub(super) use estuary::House;
use lab_paint::estuary;
use lab_paint::house as kit;
use wire::{P, RESIDENTS, biome, commerce, lanes, terrain::town};

mod care;
use care::Care;

pub(super) fn build(seed: u64) -> Result<estuary::District, String> {
    let data = wire::content::read(
        "estuary",
        include_bytes!("../../content/current/estuary.pack"),
        estuary::MAGIC,
        estuary::LIMIT,
    )?;
    estuary::read(&data, seed).ok_or_else(|| {
        format!("Missing port survey for world {seed}. Restore its matching content release.")
    })
}

pub(super) fn bank() -> Result<std::borrow::Cow<'static, [u8]>, String> {
    wire::content::read(
        "houses",
        include_bytes!("../../content/current/houses.pack"),
        kit::MAGIC,
        kit::BYTE_LIMIT,
    )
}

// The wardrobe and the joiner share the island's three swatches.
// Grove and reed cover weight the renewed finish on timber and woven cloth.
// Exposure, damp and years in use let more of the original trade colour show.
#[derive(Clone, Copy)]
struct Finish {
    dye: [u32; 3],
    timber: f32,
    fabric: f32,
}

impl Finish {
    fn new(house: &House, dye: [u32; 3], [grove, reed, exposed]: [f32; 3]) -> Self {
        let age = f32::from(house.patina) / 255.;
        let damp = f32::from(house.damp) / 255.;
        let retained = (1. - 0.35 * exposed) * (1. - 0.45 * age) * (1. - 0.25 * damp);
        Self {
            dye,
            timber: retained * (0.14 + 0.24 * grove),
            fabric: retained * (0.18 + 0.29 * reed),
        }
    }

    fn apply(self, face: &mut kit::Face) {
        // MILLh002 tags dyed cloth and upright wood separately from the
        // oak rails, iron, panes, plaster, slate and bare stone.
        let coverage = match face.control & kit::MATERIAL {
            8 if face.control & 0xe0 == kit::FRONT => self.timber,
            7 => self.fabric,
            _ => return,
        };
        let [primary, light, dark] = self.dye;
        let n = face.len();
        for color in &mut face.colors[..n] {
            let [_, r, g, b] = color.to_be_bytes();
            let tone = (f32::from(r) + 2. * f32::from(g) + f32::from(b)) / 510.;
            let (lo, hi, t) = if tone <= 1. {
                (dark, primary, tone)
            } else {
                (primary, light, tone - 1.)
            };
            let channel = |i: u32, input: u8| {
                let a = ((lo >> i) & 255) as f32;
                let b = ((hi >> i) & 255) as f32;
                let c = f32::from(input);
                (c + coverage * (a + (b - a) * t - c)).round() as u8
            };
            *color = u32::from_be_bytes([0, channel(16, r), channel(8, g), channel(0, b)]);
        }
    }
}

fn paint_shell(
    wall: &mut Paint,
    house: &House,
    faces: kit::Faces<'_>,
    mut finish: Finish,
    care: Care,
    mut entry: Option<&mut Entry>,
) {
    let fit = &house.fit;
    finish.timber *= 1. - care.loss;
    finish.fabric *= 1. - care.loss;
    for cut in faces.filter_map(|face| care.stock(face)) {
        let Some(mut face) = fit.place(cut) else {
            continue;
        };
        finish.apply(&mut face);
        let b = match entry.as_deref_mut() {
            Some(home) => home.surface(&cut, wall),
            None => &mut *wall,
        };
        let points = face.points.map(Vec3::from_array);
        let normal = (points[1] - points[0]).cross(points[2] - points[0]);
        care.paint(b, &face, &points, normal, fit.sill);
    }
    wall.surface(0);
}

/// All placement decisions came from the archived census. Both
/// visibility levels use the same fitted shell, address and weathering.
pub(super) fn house_batches(
    seed: u64,
    houses: &[House],
    body: &[u8],
    mut emit: impl FnMut(P, Paint, Paint),
) -> Result<Vec<Entry>, &'static str> {
    let bank = kit::Kit::read(body)?;
    let island = biome::island(seed);
    let port = commerce::site(seed);
    let dye = island.palette();
    let homes = std::array::from_fn::<_, RESIDENTS, _>(|id| lanes::dwelling(seed, id));
    let mut entries = Vec::with_capacity(RESIDENTS);
    for (plot, house) in houses.iter().enumerate() {
        let mut street = Paint::default();
        let mut distant = Paint::default();
        let trade = kit::TRADES[usize::from(house.trade)];
        let style = usize::from(house.style);
        let mut entry = homes
            .iter()
            .position(|h| h.plot == plot)
            .map(|id| Entry::new(id, homes[id], &house.fit));
        let finish = Finish::new(house, dye, island.shares);
        let care = Care::new(house, island, port, town::household(seed, plot));
        paint_shell(
            &mut street,
            house,
            bank.faces(trade, style),
            finish,
            care,
            entry.as_mut(),
        );
        paint_shell(
            &mut distant,
            house,
            bank.distant(trade, style),
            finish,
            care,
            None,
        );
        if let Some(mut entry) = entry {
            entry.finish(&mut street)?;
            entries.push(entry);
        }
        emit(house.fit.center, street, distant);
    }
    if entries.len() != RESIDENTS {
        return Err("each resident needs a separate fitted house");
    }
    Ok(entries)
}

#[test]
fn changing_local_supply_preserves_the_fitted_house_and_unpainted_surfaces() {
    let seed = 7;
    let port = build(seed).unwrap();
    let island = biome::island(seed);
    let body = bank().unwrap();
    let kit = kit::Kit::read(&body).unwrap();
    let [grove, reed, exposed] = island.shares;
    let growth = grove + reed;
    let mut changed = [0; 2];
    let mut unchanged = 0;
    // Hold the wall, trade, weathering and dye fixed. Exchange the two
    // sources of plant material on the same amount of productive ground.
    for (i, trade) in kit::TRADES.into_iter().enumerate() {
        let house = &port.houses[i];
        let dye = island.palette();
        let timber = Finish::new(house, dye, [growth, 0., exposed]);
        let reeds = Finish::new(house, dye, [0., growth, exposed]);
        for style in 0..kit::STYLES {
            for cut in kit.faces(trade, style).chain(kit.distant(trade, style)) {
                let Some(original) = house.fit.place(cut) else {
                    continue;
                };
                let (mut a, mut b) = (original, original);
                timber.apply(&mut a);
                reeds.apply(&mut b);
                assert_eq!((a.points, b.points), (original.points, original.points));
                assert_eq!((a.control, b.control), (original.control, original.control));
                match original.control & kit::MATERIAL {
                    8 if original.control & 0xe0 == kit::FRONT => {
                        changed[0] += usize::from(a.colors != b.colors)
                    }
                    7 => changed[1] += usize::from(a.colors != b.colors),
                    _ => {
                        assert_eq!(a.colors, original.colors);
                        assert_eq!(b.colors, original.colors);
                        unchanged += 1;
                    }
                }
            }
        }
    }
    assert!(changed.iter().all(|&n| n > 0) && unchanged > 0);
    eprintln!("wood and cloth faces changed {changed:?}, other surfaces unchanged {unchanged}");
}
