"""Compare an additive Web release with two authenticated, offline deployment records."""

import argparse
from hashlib import sha256
import json
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import time

sys.path.insert(0, str(Path(__file__).resolve().parent))
import server_image
import web_player as web
from server_image import canonical, digest, require, unique


def fingerprint(value):
    return sha256(canonical(value)).hexdigest()


def pinned(path, expected):
    path = web.local(path.absolute())
    require(digest(expected) and path.is_file() and 0 < path.stat().st_size <= 1 << 20, "Missing release evidence")
    data = path.read_bytes()
    require(sha256(data).hexdigest() == expected, "Evidence differs from its independent digest")
    value = json.loads(data, object_pairs_hook=unique)
    require(isinstance(value, dict), "Invalid release evidence")
    return value


def sources(browser):
    # Compare the deployed room sources byte for byte. Only these asset adapter
    # lines may differ in the existing request handler: the player import, the
    # optional binding, the allowlisted static /play return, and the compressed build return.
    files = {name: web.file_digest(web.local(web.HERE / name)) for name in ("chart.ts", "rooms.ts", "package-lock.json")}
    handler = web.local(web.HERE / "worker.ts").read_bytes()
    if browser:
        files["web.ts"] = web.file_digest(web.local(web.HERE / "web.ts"))
    else:
        for line in (b'import { player } from "./web.js";\n', b'  ASSETS?: Fetcher;\n',
                     b'    if (play && !path.endsWith(".gz")) return browserAsset(request, path, env.ASSETS);\n',
                     b'    if (play) return player(request, url.pathname, env.ASSETS);\n'):
            require(handler.count(line) == 1, "Review the Worker asset adapter")
            handler = handler.replace(line, b"")
    files["worker.ts"] = sha256(handler).hexdigest()
    return files


def service(image, browser):
    # Project the existing, independently observed image. A Dockerfile here
    # would select a new image. Never emit a Wrangler file or fetch a binding.
    require(re.fullmatch(r"registry\.cloudflare\.com/[a-f0-9]{32}/[a-z0-9_-]+(?:/[a-z0-9_-]+)*@sha256:[a-f0-9]{64}",
                         image), "Missing digest-pinned authority image")
    config = web.read_json(web.HERE / "wrangler.example.json")
    app, = config["containers"]
    require(config["name"] == "labyrinth" and config["main"] == "worker.ts" and
            app["name"] == "labyrinth-rooms-room" and app["class_name"] == "Room" and
            app["scheduling_policy"] == "durable_object" and app["images"] == {"server": {"dockerfile": "./Dockerfile"}} and
            config["assets"] == {"directory": "./public", "binding": "ASSETS", "not_found_handling": "none"},
            "Unexpected Worker configuration")
    app["images"] = {"server": {"image": image}}
    if not browser:
        del config["assets"]["binding"]
    return fingerprint(config)


def inventory(public):
    return {path.relative_to(public).as_posix(): web.file_digest(web.local(path))
            for path in sorted(public.rglob("*")) if path.is_file()}


def compare(source, server, browser, installed, fresh, public, now):
    require(not source.dirty, "Review a clean checkout")
    server_image.check_receipt(server, source)
    web.check_receipt(source, browser, False)
    identity = browser["identity"]
    require(server["release"] is True and canonical(server["identity"]) == canonical(identity) and
            canonical(server["contentInputs"]) == canonical(browser["contentInputs"]),
            "Browser and authority release differ")
    fields = {"format", "observedAt", "version", "trafficPercent", "host", "identity", "serverPackageSha256",
              "image", "bindings", "serviceSha256", "sources", "assets", "downloads"}
    require(installed.keys() == fresh.keys() == fields and
            type(installed["format"]) is int and installed["format"] == 1 and
            type(installed["observedAt"]) is int and type(fresh["observedAt"]) is int and
            now - 300 <= installed["observedAt"] < fresh["observedAt"] <= now and
            canonical({**installed, "observedAt": fresh["observedAt"]}) == canonical(fresh),
            "Incomplete, stale or changed deployment observations")
    require(installed["host"] == "labyrinth.chrisvouga.dev" and
            re.fullmatch(r"[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}", installed["version"]) and
            type(installed["trafficPercent"]) is int and installed["trafficPercent"] == 100 and
            canonical(installed["identity"]) == canonical(identity) and digest(server["packageSha256"]) and
            installed["serverPackageSha256"] == server["packageSha256"], "Not the active room authority")
    bindings = installed["bindings"]
    require(bindings.keys() == {"ROOMS", "TROPHIES", "LABYRINTH_ROOM"} and all(map(digest, bindings.values())),
            "Missing independent binding identities")
    image = installed["image"]
    require(installed["sources"] == sources(False) and installed["serviceSha256"] == service(image, False),
            "Room sources, image or configuration would change")
    previous = installed["assets"]
    require(previous.keys() == set(web.FILES) | {"desktop/current.json"} and all(map(digest, previous.values())),
            "Unrecognized or incomplete public asset inventory")
    pointer = pinned(public / "desktop/current.json", previous["desktop/current.json"])
    require(canonical(pointer) == canonical({"id": identity["id"]}), "Desktop channel and room build differ")
    # Reassemble from authenticated inputs outside the public directory. The
    # validator checks the loader, all chunks and every streaming payload.
    with tempfile.TemporaryDirectory() as tmp:
        expected = Path(tmp) / "public"
        web.stage(source.root / "Builds/Web", browser, expected, False)
        web.verify_public(public, expected)
        expected_files = inventory(expected)
    expected_files["desktop/current.json"] = previous["desktop/current.json"]
    files = inventory(public)
    # Only the Play link and /play headers extend the lobby. Compare their
    # original inputs and keep every other existing file byte-identical.
    lobby = {name: expected_files[name] for name in previous}
    for name in ("index.html", "_headers"):
        lobby[name] = web.file_digest(web.local(web.WEB / name))
    require(files == expected_files and lobby == previous, "Existing public assets changed")
    downloads = sorted(re.findall(r'href="([^"]+\.zip)"', (public / "index.html").read_text()))
    expected = sorted("https://github.com/crvouga-organization/labyrinth/releases/download/desktop/Labyrinth-" +
                      platform + ".zip" for platform in ("macos-arm64", "macos-x64", "linux-x64", "linux-arm64", "windows-x64"))
    require(downloads == installed["downloads"] == expected, "Existing download links would change")
    return {"scope": "offline-comparison", "build": identity["id"], "version": installed["version"],
            "inputsSha256": fingerprint([installed, fresh, server, browser]),
            "sourcesSha256": fingerprint(sources(True)), "serviceSha256": service(image, True),
            "bindingsSha256": fingerprint(bindings), "assetCount": len(files), "assetsSha256": fingerprint(files)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for record in ("installed", "rechecked"):
        parser.add_argument(record, type=Path)
    for key in ("installed", "rechecked", "server", "web"):
        parser.add_argument("--" + key + "-sha256", required=True)
    args = parser.parse_args()
    source = web.Checkout.inspect(web.ROOT)
    inputs = ((args.installed, args.installed_sha256), (args.rechecked, args.rechecked_sha256),
              (web.receipt_path(source.root, "server"), args.server_sha256),
              (web.receipt_path(source.root, "web"), args.web_sha256))
    before, after, server, browser = [pinned(*item) for item in inputs]
    report = compare(source, server, browser, before, after, web.PUBLIC, int(time.time()))
    for item in inputs:
        pinned(*item)
    require(web.Checkout.inspect(web.ROOT) == source and fingerprint(inventory(web.PUBLIC)) == report["assetsSha256"],
            "Inputs changed during comparison")
    print(json.dumps(report, sort_keys=True))


if __name__ == "__main__":
    try:
        main()
    except (OSError, KeyError, TypeError, AttributeError, ValueError, EOFError, subprocess.CalledProcessError):
        raise SystemExit("Web comparison failed. Review the authenticated evidence, build and staged assets.") from None
