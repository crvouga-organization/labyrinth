//! MILLh002 contract for the offline writer. Keep the compiler independent
//! of the client. The fixture locks this to the shipping reader.
pub const MAGIC: &[u8; 8] = b"MILLh002";
pub const BYTE_LIMIT: usize = 2_000_000;
pub const TRIANGLE_LIMIT: usize = 3200;
pub const DISTANT_LIMIT: usize = 420;
pub const RADIUS: f32 = 2.6;
pub const PLATE: f32 = 3.6;
pub const FOOT: f32 = -2.4;
pub const JAMB: f32 = 0.76;
pub const TIE: f32 = 2.36;
pub type Point = [f32; 3];

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Trade {
    Mill,
    Inn,
    NetLoft,
    Fish,
    Cooper,
    Sail,
    Smoke,
    Home,
    Cottage,
    Store,
}

pub const TRADES: [Trade; 10] = [
    Trade::Mill,
    Trade::Inn,
    Trade::NetLoft,
    Trade::Fish,
    Trade::Cooper,
    Trade::Sail,
    Trade::Smoke,
    Trade::Home,
    Trade::Cottage,
    Trade::Store,
];
pub const STYLES: usize = 2;
pub const TRIANGLE: u8 = 0x10;
pub const FRONT: u8 = 0x20;
pub const ROOF: u8 = 0x40;
pub const WING: u8 = 0x60;
pub const RETURNS: [u8; 3] = [0x80, 0xa0, 0xc0];

pub(crate) struct Face {
    pub control: u8,
    pub points: [Point; 4],
    pub colors: [u32; 4],
}
impl Face {
    pub fn len(&self) -> usize {
        if self.control & TRIANGLE != 0 { 3 } else { 4 }
    }
}
