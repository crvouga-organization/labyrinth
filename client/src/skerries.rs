//! Static outcrops. Upload each pair of paints once and share the mesh handles.
use lab_paint::skerries as bank;
pub use bank::{Kind, Outcrop};

pub fn load() -> Vec<Outcrop> {
    let bytes = wire::content::read(
        "skerries",
        include_bytes!("../../content/current/skerries.pack"),
        bank::MAGIC,
        bank::LIMIT,
    )
    .unwrap_or_else(|error| panic!("{error}"));
    bank::decode(&bytes).unwrap_or_else(|error| panic!("skerries.pack: {error}"))
}
