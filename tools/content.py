"""Compile one offline domain, check prebuilt packs, or assemble a versioned release."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
BUNDLED = ROOT / "content/current"
CACHE = ROOT / ".local/content-cache"


def digest(data):
    return hashlib.sha256(data).hexdigest()


def recipes():
    result = {}
    for path in sorted(ROOT.glob("*/generators/*/recipe.json")):
        spec = json.loads(path.read_text())
        name = spec["name"]
        if (name != path.parent.name or not re.fullmatch(r"[a-z0-9_-]+", name)
                or name in result or len(spec["format"].encode("ascii")) != 8):
            raise ValueError(f"invalid or duplicate recipe {path}")
        result[name] = spec
    if not result:
        raise ValueError("No recipes under */generators/*")
    return result


def key(spec):
    # The generator, its toolchain, parameters and declared sources travel together.
    inputs = {"recipe": spec}
    for pattern in ["Cargo.toml", "Cargo.lock", "rust-toolchain.toml", *spec["inputs"]]:
        files = sorted(ROOT.glob(pattern))
        if not files:
            raise ValueError(f"No inputs match {pattern}")
        for path in files:
            inputs[path.relative_to(ROOT).as_posix()] = digest(path.read_bytes())
    return digest(encode(inputs))


def encode(record):
    return (json.dumps(record, sort_keys=True, indent=2) + "\n").encode()


def write(path, data):
    path.parent.mkdir(exist_ok=True, parents=True)
    if path.exists() and path.read_bytes() == data:
        return
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False) as tmp:
        tmp.write(data)
    os.chmod(tmp.name, 0o644)
    os.replace(tmp.name, path)


def receipt(spec, fingerprint, data):
    name = spec["name"]
    if not 40 < len(data) <= spec["limit"] or data[:8] != spec["format"].encode("ascii"):
        raise ValueError(f"{name} exceeds {spec['limit']} bytes or has wrong format")
    return {"domain": name, "version": spec["version"], "format": spec["format"],
            "inputs": fingerprint, "bytes": len(data), "sha256": digest(data)}


def check(spec, out, current=True):
    name = spec["name"]
    info = json.loads((out / f"{name}.json").read_bytes())
    path = out / f"{name}.pack"
    if path.stat().st_size > spec["limit"]:
        raise ValueError(f"Oversized {path}")
    expected = receipt(spec, key(spec) if current else info["inputs"], path.read_bytes())
    if info != expected:
        raise ValueError(f"stale inputs or invalid payload in {out} for {name}")
    return info


def bake(spec, out, cache, rebuild=False):
    name = spec["name"]
    fingerprint = key(spec)
    index = cache / "inputs" / fingerprint
    hit = False
    if not rebuild and index.exists():
        checksum = index.read_text().strip()
        if re.fullmatch("[a-f0-9]{64}", checksum):
            path = cache / "objects" / checksum
            if path.exists() and path.stat().st_size <= spec["limit"]:
                data = path.read_bytes()
                hit = digest(data) == checksum
    if not hit:
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / f"{name}.pack"
            subprocess.run(["cargo", "run", "--locked", "--quiet", "-p", spec["package"],
                            "--example", spec["example"], "--", path, *map(str, spec.get("args", []))],
                           cwd=ROOT, check=True)
            data = path.read_bytes()
    info = receipt(spec, fingerprint, data)
    if key(spec) != fingerprint:
        raise ValueError("Source changed during compilation. Run again.")
    checksum = info["sha256"]
    if rebuild and index.exists() and index.read_text().strip() != checksum:
        raise ValueError(f"Non-reproducible {name} for the same inputs")
    write(cache / "objects" / checksum, data)
    write(index, checksum.encode())
    write(out / f"{name}.pack", data)
    write(out / f"{name}.json", encode(info))
    print(f"{name} {'hit' if hit else 'compiled'} {len(data)} bytes {checksum}")
    return info


def bundle(specs, out, version, dest):
    if not re.fullmatch(r"[a-zA-Z0-9][a-zA-Z0-9._-]{0,62}", version):
        raise ValueError("Choose a short version such as brook-1")
    items = {k: check(v, out) for k, v in specs.items()}
    manifest = encode({"schema": 1, "release": version, "packs": items})
    dest.mkdir(parents=True, exist_ok=True)
    path = dest / f"labyrinth-{version}.zip"
    with tempfile.TemporaryDirectory(dir=dest) as temp:
        tmp = Path(temp) / path.name
        with zipfile.ZipFile(tmp, "w") as archive:
            # Stored members and fixed timestamps avoid host-specific compressor output.
            for name in sorted(["release.json", *[k + s for k in items for s in [".json", ".pack"]]]):
                info = zipfile.ZipInfo(name)
                info.create_system = 3
                info.external_attr = 0o100644 << 16
                data = manifest if name == "release.json" else (out / name).read_bytes()
                if name.endswith(".pack") and digest(data) != items[Path(name).stem]["sha256"]:
                    raise ValueError("Pack changed while assembling. Recheck the inputs.")
                archive.writestr(info, data)
        if path.exists() and path.read_bytes() != tmp.read_bytes():
            raise ValueError(f"{version} already holds different content. Choose a new release.")
        os.replace(tmp, path)
    checksum = digest(path.read_bytes())
    write(path.with_suffix(".sha256"), f"{checksum}  {path.name}\n".encode())
    print(f"{checksum}  {path}")


def verify_release(specs, out):
    manifest = json.loads((out / "release.json").read_text())
    actual = {k: check(spec, out, current=False) for k, spec in specs.items()}
    if manifest["schema"] != 1 or actual != manifest["packs"]:
        raise ValueError("Mixed or incompatible content release")
    print(f"Verified {manifest['release']} ({len(actual)} packs)")


def main():
    specs = recipes()
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("action", choices=("list", "key", "check", "bake", "release", "verify-release"))
    ap.add_argument("domain", nargs="?", choices=sorted(specs))
    ap.add_argument("--out", type=Path, default=BUNDLED)
    ap.add_argument("--cache", type=Path, default=CACHE)
    ap.add_argument("--rebuild", action="store_true", help="ignore cache and compare hashes")
    ap.add_argument("--version", help="required for release")
    ap.add_argument("--dest", type=Path, default=ROOT / ".local/releases")
    args = ap.parse_args()
    if args.action == "list":
        print(json.dumps(sorted(specs)))
        return
    if args.action == "verify-release":
        verify_release(specs, args.out)
        return
    if args.action == "release":
        if not args.version or args.domain:
            ap.error("release needs --version and all domains")
        bundle(specs, args.out, args.version, args.dest)
        return
    for name, spec in specs.items():
        if args.domain and args.domain != name:
            continue
        try:
            if args.action == "key":
                print(key(spec))
            if args.action == "check":
                print(json.dumps(check(spec, args.out)))
            if args.action == "bake":
                bake(spec, args.out, args.cache, args.rebuild)
        except (OSError, KeyError, ValueError, subprocess.CalledProcessError) as e:
            raise SystemExit(f"{e}\nRestore the release or run python3 tools/content.py bake {name}") from e


if __name__ == "__main__":
    main()
