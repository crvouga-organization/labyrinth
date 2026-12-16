//! Temporary observer for an archive of the pinned release. No game code imports this.
use serde_json::{Value, json};
use sim::Expedition;
use std::{fs, path::Path};
use wire::{Action, HZ, Input, MAX, p};

mod life;
mod survey;
mod voyage;

const BASE: &str = "4df38544ff5f5e661dcd310b4c503804f9bf8c7c";

fn write(root: &Path, name: &str, data: Value) {
    let path = root.join(name);
    let mut bytes = serde_json::to_vec_pretty(&data).unwrap();
    bytes.push(b'\n');
    fs::write(path, bytes).unwrap();
}

fn frame(game: &Expedition) -> Value {
    let v = game.view();
    let me = v.players[0];
    json!({
        "tick": v.tick, "clock": v.clock, "ack": me.ack,
        "yaw": me.body.yaw, "pitch": me.pitch, "slot": me.selected, "voice": me.voice,
        "run": v.run, "hold": v.hold.count(), "won": v.won,
        "x": me.body.pos.x, "y": me.body.y, "z": me.body.pos.z
    })
}

fn golden(root: &Path) {
    let mut game = Expedition::new(7);
    game.join(0);
    let initial = frame(&game);
    let first = Input {
        seq: 1,
        walk: p(0., 0.),
        yaw: 0.25,
        pitch: -0.125,
        slot: 2,
        loud: 150,
        action: Action::New,
    };
    let next = Input {
        seq: 3,
        yaw: -0.5,
        pitch: 0.125,
        slot: 3,
        loud: 42,
        ..Default::default()
    };
    let mut steps = Vec::new();
    for input in [
        first,
        Input { seq: 1, ..next },
        next,
        Input { seq: 2, ..first },
        Input {
            seq: 4,
            ..Default::default()
        },
    ] {
        assert!(input.valid());
        game.step([Some(input), None, None, None]);
        steps.push(json!({"input":input, "expected":frame(&game)}));
    }
    game.leave(0);
    let saved = game.checkpoint();
    game.step([None; MAX]);
    assert_eq!(game.checkpoint(), saved);
    write(
        root,
        "golden-v1.json",
        json!({
            "schema":1, "base":BASE, "seed":"7", "hz":HZ, "initial":initial, "steps":steps,
            "empty_room_tick":game.view().tick,
        }),
    );
}

fn main() {
    let args: Vec<_> = std::env::args().collect();
    let root = Path::new(&args[2]);
    fs::create_dir_all(root).unwrap();
    match args[1].as_str() {
        "golden" => golden(root),
        "survey" => survey::record(root),
        "landing" => voyage::landing(root),
        "voyage" => voyage::record(root, 7),
        "replay" => voyage::replay(root),
        "life" => life::record(root),
        other => panic!("unknown observation: {other}"),
    }
}
