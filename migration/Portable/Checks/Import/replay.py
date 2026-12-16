"""Recheck the single New command using a private, previously built reference archive."""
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
WITNESS = """
use sim::Expedition;
use std::{env, fs};
use wire::{Action, Input};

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
    for name in ("sim", "wire"):
        libs = list(release.rglob(f"lib{name}-*.rlib"))
        if len(libs) != 1:
            raise SystemExit(f"Expected one pinned {name} artifact from capture.py voyage.")
        args.extend(["--extern", f"{name}={libs[0]}"])

    env = {k: v for k, v in os.environ.items() if not k.startswith(("LAB_", "LABYRINTH_"))}
    with tempfile.TemporaryDirectory(dir=PRIVATE) as work:
        folder = Path(work)
        (folder / "observe.rs").write_text(WITNESS)
        (folder / "banked.bin").write_bytes(original)
        subprocess.run(args, cwd=folder, env=env, check=True)
        subprocess.run(["./observe", "banked.bin"], cwd=folder, env=env, check=True)
        if (folder / "observed.bin").read_bytes() != expected:
            raise SystemExit("Different third landing.")
    print("The original two deposits and next-voyage input reproduced all 101328 checkpoint bytes.")


if __name__ == "__main__":
    main()
