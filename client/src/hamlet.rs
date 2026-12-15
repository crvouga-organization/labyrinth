//! The offline estuary bake supplies the land, public works and river.
//! Houses share their construction kit and have independent visibility bounds.
#[path = "../generators/estuary/format.rs"]
mod estuary;
mod kit;
use super::paint::*;
pub(super) use estuary::House;
use kit as reader;
use wire::P;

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

fn paint_shell(b: &mut Paint, house: &House, faces: kit::Faces<'_>) {
    let fit = &house.fit;
    let age = f32::from(house.patina) / 255.;
    let wet = f32::from(house.damp) / 255.;
    for face in faces.filter_map(|f| fit.place(f)) {
        let points = face.points.map(Vec3::from_array);
        let normal = (points[1] - points[0]).cross(points[2] - points[0]);
        let height = points[0].y - fit.sill;
        let foot = (1. - height * 0.87).clamp(0., 1.);
        b.exposure(
            foot * 0.5,
            wet * (0.22 + 0.78 * foot),
            age * (0.30 + 0.70 * foot),
        );
        b.surface(face.control & kit::MATERIAL);
        b.face(&points[..face.len()], &face.colors[..face.len()], normal);
    }
    b.surface(0);
}

/// All placement decisions came from the archived census. Both
/// visibility levels use the same fitted shell, address and weathering.
pub(super) fn house_batches(
    houses: &[House],
    body: &[u8],
    mut emit: impl FnMut(P, Paint, Paint),
) -> Result<(), &'static str> {
    let bank = kit::Kit::read(body)?;
    for house in houses {
        let mut street = Paint::default();
        let mut distant = Paint::default();
        let trade = kit::TRADES[usize::from(house.trade)];
        let style = usize::from(house.style);
        paint_shell(&mut street, house, bank.faces(trade, style));
        paint_shell(&mut distant, house, bank.distant(trade, style));
        emit(house.fit.center, street, distant);
    }
    Ok(())
}
