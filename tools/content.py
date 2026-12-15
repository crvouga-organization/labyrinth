"""Compile one offline domain, check prebuilt packs, or bundle content by digest."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
import tomllib
import zipfile

ROOT = Path(__file__).resolve().parents[1]
BUNDLED = ROOT / "content/current"
CACHE = ROOT / ".local/content-cache"


def digest(data):
    return hashlib.sha256(data).hexdigest()


def recipes():
    result = {}
    # Contributor studies and preflight copies in .local are not owners.
    for path in sorted(ROOT.glob("[!.]*/generators/*/recipe.json")):
        spec = json.loads(path.read_text())
        name = spec["name"]
        if (name != path.parent.name or not re.fullmatch(r"[a-z0-9_-]+", name)
                or name in result or len(spec["format"].encode("ascii")) != 8):
            raise ValueError(f"invalid or duplicate recipe {path}")
        result[name] = spec
    if not result:
        raise ValueError("No recipes under */generators/*")
    return ordered(result)


def ordered(specs):
    """A downstream compiler sees exactly the same survey as the game."""
    ready = {}
    visiting = []

    def visit(name):
        if name not in specs:
            raise ValueError(f"{visiting[-1]} requires missing content domain {name}")
        if name in visiting:
            raise ValueError("content cycle " + " -> ".join([*visiting, name]))
        if name in ready:
            return
        visiting.append(name)
        needs = specs[name].get("requires", [])
        if not isinstance(needs, list) or not all(isinstance(x, str) for x in needs):
            raise ValueError(f"{name} needs a list of content domain names")
        for parent in needs:
            visit(parent)
        visiting.pop()
        ready[name] = specs[name]

    for name in specs:
        visit(name)
    return ready


def dependencies(package, lock, manifest):
    # A change to the renderer or host must not invalidate every offline pack.
    # Cargo.lock uses "name", "name version" or "name version (source)" edges.
    by_name = {}
    for row in lock["package"]:
        by_name.setdefault(row["name"], []).append(row)
    pending = [package]
    selected = {}
    while pending:
        name, *qualifiers = pending.pop().split(" ", 2)
        for row in by_name[name]:
            if qualifiers and row["version"] != qualifiers[0]:
                continue
            if len(qualifiers) > 1 and f"({row.get('source')})" != qualifiers[1]:
                continue
            ident = (name, row["version"], row.get("source", ""))
            if ident not in selected:
                selected[ident] = row
                pending.extend(row.get("dependencies", []))
    workspace = manifest["workspace"]
    deps = workspace["dependencies"]
    used = {k: deps[k] for k, _, _ in selected if k in deps}
    return [workspace["package"], workspace["resolver"], used,
            *[selected[k] for k in sorted(selected)]]


def key(spec, banks=BUNDLED):
    def load(name):
        return tomllib.loads((ROOT / name).read_text(encoding="utf-8"))
    inputs = {"recipe": spec,
              "deps": dependencies(spec["package"], load("Cargo.lock"), load("Cargo.toml"))}
    # Hash actual prerequisite bytes. If a recomputed watershed did not
    # change, every consumer downstream can still hit the shared cache.
    for parent in spec.get("requires", []):
        inputs[f"pack/{parent}"] = digest((banks / f"{parent}.pack").read_bytes())
    for pattern in ["rust-toolchain.toml", *spec["inputs"]]:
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
    expected = receipt(spec, key(spec, out) if current else info["inputs"], path.read_bytes())
    if info != expected:
        raise ValueError(f"stale inputs or invalid payload in {out} for {name}")
    return info


def bake(spec, out, cache, rebuild=False):
    name = spec["name"]
    # Rust readers include their prerequisite data from content/current.
    # A scratch output must never pretend it used a different survey.
    if spec.get("requires"):
        all_specs = recipes()
        for parent in spec["requires"]:
            try:
                check(all_specs[parent], BUNDLED)
            except (OSError, ValueError, KeyError) as error:
                raise ValueError(f"{name} needs a current {parent}. Run python3 tools/content.py bake {parent}") from error
            if out.resolve() != BUNDLED.resolve():
                for suffix in (".json", ".pack"):
                    dest = out / (parent + suffix)
                    payload = (BUNDLED / dest.name).read_bytes()
                    if dest.exists() and dest.read_bytes() != payload:
                        raise ValueError(f"{dest} differs from the compiler's inputs. Bake prerequisites in content/current first.")
                    write(dest, payload)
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
            subprocess.run(["cargo", "run", "--release", "--locked", "--quiet", "-p", spec["package"],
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
    if version and not re.fullmatch(r"[a-zA-Z0-9][a-zA-Z0-9._-]{0,62}", version):
        raise ValueError("Choose a short version such as brook-1")
    items = {k: check(v, out) for k, v in specs.items()}
    version = version or digest(encode(items))[:16]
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
    ap.add_argument("action", choices=("list", "key", "check", "test", "bake", "release", "verify-release"))
    ap.add_argument("domain", nargs="?", choices=sorted(specs))
    ap.add_argument("--out", type=Path, default=BUNDLED)
    ap.add_argument("--cache", type=Path, default=CACHE)
    ap.add_argument("--rebuild", action="store_true", help="ignore cache and compare hashes")
    ap.add_argument("--version", help="optional label, defaults to the content digest")
    ap.add_argument("--dest", type=Path, default=ROOT / ".local/releases")
    args = ap.parse_args()
    if args.action == "list":
        # Keep the same deterministic prerequisite order as a full bake.
        print(json.dumps(list(specs)))
        return
    if args.action == "verify-release":
        verify_release(specs, args.out)
        return
    if args.action == "release":
        if args.domain:
            ap.error("release needs all domains")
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
            if args.action == "test":
                subprocess.run(["cargo", "test", "--locked", "-p", spec["package"],
                                "--example", spec["example"]], cwd=ROOT, check=True)
            if args.action == "bake":
                bake(spec, args.out, args.cache, args.rebuild)
        except (OSError, KeyError, ValueError, subprocess.CalledProcessError) as e:
            raise SystemExit(f"{e}\nRestore the release or run python3 tools/content.py bake {name}") from e


if __name__ == "__main__":
    main()
