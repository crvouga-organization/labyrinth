"""Bundle Finder/URL support. Prefer notarized Developer ID whenever configured."""
from base64 import b64decode
from contextlib import contextmanager
import json
import os
from pathlib import Path
import re
import secrets
import shutil
import subprocess
import tempfile

from github_env import APPLE

TEMPLATES = Path(__file__).resolve().parents[1] / "desktop/macos"


def private_command(*args, data=b""):
    # Never include Apple parameters, private key material or tool output in errors.
    try:
        result = subprocess.run(args, capture_output=True, input=data, timeout=1800)
    except (OSError, subprocess.TimeoutExpired):
        raise RuntimeError(f"Cannot run {args[0]} for Apple signing") from None
    if result.returncode:
        raise RuntimeError(f"Apple signing failed at {args[0]} {args[1]}. Check the signing identity and permissions.")
    return result.stdout


@contextmanager
def signing_flags(credentials, work):
    if not credentials:
        print("::warning::No Apple Developer ID configured. Ad-hoc signature only. Gatekeeper may block this app.")
        yield ["--sign", "-"]
        return
    # Keep the original PKCS#12 password on stdin and the ephemeral keychain
    # under a private runner directory. Only codesign needs access to its key.
    keychain = work / "signing.keychain-db"
    password = secrets.token_hex(32)
    p12 = work / "certificate.p12"
    pem = work / "signing.pem"
    p12.write_bytes(b64decode(credentials["APPLE_CERTIFICATE_BASE64"]))
    key = credentials["APPLE_CERTIFICATE_PASSWORD"].encode() + b"\n"
    command = ["openssl", "pkcs12", "-in", p12, "-nodes", "-passin", "stdin", "-out", pem]
    try:
        private_command(*command, data=key)
    except RuntimeError:
        private_command(*command, "-legacy", data=key)
    private_command("security", "create-keychain", "-p", password, keychain)
    try:
        private_command("security", "unlock-keychain", "-p", password, keychain)
        private_command("security", "import", pem, "-f", "pemseq", "-k", keychain, "-T", "/usr/bin/codesign")
        private_command("security", "set-key-partition-list", "-S", "apple-tool:,apple:", "-k", password, keychain)
        identities = private_command("security", "find-identity", "-v", "-p", "codesigning", keychain)
        found = re.findall(rb'([A-Fa-f0-9]{40}) "Developer ID Application:', identities)
        if len(found) != 1:
            raise RuntimeError("Expected one Developer ID Application certificate")
        yield ["--keychain", keychain, "--timestamp", "--sign", found[0].decode()]
    finally:
        private_command("security", "delete-keychain", keychain)


def notarize(app, game, credentials, work):
    # Submit the exact Mach-O files that will ship. Only bundles can be stapled.
    # https://developer.apple.com/documentation/security/customizing-the-notarization-workflow
    package = work / "submission"
    shutil.copytree(app, package / app.name)
    shutil.copytree(game / "bin", package / "bin")
    submission = work / "submission.zip"
    subprocess.run(["ditto", "-c", "-k", package, submission], check=True)
    key = work / "AuthKey.p8"
    key.write_bytes(b64decode(credentials["APPLE_NOTARY_KEY_BASE64"]))
    result = private_command("xcrun", "notarytool", "submit", submission,
                             "--key", key, "--key-id", credentials["APPLE_NOTARY_KEY_ID"],
                             "--issuer", credentials["APPLE_NOTARY_ISSUER_ID"],
                             "--wait", "--timeout", "25m", "--output-format", "json")
    if json.loads(result).get("status") != "Accepted":
        raise RuntimeError("Apple did not accept the submitted app and game executables")
    subprocess.run(["xcrun", "stapler", "staple", app], check=True)
    subprocess.run(["xcrun", "stapler", "validate", app], check=True)


def prepare(game, starter):
    credentials = {k: os.environ.pop(k) for k in APPLE if os.environ.get(k)}
    if credentials and len(credentials) != len(APPLE):
        raise RuntimeError("Incomplete Apple signing credentials. Run python3 tools/infra.py plan.")
    app = game.parent / "Labyrinth.app"
    macos = app / "Contents/MacOS"
    macos.mkdir(parents=True)
    shutil.copyfile(TEMPLATES / "Info.plist", app / "Contents/Info.plist")
    subprocess.run(["plutil", "-lint", app / "Contents/Info.plist"], check=True)
    subprocess.run(["xcrun", "swiftc", "-parse-as-library", "-O", TEMPLATES / "Starter.swift",
                    "-o", macos / "Labyrinth"], check=True)
    with tempfile.TemporaryDirectory() as tmp:
        with signing_flags(credentials, Path(tmp)) as flags:
            for executable in sorted((game / "bin").iterdir()):
                private_command("codesign", "--force", "--options", "runtime", *flags, executable)
                subprocess.run(["codesign", "--verify", "--strict", executable], check=True)
            shutil.copy2(game / "bin/launcher", macos / "launcher")
            private_command("codesign", "--force", "--options", "runtime", *flags, app)
        if credentials:
            notarize(app, game, credentials, Path(tmp))
    subprocess.run(["codesign", "--verify", "--deep", "--strict", app], check=True)
    subprocess.run(["ditto", "-c", "-k", "--keepParent", app, starter], check=True)
