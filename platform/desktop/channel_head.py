"""Read the signed desktop sequence for a browser candidate. Never select an installer."""

import argparse
import base64
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parent))
from artifacts import MAX_PROOF, document, read, require
from retention import PLATFORMS, REPOSITORY, digest, fields, positive


PUBLIC = Path(__file__).resolve().parents[1] / "cloudflare/public"
POINTER = "https://labyrinth.chrisvouga.dev/desktop/current.json"
SIGNER = f"https://github.com/{REPOSITORY}/.github/workflows/deploy.yml@refs/heads/main"
ISSUER = "https://token.actions.githubusercontent.com"
# Official Sigstore Cosign v3.1.6 Linux amd64 binary. See docs/deployment.md.
COSIGN = "318a99ade4156a0c4113aa983b46c0a0830fa7896a096c63121ee47b610a94c6"


def fetch_pointer():
    # Never follow a redirect or use a local curl configuration for the pointer.
    data = subprocess.check_output(
        ["curl", "-q", "-fsS", "--max-time", "20", "--max-filesize", "1024",
         "--header", "Cache-Control: no-cache", "--write-out", "%{http_code}", POINTER],
        timeout=25, stdin=subprocess.DEVNULL)
    require(data.endswith(b"200") and len(data) <= 1027, "Desktop pointer unavailable")
    return data[:-3]


def pointer_id(raw):
    require(0 < len(raw) <= 1024, "Invalid pointer size")
    value = document(raw)
    fields(value, "id")
    require(positive(value["id"]), "Missing live desktop release")
    return value["id"]


def current():
    return pointer_id(fetch_pointer())


def authenticate(binary, manifest, bundle, revision, work):
    message = work / "manifest"
    proof = work / "bundle"
    message.write_bytes(manifest)
    proof.write_bytes(json.dumps(bundle, separators=(",", ":"), allow_nan=False).encode("utf-8"))
    subprocess.run([binary, "verify-blob", message, "--bundle", proof,
                    "--certificate-identity", SIGNER, "--certificate-oidc-issuer", ISSUER,
                    "--certificate-github-workflow-sha", revision],
                   env={"PATH": os.defpath, "HOME": str(work), "GOMAXPROCS": "2"},
                   cwd=work, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                   check=True, timeout=75)


def observe(proofs, binary, floor, *, browser_output=None):
    """Require all published platforms to agree without fetching any game archive."""
    pointer = fetch_pointer()
    build = pointer_id(pointer)
    require(not floor or (re.fullmatch(r"0|[1-9][0-9]{0,18}", floor) and int(floor) <= build),
            "Live channel below the configured floor or invalid floor")
    expected = {f"channel-{build}-{platform}.json": platform for platform in PLATFORMS}
    require({file.name for file in proofs.iterdir()} == expected.keys(), "Incomplete desktop channel")
    with binary.open("rb") as stream:
        require(hashlib.file_digest(stream, "sha256").hexdigest() == COSIGN, "Different Cosign binary")
    identity = None
    with tempfile.TemporaryDirectory() as scratch:
        for name, platform in expected.items():
            signed = document(read(proofs / name, MAX_PROOF))
            require(isinstance(signed.get("manifest"), str) and isinstance(signed.get("bundle"), dict),
                    "Missing signed desktop manifest")
            # The exact bytes, including optional whitespace, are the signed message.
            raw = signed["manifest"].encode("utf-8")
            data = document(raw)
            platforms = data.get("platforms")
            require(positive(data.get("id")) and data["id"] == build and
                    digest(data.get("revision"), 40) and digest(data.get("content")) and
                    positive(data.get("protocol"), 65535) and positive(data.get("format")) and
                    isinstance(platforms, dict) and list(platforms) == [platform] and
                    isinstance(platforms[platform], dict) and platforms[platform],
                    f"Unexpected signed identity for {platform}")
            summary = (data["revision"], data["content"], data["protocol"], data["format"])
            require(identity is None or summary == identity, "Desktop manifests disagree")
            authenticate(binary, raw, signed["bundle"], data["revision"], Path(scratch))
            identity = summary
    require(fetch_pointer() == pointer, "Desktop channel moved during verification")
    if browser_output is not None:
        with browser_output.open("a", encoding="ascii") as output:
            print("pointer=" + base64.b64encode(pointer).decode("ascii"), file=output)
            print("pointer_sha256=" + hashlib.sha256(pointer).hexdigest(), file=output)
    return build


def browser(previous, expected, stage=None):
    """Rehearse the existing desktop channel alongside a newer candidate, entirely offline."""
    directory = PUBLIC / "desktop"
    path = directory / "current.json"

    def check(raw):
        require(digest(expected) and hashlib.sha256(raw).hexdigest() == expected and
                str(pointer_id(raw)) == previous, "Desktop pointer differs from preflight")

    if stage is not None:
        require(0 < len(stage) <= 1368, "Invalid pointer encoding")
        raw = base64.b64decode(stage, validate=True)
        check(raw)
        require(PUBLIC.resolve(strict=True) == PUBLIC, "Expected the staged lobby")
        directory.mkdir()
        with path.open("xb") as output:
            output.write(raw)
    check(read(path, 1024))
    require(list(directory.iterdir()) == [path], "Unexpected desktop assets")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("pointer", help="print the untrusted ID for selecting manifest files")
    verify = commands.add_parser("verify", help="print the ID only after checking all five signed manifests")
    verify.add_argument("proofs", type=Path)
    verify.add_argument("cosign", type=Path)
    verify.add_argument("--browser-output", type=Path, help="append verified pointer outputs for the rehearsal")
    candidate = commands.add_parser("browser", help="check the staged desktop pointer against preflight")
    candidate.add_argument("previous")
    candidate.add_argument("sha256")
    candidate.add_argument("--stage", metavar="BASE64", help="install the verified bytes in the fresh lobby first")
    args = parser.parse_args()
    try:
        if args.command == "pointer":
            print(current())
        elif args.command == "browser":
            browser(args.previous, args.sha256, args.stage)
        else:
            print(observe(args.proofs.absolute(), args.cosign.absolute(),
                          os.getenv("LABYRINTH_PREVIOUS_RELEASE_ID", ""), browser_output=args.browser_output))
    except (ValueError, OSError, RecursionError, subprocess.SubprocessError) as error:
        raise SystemExit(f"Channel observation stopped. {error}") from None
