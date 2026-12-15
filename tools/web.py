"""Build a public browser client for the same Worker that handles room upgrades."""
import gzip
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[1]
WEB = ROOT / "client/web"
ASSETS = ROOT / "client/assets"
PUBLIC = ROOT / "platform/cloudflare/public"
TARGET = "wasm32-unknown-unknown"


def package(out, wasm):
    # Allowlist runtime files. Never copy a checkout, artist sources or a local invitation.
    for name in ["index.html", "style.css", "play.js", "village.webp", "_headers"]:
        shutil.copyfile(WEB / name, out / name)
    (out / "assets").mkdir()
    for shader in ASSETS.glob("*.wgsl"):
        shutil.copyfile(shader, out / "assets" / shader.name)
    hangings = []
    for meta in sorted(ASSETS.glob("packs/*/*/asset.json")):
        model = meta.with_name("model.glb")
        rel = model.relative_to(ASSETS)
        target = out / "assets" / rel
        target.parent.mkdir(parents=True)
        shutil.copyfile(model, target)
        info = json.loads(meta.read_bytes())
        hangings.append([rel.as_posix(), {key: info[key] for key in ["placements", "motion"]}])
    (out / "art.js").write_text(f"window.labHanging = () => JSON.stringify({json.dumps(hangings)});\n")
    subprocess.run(["wasm-bindgen", "--target", "web", "--no-typescript", "--remove-name-section",
                    "--out-dir", out, wasm], check=True)
    raw = out / "client_bg.wasm"
    (out / "client.wasm.gz").write_bytes(gzip.compress(raw.read_bytes(), compresslevel=6, mtime=0))
    raw.unlink()
    for path in out.rglob("*"):
        if path.is_file() and path.stat().st_size > 25 * 1024**2:
            raise SystemExit(f"Worker asset exceeds 25 MiB: {path.relative_to(out)}. Reduce the browser build.")
    print(f"Browser client {(out / 'client.wasm.gz').stat().st_size:,} compressed bytes")


def main():
    if not shutil.which("wasm-bindgen"):
        raise SystemExit("Install wasm-bindgen-cli 0.2.130. See docs/deployment.md.")
    subprocess.run(["cargo", "build", "--locked", "--profile", "browser", "-p", "client",
                    "--target", TARGET], cwd=ROOT, check=True)
    target = ROOT / os.getenv("CARGO_TARGET_DIR", "target")
    with tempfile.TemporaryDirectory(dir=PUBLIC.parent) as temp:
        out = Path(temp) / "public"
        out.mkdir()
        package(out, target / TARGET / "browser/client.wasm")
        if PUBLIC.exists():
            shutil.rmtree(PUBLIC)
        out.rename(PUBLIC)


if __name__ == "__main__":
    main()
