"""Verify one Unity Web player and stage the static assets for the room Worker."""

import argparse
import base64
from hashlib import sha256
import json
from pathlib import Path
import re
import shutil
import struct
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(ROOT / "tools"))
from lobby import FILES, PUBLIC, WEB
from player.build import WEB_CHUNK as CHUNK, WEB_PARTS as MAX_PARTS, check_web_resource
from player.build import Checkout, catalogue_files, check_builder, check_report, content_digest, local, read_json, receipt_path, require
from player.package import file_digest, package_digest

CONTRACT = json.loads((HERE / "room-contract.json").read_bytes())
VALIDATION = HERE / "target/web-validation/public"
PORTS = ("8787", "8788", "8789", "8790", "8791")
MARKER = "<!-- browser departure -->"
BUTTON = '<a id="play" href="/play/" class="button secondary">Play in browser</a>'


def check_receipt(source, job, validation):
    identity, report, inputs = job["identity"], job["build"], job["contentInputs"]
    require(job["job"] == "web" and job["release"] is (not validation) and
            source.revision == job["revision"] == identity["revision"] and source.packages == job["packagesSha256"],
            "Expected this revision's Web player and package lock")
    if validation:
        check_report(source, "web", job, local_web=True)
        require(all(type(identity[k]) is int and identity[k] == v for k, v in CONTRACT.items()) and
                re.fullmatch("[a-f0-9]{64}", job["packageSha256"]), "Incompatible Web validation build")
        return
    check_builder(source, job)
    require(type(identity["id"]) is int and 0 < identity["id"] < 2**63 and
            identity["content"] == content_digest(inputs, source.trees) and
            set(identity) == {"id", "revision", "content", *CONTRACT} and
            all(type(identity[k]) is int and identity[k] == v for k, v in CONTRACT.items()),
            "Incorrect Web build identity")
    expected = dict(CONTRACT, output="Builds/Web", platform="WebGL", subtarget="Player", backend="IL2CPP",
                    editor=source.editor, release=True, hz=30)
    require(all(type(report[k]) is type(v) and report[k] == v for k, v in expected.items()) and
            type(report["size"]) is int and report["size"] > 0 and re.fullmatch("[a-fA-F0-9]{32}", report["unityBuildId"])
            and re.fullmatch("[a-f0-9]{64}", job["packageSha256"]), "Unexpected Unity Web build report")
    assemblies = set(report["assemblies"])
    require({"Labyrinth.Player", "Labyrinth.Session", "Labyrinth.Simulation"} <= assemblies and
            not {"Labyrinth.Editor", "Labyrinth.Tests", "Labyrinth.PlayTests"} & assemblies,
            "Unexpected Web player assemblies")


def streaming(web, inputs):
    root = local(web / "StreamingAssets")
    islands, ingredients = local(root / "Labyrinth"), local(root / "Ingredients")
    index = local(islands / "islands.index")
    art = local(ingredients / "ingredients.index")
    require(set(root.iterdir()) == {islands, ingredients} and index.stat().st_size <= 2 << 20 and
            art.stat().st_size <= 8192 and file_digest(index) == inputs["islands.index"] and
            file_digest(art) == inputs["reusable"], "Different streaming asset indexes")
    verified = {index: inputs["islands.index"], art: inputs["reusable"]}
    # A packaged collection, if present, must be complete. Guests receive their
    # actual page from the authority, so the public tree only needs its index.
    if set(islands.iterdir()) != {index}:
        verified.update(catalogue_files(islands, inputs["islands.index"]))
    data = art.read_bytes()
    require(data[:9] == b"LABART01\x0b", "Expected eleven ingredient families")
    offset = 9
    previous = b""
    for _ in range(11):
        require(offset < len(data), "Short ingredient record")
        length = data[offset]
        name = data[offset + 1:offset + 1 + length]
        offset += 1 + length + 32
        require(re.fullmatch(rb"[a-z0-9-]{1,48}", name) and name > previous and offset + 36 <= len(data),
                "Invalid ingredient entry")
        previous = name
        digest, size = struct.unpack_from("<32si", data, offset)
        offset += 36
        path = local(ingredients / (digest.hex() + ".ingredient"))
        require(path not in verified and 0 < size <= 16 << 20 and path.stat().st_size == size,
                "Missing or duplicate ingredient")
        verified[path] = digest.hex()
    require(offset == len(data) and set(ingredients.iterdir()) == {p for p in verified if p.parent == ingredients},
            "Unexpected ingredient content")
    return verified


def split(source, destination, parts):
    size = source.stat().st_size
    require(0 < size <= MAX_PARTS * CHUNK, "Web resource outside the static chunk budget")
    chunks = []
    digest = sha256()
    with source.open("rb") as reader:
        while block := reader.read(CHUNK):
            digest.update(block)
            name = sha256(block).hexdigest()
            chunks.append(name)
            part = parts / (name + ".bin")
            if not part.exists():
                part.write_bytes(block)
            require(file_digest(part) == name, "Damaged staged Web resource")
    manifest = destination.with_name(destination.name + ".parts.json")
    manifest.write_text(json.dumps(dict(length=size, chunks=chunks), separators=(",", ":")) + "\n")
    return digest.hexdigest()


def stage(web, job, output, validation, *, port=None):
    require(port is None or validation and port in PORTS, "Unexpected validation port")
    local(web)
    require(not any(p.is_symlink() for p in web.rglob("*")), "Linked Web package")
    build = local(web / "Build")
    loaders = list(build.glob("*.loader.js"))
    require(len(loaders) == 1, "Expected one Unity Web loader")
    loader = loaders[0]
    name = loader.name.removesuffix(".loader.js")
    require(re.fullmatch("[A-Za-z0-9_-]{1,64}", name) and 0 < loader.stat().st_size <= CHUNK,
            "Invalid Unity loader")
    files = [build / (name + ext) for ext in (".data.gz", ".framework.js.gz", ".wasm.gz")]
    require(set(build.iterdir()) == {loader, *files}, "Unexpected Unity Web build files")
    for item in files:
        check_web_resource(item)
    verified = streaming(web, job["contentInputs"])
    play = output / "play"
    version = job["packageSha256"]
    bundle = play / version
    (bundle / "Build").mkdir(parents=True)
    parts = play / "parts"
    parts.mkdir()
    for item in files:
        verified[item] = split(item, bundle / "Build" / item.name, parts)
    require(verified[files[-1]] == job["executableSha256"], "Incorrect WebAssembly digest")
    for item, digest in verified.items():
        if not item.is_relative_to(web / "StreamingAssets") or item.suffix == ".island":
            continue
        target = bundle / item.relative_to(web)
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(item, target)
        require(file_digest(target) == digest, "Damaged streaming asset")
    target = bundle / "Build" / loader.name
    shutil.copyfile(loader, target)
    verified[loader] = file_digest(target)
    require(package_digest(web, expected_files=verified) == version, "Web package digest mismatch")
    integrity = "sha256-" + base64.b64encode(bytes.fromhex(verified[loader])).decode("ascii")
    for filename in FILES:
        shutil.copyfile(local(WEB / filename), output / filename)
    for filename in ("play.js", "play.css"):
        shutil.copyfile(local(WEB / "play" / filename), play / filename)
    shell = local(WEB / "play/index.html").read_text()
    if not validation:
        anchor = 'href="/" id="rooms"'
        require(shell.count(anchor) == 1, "Missing browser lobby link")
        shell = shell.replace(anchor, 'href="/play/rooms/" id="rooms"')
    (play / "index.html").write_text(shell.format(package=version, build=name, integrity=integrity, extension=".gz"))
    lobby = output / "index.html"
    text = lobby.read_text()
    require(text.count(MARKER) == 1, "Missing browser departure link")
    lobby.write_text(text.replace(MARKER, BUTTON))
    # Serve the browser lobby and its relative imports from the same Worker.
    # Keep the private loopback lobby available at its original root as well.
    rooms = play / "rooms"
    rooms.mkdir()
    for filename in FILES:
        if filename != "_headers":
            shutil.copyfile(output / filename, rooms / filename)
    port = port or PORTS[0]
    sockets = f"ws://127.0.0.1:{port} ws://localhost:{port}" if validation else "wss://labyrinth.chrisvouga.dev"
    with (output / "_headers").open("a") as headers:
        headers.write(local(WEB / "play/headers").read_text().format(sockets=sockets))


def verify_public(public, expected=None):
    entries = {item.name for item in local(public).iterdir()}
    if "desktop" in entries:
        channel = local(public / "desktop")
        require(list(channel.iterdir()) == [channel / "current.json"] and local(channel / "current.json").is_file(),
                "Unexpected desktop files")
        entries.remove("desktop")
    if expected is None:
        require(entries == set(FILES) and
                all(file_digest(local(public / name)) == file_digest(local(WEB / name)) for name in FILES),
                "Unverified lobby assets")
        return
    require(entries == {p.name for p in expected.iterdir()} and
            all(file_digest(local(public / name)) == file_digest(expected / name) for name in FILES) and
            package_digest(local(public / "play")) == package_digest(expected / "play"),
            "Web staging differs from the verified build")


def publish(fresh, destination, *, keep_desktop=True):
    local(destination)
    previous = fresh.parent / "previous"
    if destination.exists():
        channel = destination / "desktop/current.json"
        if keep_desktop and (destination / "desktop").exists():
            require(list(local(destination / "desktop").iterdir()) == [channel] and local(channel).is_file(),
                    "Unexpected desktop channel")
            (fresh / "desktop").mkdir()
            shutil.copyfile(channel, fresh / "desktop/current.json")
        destination.rename(previous)
    try:
        fresh.rename(destination)
    except OSError:
        if previous.exists():
            previous.rename(destination)
        raise


def prepare(validation=False, verify=False, *, port=None, isolate=False):
    require(not isolate or not (validation or verify), "Isolation requires a staged release")
    require(port is None or validation and not verify and port in PORTS, "Unexpected validation port")
    if verify and not (PUBLIC / "play").exists():
        verify_public(PUBLIC)
        return None
    source = Checkout.inspect(ROOT)
    receipt = receipt_path(ROOT, "web")
    job = read_json(receipt)
    check_receipt(source, job, validation)
    output = VALIDATION if validation else PUBLIC
    if port and port != PORTS[0]:
        output = HERE / f"target/web-validation-{port}/public"
    local(output.parent).mkdir(parents=True, exist_ok=True, mode=0o700)
    scratch = local(HERE / "target")
    scratch.mkdir(exist_ok=True, mode=0o700)
    with tempfile.TemporaryDirectory(dir=scratch) as work:
        fresh = Path(work) / "public"
        stage(ROOT / "Builds/Web", job, fresh, validation, port=port)
        require(read_json(receipt) == job and Checkout.inspect(ROOT) == source, "Web inputs changed during staging")
        if isolate:
            # Compare every public byte to the authenticated release first.
            # Move only the freshly verified subtree, never a live channel or
            # an unverified copy of the directory we just inspected.
            verify_public(output, fresh)
            browser = Path(work) / "browser"
            browser.mkdir()
            for filename in ("play", "_headers"):
                (fresh / filename).rename(browser / filename)
            output = scratch / "browser-public"
            publish(browser, output, keep_desktop=False)
        elif verify:
            verify_public(output, fresh)
        else:
            publish(fresh, output)
    return {"identity": job["identity"], "packageSha256": job["packageSha256"],
            "public": output.relative_to(HERE).as_posix()}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--validation", action="store_true")
    mode.add_argument("--verify-public", action="store_true")
    mode.add_argument("--isolate", action="store_true", help="verify a staged release and export only /play/ and its headers")
    parser.add_argument("--port", choices=PORTS, help="private validation listener only")
    args = parser.parse_args()
    if args.port and not args.validation:
        parser.error("--port requires --validation")
    try:
        print(json.dumps(prepare(args.validation, args.verify_public, port=args.port, isolate=args.isolate)))
    except (KeyError, TypeError, OSError, ValueError, EOFError, subprocess.CalledProcessError) as error:
        raise SystemExit(f"Web player staging failed: {error}")
