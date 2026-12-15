//! The browser owns the socket and event loop. Keep at most one pending
//! frame even when the player backgrounds the tab. Audio follows replies.
use super::*;
use bincode::Options;
use std::cell::RefCell;
use wasm_bindgen::prelude::*;

struct Room {
    id: usize,
    map: Layout,
    ack: u64,
    input: Input,
    latest: Option<wire::Update>,
    sound: sound::Sound,
}

thread_local! {
    static ROOM: RefCell<Option<Room>> = const { RefCell::new(None) };
}

#[wasm_bindgen]
extern "C" {
    #[wasm_bindgen(js_namespace = window, js_name = labReady)]
    fn ready();
    #[wasm_bindgen(js_namespace = window, js_name = labPlaying)]
    pub(super) fn playing() -> bool;
}

fn decode<T: serde::de::DeserializeOwned>(data: &[u8]) -> std::result::Result<T, JsError> {
    bincode::DefaultOptions::new()
        .with_fixint_encoding()
        .with_limit(65536)
        .reject_trailing_bytes()
        .deserialize(data)
        .map_err(|_| JsError::new("Invalid room packet"))
}

#[wasm_bindgen]
pub fn hello(ticket: &str) -> std::result::Result<Vec<u8>, JsError> {
    let token = ticket
        .parse()
        .map_err(|_| JsError::new("Invalid return ticket"))?;
    Ok(bincode::serialize(&Hello {
        version: VERSION,
        token,
    })?)
}

#[wasm_bindgen]
pub fn welcome(data: &[u8]) -> std::result::Result<String, JsError> {
    let (id, token, map, view) = match decode(data)? {
        Reply::Welcome {
            slot,
            token,
            map,
            view,
        } if usize::from(slot) < MAX && token != 0 => (usize::from(slot), token, map, view),
        Reply::Denied(reason)
            if matches!(
                reason.as_str(),
                "incompatible protocol"
                    | "room full or unknown return ticket"
                    | "already connected"
            ) =>
        {
            return Err(JsError::new(&reason));
        }
        _ => return Err(JsError::new("Unable to join this room")),
    };
    let player = view.players[id];
    let yaw = player.body.yaw;
    let pitch = player.pitch;
    ROOM.set(Some(Room {
        id,
        map: map.clone(),
        ack: player.ack,
        input: Input {
            yaw,
            pitch,
            slot: player.selected.min(3),
            ..default()
        },
        latest: None,
        sound: sound::Sound::start(),
    }));
    play(Game {
        id,
        map,
        view,
        yaw,
        pitch,
        action: Action::None,
        slot: player.selected.min(3),
        birds: default(),
        residents: default(),
        mode: String::new(),
        photo_tick: 0,
        eye: Vec3::ZERO,
    })
    .map_err(|_| JsError::new("Could not start rendering"))?;
    Ok(token.to_string())
}

#[wasm_bindgen]
pub fn exchange(packet: &[u8]) -> std::result::Result<Vec<u8>, JsError> {
    ROOM.with_borrow_mut(|state| {
        let r = state.as_mut().ok_or_else(|| JsError::new("Join first"))?;
        if !packet.is_empty() {
            let mut u: wire::Update = decode(packet)?;
            r.ack = u.view.players[r.id].ack;
            if let Some(m) = &u.map {
                r.map = m.clone();
            } else if let Some(prev) = r.latest.take() {
                u.map = prev.map; // preserve a restart between display frames
            }
            r.sound
                .update(&r.map, &u.view, r.id, r.input.yaw, &u.residents, &u.birds);
            r.latest = Some(u);
        }
        if !playing() {
            r.input.walk = default();
            r.input.action = Action::None;
        }
        r.input.seq = r.ack + 1;
        let bytes = bincode::serialize(&r.input)?;
        r.input.action = Action::None;
        Ok(bytes)
    })
}

pub(super) fn submit(input: Input) -> bool {
    ROOM.with_borrow_mut(|state| {
        let r = state.as_mut().unwrap();
        let free = r.input.action == Action::None;
        r.input = Input {
            action: if free { input.action } else { r.input.action },
            ..input
        };
        free
    })
}

pub(super) fn take_view() -> std::result::Result<wire::Update, mpsc::TryRecvError> {
    ROOM.with_borrow_mut(|state| state.as_mut().and_then(|r| r.latest.take()))
        .ok_or(mpsc::TryRecvError::Empty)
}

pub(super) fn report(mut frames: Local<u8>) {
    if *frames < 8 {
        *frames += 1;
        if *frames == 8 {
            ready();
        }
    }
}
