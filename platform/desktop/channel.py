"""Prepare signing inputs or verify a finished native desktop channel on a protected builder."""

import argparse
from base64 import b64encode
from hashlib import sha256
import json
import os
from pathlib import Path
import plistlib
import subprocess
import sys
import tempfile
from xml.parsers.expat import ExpatError

# Also support the isolated interpreter (-I) on the protected builder.
sys.path.insert(0, str(Path(__file__).resolve().parent))
import artifacts
from artifacts import document, read, require
import bundle
from release import Release, policy


def signature(path, digest):
    """Reject missing, swapped or incomplete evidence before invoking Bootstrap."""
    raw = read(path, artifacts.MAX_PROOF)
    proof = document(raw)
    require(set(proof) == {"mediaType", "messageSignature", "verificationMaterial"} and
            proof["mediaType"] == "application/vnd.dev.sigstore.bundle.v0.3+json",
            "Expected a Sigstore v0.3 blob bundle")
    message = proof["messageSignature"]
    expected = {"algorithm": "SHA2_256", "digest": b64encode(bytes.fromhex(digest)).decode("ascii")}
    require(message["messageDigest"] == expected, "Signed blob digest mismatch")
    material = proof["verificationMaterial"]
    logs = material["tlogEntries"]
    require(isinstance(logs, list) and logs, "Missing transparency log")

    def present(value):
        require(isinstance(value, str) and value.strip(), "Incomplete Sigstore proof")

    present(message["signature"])
    present(material["certificate"]["rawBytes"])
    for entry in logs:
        inclusion = entry["inclusionProof"]
        present(inclusion["rootHash"])
        present(inclusion["checkpoint"]["envelope"])
    return raw


def envelope(manifest, archive_digest, manifest_bundle, archive_bundle):
    # Quote the original UTF-8 text exactly once. Do not parse and serialize
    # the signed document or normalize either Cosign object's bytes.
    proof = (b'{"manifest":' + json.dumps(manifest.decode("utf-8")).encode("ascii") +
             b',"bundle":' + signature(manifest_bundle, sha256(manifest).hexdigest()) +
             b',"archiveBundle":' + signature(archive_bundle, archive_digest) + b'}')
    require(len(proof) <= artifacts.MAX_PROOF, "Channel proof exceeds the bootstrap limit")
    return proof


def verify(supervisor, proof, archive, identity, work):
    # Bootstrap owns signer, issuer, revision, transparency and full ZIP
    # verification. Its only successful stdout is the authenticated Build.
    scratch = work / "scratch"
    scratch.mkdir(mode=0o700)
    result = subprocess.run([supervisor, "--verify-channel", proof, archive], cwd=scratch,
                            env={"LC_ALL": "C", "HOME": str(scratch), "TMPDIR": str(scratch),
                                 "DOTNET_BUNDLE_EXTRACT_BASE_DIR": str(scratch / "extract")},
                            stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                            stderr=subprocess.DEVNULL, timeout=180)
    require(result.returncode == 0 and 0 < len(result.stdout) <= 1024, "Channel verification failed")
    actual = document(result.stdout)
    require(actual == identity and all(type(actual[k]) is type(v) for k, v in identity.items()),
            "Bootstrap verified a different build")


def destination(args):
    output = args.output
    parent = output.parent
    require(parent.resolve(strict=True) == parent and parent.is_dir() and
            not any(os.path.lexists(p / ".git") for p in output.parents),
            "Expected a canonical staging parent outside a checkout")
    info = parent.stat()
    require(info.st_uid == os.getuid() and not info.st_mode & 0o077 and not os.path.lexists(output),
            "Use a fresh output under a private staging directory")
    for source in (args.product.parent, args.parts, args.signed_app):
        require(source is None or not output.is_relative_to(source), "Separate output from all inputs")
    return parent


def produce(args):
    release = Release.load(args)
    parent = destination(args)
    with tempfile.TemporaryDirectory(prefix=".desktop-", dir=parent) as tmp:
        work = Path(tmp)
        root, checked = release.stage(args, work)
        identity = release.job["identity"]
        platform = release.companion["platform"]
        stem = f"{identity['id']}-{platform}"
        assets = work / "assets"
        assets.mkdir(mode=0o700)
        archive = assets / f"game-{stem}.zip"
        manifest = artifacts.archive(root, archive, identity, platform, release.companion["minimumOs"],
                                     expected=checked)
        package = document(manifest)["platforms"][platform]
        digest = package["archive"]["sha256"]
        summary = {"identity": identity, "platform": platform, "archive": package["archive"],
                   "manifestSha256": sha256(manifest).hexdigest(), "verified": False}
        if args.command == "prepare":
            record, body = assets / "manifest.json", manifest
            record.write_bytes(body)
        else:
            require(args.command == "finalize", "Unknown channel operation")
            record = assets / f"channel-{stem}.json"
            body = envelope(manifest, digest, args.manifest_bundle, args.archive_bundle)
            record.write_bytes(body)
            verify(release.supervisor(root, checked, work), record, archive, identity, work)
            summary.update(verified=True, proofSha256=sha256(body).hexdigest())

        require(bundle.Checkout.inspect(bundle.ROOT) == release.checkout, "Checkout changed during packaging")
        require(destination(args) == parent, "Output changed during packaging")
        require(set(assets.iterdir()) == {record, archive} and
                artifacts.regular(archive, artifacts.MAX_ARCHIVE).st_size == package["archive"]["bytes"] and
                read(record, artifacts.MAX_PROOF) == body and bundle.file_digest(archive) == digest,
                "Channel output changed")
        assets.rename(args.output)
        return summary


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    commands = parser.add_subparsers(dest="command", required=True)
    for name, help_text in (("prepare", "write manifest.json and ZIP for separate signatures"),
                            ("finalize", "verify both signatures and write the channel proof and ZIP")):
        command = commands.add_parser(name, help=help_text, allow_abbrev=False)
        for option in ("product", "receipt", "parts", "parts-receipt", "output"):
            command.add_argument("--" + option, type=Path, required=True)
        command.add_argument("--signed-app", type=Path, help="stapled Labyrinth.app on an approved Mac target only")
        if name == "finalize":
            command.add_argument("--manifest-bundle", type=Path, required=True)
            command.add_argument("--archive-bundle", type=Path, required=True)
    args = parser.parse_args(argv)
    try:
        result = produce(args)
    except policy.Blocked as failure:
        parser.exit(1, f"Desktop channel blocked. {failure}\n")
    except (OSError, ValueError, TypeError, KeyError, RuntimeError, plistlib.InvalidFileException,
            ExpatError, subprocess.SubprocessError):
        parser.exit(1, "Desktop channel failed. Check protected job inputs, target, signatures and verifier.\n")
    print(json.dumps(result, sort_keys=True))


if __name__ == "__main__":
    os.environ["PATH"] = "/usr/bin:/bin"
    main()
