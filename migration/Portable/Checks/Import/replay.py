"""Replay a legal deposit transfer and a separate changed-cause market return."""
import gzip
import hashlib
import os
from pathlib import Path
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
PRIVATE = HERE.parents[3] / ".local/reference"
BANKED = "b510cd638539f3eecae742025ef1db763ffa2829d53a15bc8458e247efacfc6f"
TRANSFERRED = "7722da9ac7287ef1df6e6554d795b7be44761570aad78f09128ce24f05d92579"
EXIT = "3a4ef4e18576eae719242ddbec5721b53cf4107e2374f01155f18d1a6e3a5aa9"
COMMANDS = "0fe4ee019b20fa61afaecb2d3950563d3b37075a903286f0faed2f04c7d4bb8a"
RESIDENT = "baff9704298213d1a5dc4a9e4db27c1dfd3e1ee821b2f40136299e5de20846c6"
WITNESS = """
use sim::Expedition;
use std::{env, fs};
use wire::{Action, Input, harbor::Grip};

fn market() {
    let mut game = Expedition::restore(&fs::read("exit.bin").unwrap()).unwrap();
    assert_eq!(game.hash(), "fb775f1669609ae714f8b9668ccf2e3336a0a356b29089494399493c6bd2b470");
    for line in fs::read_to_string("inputs.ndjson").unwrap().lines() {
        let Ok(input) = serde_json::from_str::<Input>(line) else { continue };
        if input.seq <= game.view().players[0].ack { continue; }
        if input.seq > 12852 { break; }
        assert!(input.valid());
        game.step([Some(input), None, None, None]);
        assert_eq!(input.seq, game.view().players[0].ack);
    }
    let saved = game.checkpoint();
    for action in [Action::None, Action::Drop] {
        let mut game = Expedition::restore(&saved).unwrap();
        assert_eq!(game.checkpoint(), saved);
        let me = game.view().players[0];
        let command = Input { seq: me.ack + 1, action, yaw: me.body.yaw, pitch: me.pitch, ..Input::default() };
        assert!(command.valid() && command.seq == 12853);
        game.step([Some(command), None, None, None]);
        let dropped = action == Action::Drop;
        let mut first_claim = None;
        for _ in 0..332 {
            game.step([None; 4]);
            let view = game.view();
            if let Grip::Resident(id) = view.cargo.grip {
                first_claim.get_or_insert((view.tick, id));
            }
        }
        let view = game.view();
        assert_eq!((game.map().seed, view.run, view.tick, view.clock), (7, 0, 13185, 13185));
        assert!(!view.won && view.hold.count() == 0 && !view.players[0].trophy);
        assert_eq!(first_claim, dropped.then_some((13184, 8)));
        if dropped {
            assert_eq!(view.cargo.grip, Grip::Resident(8));
            assert_eq!(game.residents()[8].load_kg, 16);
            let bytes = game.checkpoint();
            let next = Expedition::restore(&bytes).unwrap();
            assert_eq!(next.checkpoint(), bytes);
            assert_eq!(next.hash(), "45786a856f065fb3ef46a6aeba0b61c3e2fa611bd2cee521bcbd8b585502d90a");
            fs::write("resident.bin", bytes).unwrap();
        } else {
            assert_eq!(view.cargo.grip, Grip::Player(0));
        }
    }
}

fn main() {
    let path = env::args().nth(1).unwrap();
    let mut game = Expedition::restore(&fs::read(path).unwrap()).unwrap();
    assert_eq!(game.hash(), "6385d1fe7f60f48a016f6c1752faf55b6e64473202b982b16ad2a4085a24bc91");
    let me = game.view().players[0];
    let depart = Input {
        seq: me.ack + 1,
        yaw: me.body.yaw,
        action: Action::New,
        ..Default::default()
    };
    assert!(depart.valid());
    game.step([Some(depart), None, None, None]);
    let bytes = game.checkpoint();
    let next = Expedition::restore(&bytes).unwrap();
    assert_eq!(next.checkpoint(), bytes);
    assert_eq!(next.hash(), "a183b559637d976d2b1aae032a0ab1115c7b3d4264d277fdf549665284cb6c37");
    assert_eq!((next.map().seed, next.view().run, next.view().tick), (0, 2, 0));
    assert_eq!(next.view().hold.recent().collect::<Vec<_>>(), [7, 12]);
    fs::write("observed.bin", bytes).unwrap();
    market();
}
"""


def main():
    if len(sys.argv) != 2:
        raise SystemExit("Supply the private voyage capture directory.")
    saved = (Path(sys.argv[1]) / "1-banked.bin").resolve()
    if not saved.is_relative_to(PRIVATE) or saved.stat().st_size != 152263:
        raise SystemExit("Expected the private reference voyage.")
    original = saved.read_bytes()
    if hashlib.sha256(original).hexdigest() != BANKED:
        raise SystemExit("Wrong source checkpoint.")
    departure = saved.with_name("0-exit.bin")
    if departure.is_symlink() or departure.stat().st_size != 160238:
        raise SystemExit("Missing private return checkpoint.")
    with gzip.open(HERE.parents[2] / "reference/inputs-v1.ndjson.gz") as stream:
        commands = stream.read(3326260)
    exit_bytes = departure.read_bytes()
    if hashlib.sha256(exit_bytes).hexdigest() != EXIT or hashlib.sha256(commands).hexdigest() != COMMANDS:
        raise SystemExit("Unexpected return inputs.")
    with gzip.open(HERE / "third-v1.bin.gz") as stream:
        expected = stream.read(101329)
    if hashlib.sha256(expected).hexdigest() != TRANSFERRED:
        raise SystemExit("Changed transfer fixture.")

    # Cargo may use a deps directory or per-package output directories.
    # Reuse its existing optimized libraries. No second simulation build.
    release = PRIVATE / "target/release"
    args = ["rustc", "--edition=2024", "-Ccodegen-units=1", "observe.rs", "-o", "observe"]
    for folder in sorted(release.glob("build/*/*/out")) + [release / "deps"]:
        if folder.is_dir():
            args.append(f"-Ldependency={folder}")
    for name in ("sim", "wire", "serde_json"):
        libs = list(release.rglob(f"lib{name}-*.rlib"))
        if len(libs) != 1:
            raise SystemExit(f"Expected one pinned {name} artifact from capture.py voyage.")
        args.extend(["--extern", f"{name}={libs[0]}"])

    env = {k: v for k, v in os.environ.items() if not k.startswith(("LAB_", "LABYRINTH_"))}
    with tempfile.TemporaryDirectory(dir=PRIVATE) as work:
        folder = Path(work)
        (folder / "observe.rs").write_text(WITNESS)
        (folder / "banked.bin").write_bytes(original)
        (folder / "exit.bin").write_bytes(exit_bytes)
        (folder / "inputs.ndjson").write_bytes(commands)
        subprocess.run(args, cwd=folder, env=env, check=True)
        subprocess.run(["./observe", "banked.bin"], cwd=folder, env=env, check=True)
        if (folder / "observed.bin").read_bytes() != expected:
            raise SystemExit("Different third landing.")
        carrying = (folder / "resident.bin").read_bytes()
        if hashlib.sha256(carrying).hexdigest() != RESIDENT:
            raise SystemExit("Different resident pickup.")
        portable = HERE.parents[1] / "bin/Release/net10.0/Portable.dll"
        subprocess.run(["dotnet", portable, "import", "--resident"], input=carrying, env=env,
                       cwd=HERE.parents[3], check=True)
    print("The original two deposits and next-voyage input reproduced all 101328 checkpoint bytes.")


if __name__ == "__main__":
    main()
