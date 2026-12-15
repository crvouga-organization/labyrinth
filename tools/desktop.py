"""Build the game archive, sign its exact manifest and stage the matching authority.

This script consumes release binaries and precompiled assets. See docs/deployment.md.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
from contextlib import contextmanager
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / ".local/delivery"
CLOUD = ROOT / "platform/cloudflare"
TARGETS = ("macos-arm64", "linux-x64", "linux-arm64", "windows-x64", "macos-x64")
WORKFLOW = "https://github.com/crvouga-organization/labyrinth/.github/workflows/deploy.yml@refs/heads/main"
ISSUER = "https://token.actions.githubusercontent.com"
MB = 1024 * 1024
PROGRAMS = ("client", "server", "launcher")


def encode(value):
    return json.dumps(value, sort_keys=True, separators=(",", ":")).encode("utf-8")


def measure(path):
    digest = sha256()
    with path.open("rb") as file:
        while data := file.read(MB):
            digest.update(data)
    return {"bytes": path.stat().st_size, "sha256": digest.hexdigest()}


def identity(build, revision):
    if not 0 < build < 2**64 or not re.fullmatch("[0-9a-f]{40}", revision):
        raise ValueError("Expected a positive build number and full commit SHA")
    source = (ROOT / "wire/src/lib.rs").read_text(encoding="utf-8")
    version = re.search(r"^pub const VERSION: u32 = (\d+);", source, re.M)
    if not version or not int(version[1]):
        raise ValueError("Cannot read the wire protocol version")
    # The packs themselves are embedded in the Rust binaries at compilation.
    packs = list((ROOT / "content/current").glob("*.pack"))
    if not packs:
        raise ValueError("No compiled world found")
    packs.extend((ROOT / "domain/packs").rglob("pack.json"))
    inputs = {p.relative_to(ROOT).as_posix(): measure(p)["sha256"] for p in packs}
    return {"format": 1, "id": build, "revision": revision, "protocol": int(version[1]),
            "content": sha256(encode(inputs)).hexdigest()}


def stamp(info, target, program):
    """Bind each Cargo output to the inputs the channel manifest will name."""
    return sha256(encode([info, target, program])).hexdigest()


def build_native(build, revision, target):
    info = identity(build, revision)
    # option_env! records each value as a Cargo input. Keep them local to
    # these builds so ordinary development binaries cannot pass the check.
    env = {**os.environ, **{
        f"LAB_{name.upper()}_BUILD": stamp(info, target, name) for name in PROGRAMS
    }}
    for args in (["-p", "client", "-p", "server", "--features", "client/remote"],
                 ["--manifest-path", "desktop/Cargo.toml"]):
        subprocess.run(["cargo", "build", "--locked", "--release", *args],
                       cwd=ROOT, env=env, check=True)


def copy(source, target, executable=False):
    if source.is_symlink() or not source.is_file() or not source.stat().st_size:
        raise ValueError(f"Missing or invalid runtime file {source}")
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source, target)
    target.chmod(0o755 if executable else 0o644)


def assemble(folder, target, launcher):
    suffix = ".exe" if target == "windows-x64" else ""
    for program in PROGRAMS:
        name = program + suffix
        source = launcher if program == "launcher" else ROOT / "target/release" / name
        copy(source, folder / "bin" / name, True)
    assets = ROOT / "client/assets"
    paths = list(assets.glob("*.wgsl"))
    for meta in assets.glob("packs/**/asset.json"):
        paths.extend((meta, meta.with_name("model.glb")))
    for path in paths:
        if path.resolve() != path:
            raise ValueError(f"Unexpected symlink in runtime asset {path}")
        copy(path, folder / path.relative_to(ROOT))


def archive(folder, destination):
    # No machine paths, input mtimes, directory entries or host permission bits.
    files = {}
    with zipfile.ZipFile(destination, "w") as out:
        for path in sorted(folder.rglob("*")):
            if path.is_dir():
                continue
            name = path.relative_to(folder).as_posix()
            if path.is_symlink() or not re.fullmatch(r"[A-Za-z0-9_./-]+", name):
                raise ValueError(f"Unsafe package entry {name}")
            files[name] = measure(path)
            entry = zipfile.ZipInfo(name)
            entry.create_system = 3
            entry.external_attr = (0o100755 if name.startswith("bin/") or "/" not in name else 0o100644) << 16
            entry.compress_type = zipfile.ZIP_DEFLATED
            with path.open("rb") as src, out.open(entry, "w") as dest:
                shutil.copyfileobj(src, dest, MB)
    if len(files) > 4096 or sum(v["bytes"] for v in files.values()) > 2048 * MB:
        raise ValueError("Expanded package exceeds the launcher budget")
    if destination.stat().st_size > 768 * MB:
        raise ValueError("Compressed package exceeds the launcher budget")
    return {"archive": measure(destination), "files": files}


def check_environment():
    return {k: v for k, v in os.environ.items()
            if not k.startswith(("LAB_", "LABYRINTH_", "APPLE_", "ACTIONS_ID_TOKEN", "GH_TOKEN"))}


def check_build(folder, info, target):
    """Check staged bytes before any Apple signing, room creation or upload."""
    suffix = ".exe" if target == "windows-x64" else ""
    for program in PROGRAMS:
        binary = folder / "bin" / (program + suffix)
        result = subprocess.run([binary, "--check-build", stamp(info, target, program), target],
                                cwd=folder, env=check_environment(), timeout=20)
        if result.returncode:
            raise ValueError(f"Stale or incompatible {program} for {target}. Run desktop.py build again.")


@contextmanager
def room_for_check(folder, binaries):
    """Use an isolated save and the installed launcher's real shutdown path."""
    env = check_environment()
    suffix = ".exe" if os.name == "nt" else ""
    server = binaries / ("server" + suffix)
    client = binaries / ("client" + suffix)
    with tempfile.TemporaryDirectory() as home, ThreadPoolExecutor(max_workers=1) as pool:
        save = Path(home) / "smoke.save"
        # The installed launcher supplies entropy. Our launch and timing
        # checks use the same shutdown pipe but request island 7 exactly.
        server_env = {**env, "LAB_DESKTOP_PIPE": "1", "LAB_DESKTOP_WORLD_ID": "1"}
        with subprocess.Popen(
            [server, "127.0.0.1:0", "7", save], cwd=folder, env=server_env,
            text=True, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
        ) as room:
            try:
                address = pool.submit(room.stdout.readline).result(timeout=30).strip()
                if not re.fullmatch(r"127\.0\.0\.1:[0-9]+", address):
                    raise ValueError("Native authority failed to open its loopback room")
                yield client, address, env
                room.stdin.close()
                if room.wait(timeout=10) or not save.stat().st_size:
                    raise ValueError("Packaged authority failed to save during shutdown")
            finally:
                if room.poll() is None:
                    room.kill()


def smoke(folder, protocol):
    with room_for_check(folder, folder / "bin") as (client, address, env):
        response = subprocess.run([client, "--smoke", address], cwd=folder, env=env,
                                  check=True, text=True, stdout=subprocess.PIPE, timeout=40)
        if f"protocol={protocol}" not in response.stdout.splitlines():
            raise ValueError("Packaged client reported an incompatible protocol")


def package(build, revision, target, launcher):
    info = identity(build, revision)
    stem = f"{build}-{target}"
    OUT.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=OUT) as work:
        stage = Path(work)
        game = stage / "game"
        starter = stage / f"Labyrinth-{target}.zip"
        assemble(game, target, launcher)
        check_build(game, info, target)
        if target.startswith("macos-"):
            import desktop_macos
            desktop_macos.prepare(game, starter)
        else:
            name = "Labyrinth.exe" if target == "windows-x64" else "Labyrinth"
            copy(game / "bin" / ("launcher.exe" if target == "windows-x64" else "launcher"),
                 stage / "starter" / name, True)
            archive(stage / "starter", starter)
        smoke(game, info["protocol"])
        payload = stage / f"game-{stem}.zip"
        info["platforms"] = {target: archive(game, payload)}
        manifest = stage / f"manifest-{stem}.json"
        manifest.write_bytes(encode(info))
        for file in [starter, payload, manifest]:
            file.replace(OUT / file.name)
    print(f"{stem} passed local launch, protocol {info['protocol']}, content {info['content']}")


def verify_blob(file, bundle):
    # https://docs.sigstore.dev/cosign/verifying/verify/
    subprocess.run(["cosign", "verify-blob", "--bundle", bundle, "--certificate-identity", WORKFLOW,
                    "--certificate-oidc-issuer", ISSUER, file], check=True)


def sign(build, target):
    stem = f"{build}-{target}"
    manifest = OUT / f"manifest-{stem}.json"
    starter = OUT / f"Labyrinth-{target}.zip"
    for file in (starter, manifest):
        bundle = file.with_name(file.name + ".sigstore.json")
        subprocess.run(["cosign", "sign-blob", "--yes", "--bundle", bundle, file], check=True)
        verify_blob(file, bundle)
    bundle = OUT / (manifest.name + ".sigstore.json")
    proof = OUT / f"channel-{stem}.json"
    proof.write_bytes(encode({"manifest": manifest.read_bytes().decode("utf-8"),
                              "bundle": json.loads(bundle.read_bytes())}))
    # Check the signed ZIP with the exact starter players will receive.
    with tempfile.TemporaryDirectory(dir=OUT) as work, zipfile.ZipFile(starter) as zip_file:
        name = "Labyrinth.app/Contents/MacOS/launcher" if target.startswith("macos-") else (
            "Labyrinth.exe" if target == "windows-x64" else "Labyrinth")
        launcher = Path(work) / Path(name).name
        launcher.write_bytes(zip_file.read(name))
        launcher.chmod(0o755)
        subprocess.run([launcher, "--verify-channel", proof, OUT / f"game-{stem}.zip"],
                       cwd=work, check=True, timeout=120)


def authenticated(channel):
    proof = json.loads(channel.read_bytes())
    with tempfile.TemporaryDirectory() as work:
        path = Path(work) / "manifest"
        path.write_bytes(proof["manifest"].encode("utf-8"))
        bundle = Path(work) / "bundle.json"
        bundle.write_bytes(encode(proof["bundle"]))
        verify_blob(path, bundle)
    return json.loads(proof["manifest"])


def worker(build, revision):
    """Recheck public artifacts and use exactly the server inside the signed Linux build."""
    expected = identity(build, revision)
    packages = {}
    for target in ("macos-arm64", "linux-x64"):
        data = authenticated(OUT / f"channel-{build}-{target}.json")
        packages[target] = data["platforms"][target]
        if any(data[k] != v for k, v in expected.items()):
            raise ValueError(f"{target} disagrees with this deployment")
    package = packages["linux-x64"]
    archive = OUT / f"game-{build}-linux-x64.zip"
    if measure(archive) != package["archive"]:
        raise ValueError("Downloaded authority archive failed authentication")
    server = CLOUD / "target/release/server"
    server.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(archive) as file, file.open("bin/server") as src, server.open("wb") as dest:
        shutil.copyfileobj(src, dest, MB)
    if measure(server) != package["files"]["bin/server"]:
        raise ValueError("Server checksum mismatch")
    server.chmod(0o755)
    current = CLOUD / "public/desktop/current.json"
    current.parent.mkdir(exist_ok=True)
    current.write_bytes(encode({"id": build}))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    for name in ("build", "package", "sign", "worker"):
        command = commands.add_parser(name)
        command.add_argument("--id", required=True, type=int)
        if name != "worker":
            command.add_argument("--platform", choices=TARGETS, required=True)
        if name != "sign":
            command.add_argument("--revision", default=os.getenv("GITHUB_SHA"))
        if name == "package":
            command.add_argument("--launcher", type=Path)
    bench = commands.add_parser("benchmark", help="Measure an optimized native harbor walk")
    bench.add_argument("--seconds", type=int, default=60)
    mode = bench.add_mutually_exclusive_group()
    mode.add_argument("--onscreen", action="store_true")
    mode.add_argument("--retina", action="store_true", help="Measure a 2560×1440 offscreen render target")
    bench.add_argument("--solo", action="store_true")
    bench.add_argument("--mix", action="store_true",
                       help="Run the offscreen gameplay mixer silently, discarding PCM without a device.")
    bench.add_argument("--depth", choices=["off", "prepass", "cull"],
                       help="Override camera depth for a matched GPU trial, verifying the active mode.")
    bench.add_argument(
        "--full", action="store_true",
        help="Run the 510-second four-player trip and require a confirmed return with the Tideglass.",
    )
    bench.add_argument("--game", type=Path, help="An installed version directory with bin/client")
    bench.add_argument("--require-60", action="store_true", help="Fail below 60 FPS across warm 5 s windows")
    args = parser.parse_args()
    if args.command == "benchmark":
        from desktop_bench import benchmark
        benchmark(args, ROOT, room_for_check)
        return
    if args.command == "sign":
        sign(args.id, args.platform)
        return
    revision = args.revision or subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    if args.command == "worker":
        worker(args.id, revision)
    elif args.command == "build":
        build_native(args.id, revision, args.platform)
    else:
        launcher = "labyrinth-desktop.exe" if args.platform == "windows-x64" else "labyrinth-desktop"
        package(args.id, revision, args.platform, args.launcher or ROOT / "desktop/target/release" / launcher)


if __name__ == "__main__":
    main()
