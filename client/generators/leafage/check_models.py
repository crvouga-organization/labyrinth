"""Run the actual woodland mesh fixtures against lab-paint without Bevy or a GPU."""
import json
from pathlib import Path
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[3]
SOURCE = ROOT / "client" / "src"


def main():
    build = subprocess.run(
        ["cargo", "build", "--locked", "-j1", "-p", "lab-paint", "--message-format=json"],
        cwd=ROOT, capture_output=True, text=True,
    )
    if build.returncode:
        raise SystemExit(build.stderr + build.stdout)
    # Use Cargo's artifact paths. Layouts differ between toolchains and
    # the target directory may contain several versions of the same crate.
    flags = set()
    for line in build.stdout.splitlines():
        item = json.loads(line)
        for path in map(Path, item.get("filenames", [])):
            if path.suffix in (".rlib", ".so", ".dylib", ".dll"):
                flags.add(f"-Ldependency={path.parent}")
                name = item["target"]["name"]
                if name in ("lab_paint", "wire"):
                    flags.add(f"--extern={name}={path}")
    with tempfile.TemporaryDirectory() as tmp:
        work = Path(tmp)
        for file in ("woodland.rs", "woodland"):
            (work / file).symlink_to(SOURCE / file)
        source = work / "check.rs"
        source.write_text("use lab_paint as paint;\nmod woodland;\n")
        binary = work / "check"
        subprocess.run(
            ["rustc", "--edition", "2024", "--test", *sorted(flags), source, "-o", binary],
            cwd=ROOT, check=True,
        )
        subprocess.run([binary, "--nocapture", "--test-threads=1"], cwd=ROOT, check=True)


if __name__ == "__main__":
    main()
