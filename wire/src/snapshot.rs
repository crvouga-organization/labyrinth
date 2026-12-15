//! Public observation only. Keep View's checkpoint serialization independent.
//! The short form of four acknowledgement counters and the bit fields save
//! 59 bytes per tick without reducing pose precision or update frequency.
use super::*;
use serde::{Deserializer, Serializer};

#[derive(Serialize, Deserialize)]
#[serde(remote = "View")]
pub(super) struct Frame {
    tick: u64,
    clock: u32,
    #[serde(serialize_with = "encode", deserialize_with = "decode")]
    players: [Player; MAX],
    load: f32,
    gate: f32,
    latched: bool,
    barrel: Actor,
    holder: Option<u8>,
    apple: Option<P>,
    goat: Actor,
    hunter: Actor,
    found: bool,
    cargo: harbor::Cargo,
    won: bool,
    doors: valley::Lifts,
    wickets: valley::wicket::Angles,
    lock: valley::lock::State,
    crop: u16,
    wipe: bool,
    run: u32,
    scared: bool,
    feeding: bool,
}

#[derive(Serialize, Deserialize)]
struct Seat {
    pos: P,
    y: f32,
    yaw: f32,
    pitch: f32,
    voice: u8,
    ack: u32,
    flags: u16,
}

fn compact(p: Player) -> Seat {
    let life: u16 = match p.life {
        Life::Awake => 0,
        Life::Down => 1,
        Life::Dead => 2,
        Life::Asleep => 3,
    };
    let mut flags = life
        | (u16::from(p.selected) << 2)
        | (u16::from(p.body.alive) << 4)
        | (u16::from(p.body.moving) << 5)
        | (u16::from(p.online) << 6)
        | (u16::from(p.trophy) << 7);
    for (i, &occupied) in p.slots.iter().enumerate() {
        flags |= u16::from(occupied) << (8 + i);
    }
    Seat {
        pos: p.body.pos,
        y: p.body.y,
        yaw: p.body.yaw,
        pitch: p.pitch,
        voice: p.voice,
        ack: p.ack as u32,
        flags,
    }
}

fn expand(p: &Seat, high: u32) -> Player {
    let f = p.flags;
    Player {
        body: Actor {
            pos: p.pos,
            y: p.y,
            yaw: p.yaw,
            alive: f & 16 != 0,
            moving: f & 32 != 0,
        },
        life: match f & 3 {
            0 => Life::Awake,
            1 => Life::Down,
            2 => Life::Dead,
            _ => Life::Asleep,
        },
        ack: (u64::from(high) << 32) | u64::from(p.ack),
        slots: std::array::from_fn(|i| f & (1 << (8 + i)) != 0),
        selected: ((f >> 2) & 3) as u8,
        online: f & 64 != 0,
        trophy: f & 128 != 0,
        voice: p.voice,
        pitch: p.pitch,
    }
}

fn encode<S: Serializer>(players: &[Player; MAX], s: S) -> std::result::Result<S::Ok, S::Error> {
    if players.iter().any(|p| p.selected as usize >= p.slots.len()) {
        return Err(serde::ser::Error::custom("invalid active slot"));
    }
    let high = players
        .iter()
        .any(|p| p.ack > u64::from(u32::MAX))
        .then(|| players.map(|p| (p.ack >> 32) as u32));
    (players.map(compact), high).serialize(s)
}

fn decode<'de, D: Deserializer<'de>>(d: D) -> std::result::Result<[Player; MAX], D::Error> {
    let (seats, high) = <([Seat; MAX], Option<[u32; MAX]>)>::deserialize(d)?;
    let high = high.unwrap_or_default();
    Ok(std::array::from_fn(|i| expand(&seats[i], high[i])))
}

#[test]
fn every_combination_of_pack_life_and_motion_survives() {
    for flags in 0..4096 {
        let original = Seat {
            pos: p(-375.03, 445.95),
            y: 1.5,
            yaw: 1.8,
            pitch: -0.018,
            voice: 248,
            ack: u32::MAX,
            flags,
        };
        let p = expand(&original, u32::MAX);
        assert_eq!(p.ack, u64::MAX);
        assert_eq!(compact(p).flags, flags);
    }
}
