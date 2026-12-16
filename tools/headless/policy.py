"""The only supported Unity installer inputs. This module never installs anything."""

import base64
import hashlib
import json
import re
import shlex
from dataclasses import dataclass
from pathlib import Path
from urllib.parse import unquote


VERSION = "6000.7.0f1"
REVISION = "ea2b73bb28cf"
BASE = "docker.io/unity/editor-base@sha256:d22d92b75a43f5c42ea585a83b54c05dfc3711a34d48c942379f7b11cbc9ec03"
RELEASE = f"https://services.api.unity.com/unity/editor/release/v1/releases?version={VERSION}&limit=1"
DOWNLOAD = f"https://download.unity3d.com/download_unity/{REVISION}/"
EDITOR = Path("/opt/unity/editors") / VERSION / "Editor/Unity"


class Blocked(ValueError):
    """A fixed, non-secret diagnostic safe for the CI summary."""


@dataclass(frozen=True)
class Archive:
    name: str
    path: str
    size: int
    unpacked: int
    checksum: str

    def check_metadata(self, record):
        if (record.get("url") != DOWNLOAD + self.path
                or record.get("integrity") != "md5-" + self.checksum
                or record.get("downloadSize") != {"value": self.size, "unit": "BYTE"}
                or record.get("installedSize") != {"value": self.unpacked, "unit": "BYTE"}):
            raise Blocked("Unexpected Unity download identity")


# The release API's Linux .url is the GUI Editor. Only .headlessEditor is allowed.
HEADLESS = Archive("headlessEditor", f"LinuxEditorHeadlessInstaller/Unity-{VERSION}.tar.xz",
                   4065859084, 8510054400, "kU68KN7oilSWn3XmyS9wsg==")
TARGETS = {
    "server": Archive("linux-server", f"LinuxEditorTargetInstaller/UnitySetup-Linux-Server-Support-for-Editor-{VERSION}.tar.xz",
                      178279580, 690677760, "dMdqiD6qUKlAsavHWlZ+Bg=="),
    "linux": Archive("linux-il2cpp", f"LinuxEditorTargetInstaller/UnitySetup-Linux-IL2CPP-Support-for-Editor-{VERSION}.tar.xz",
                     65532632, 247859200, "JyRVkW/4WUMviNVBjYdR8A=="),
    "web": Archive("webgl", f"LinuxEditorTargetInstaller/UnitySetup-WebGL-Support-for-Editor-{VERSION}.tar.xz",
                   1658659208, 7656120320, "irWhZMDN7pNiu1jktF7Eew=="),
    "mac": Archive("mac-coreclr", f"MacEditorTargetInstaller/UnitySetup-Mac-CoreCLR-Support-for-Editor-{VERSION}.pkg",
                   269035215, 538070430, "ZoASgPj/FM1UkEET43SCTA=="),
}


def module(target, release=False):
    if target not in TARGETS:
        raise Blocked("No approved Headless Editor module for this target")
    if target == "mac" and release:
        raise Blocked("Mac production is blocked by Unity 6.7's experimental CoreCLR backend")
    return TARGETS[target]


def one(records):
    values = list(records)
    if len(values) != 1:
        raise Blocked("Missing or ambiguous Unity release record")
    return values[0]


def check_release(payload, target):
    """Compare the official release API with the reviewed inputs before CLI installation."""
    selected = module(target)
    try:
        release = one(payload["results"])
        if (release["version"], release["shortRevision"], release["stream"]) != (VERSION, REVISION, "LTS"):
            raise Blocked("Unity release has changed")
        host = one(d for d in release["downloads"]
                   if (d["platform"], d["architecture"]) == ("LINUX", "X86_64"))
        HEADLESS.check_metadata(host["headlessEditor"])
        support = one(m for m in host["modules"] if m["id"] == selected.name)
        if support["noHeadlessEditorSupport"] is not False:
            raise Blocked("Module does not support the Headless Editor")
        selected.check_metadata(support)
    except (AttributeError, KeyError, TypeError) as exc:
        raise Blocked("Invalid Unity release metadata") from exc


def install_command(target):
    # The changeset fixes the exact release. No aliases, child modules or license flags.
    return ["unity", "install", VERSION, "-c", REVISION, "--headless", "-m", module(target).name]


def check_installer(argv, urls, target):
    if argv[:2] != ["unity", "install"] or argv.count("--headless") != 1:
        raise Blocked("The dedicated Headless Editor selector is required")
    if argv != install_command(target) or sorted(urls) != sorted(
            DOWNLOAD + item.path for item in (HEADLESS, module(target))):
        raise Blocked("Expected only the pinned Headless Editor and one supported target")


def editor_receipt(target, editor_sha256, archive_hashes):
    """Reconstruct the exact image receipt from pins and measured digests."""
    archives = (HEADLESS, module(target))
    if (not isinstance(archive_hashes, dict) or set(archive_hashes) != {item.name for item in archives}
            or not all(isinstance(value, str) and re.fullmatch("[0-9a-f]{64}", value)
                       for value in (editor_sha256, *archive_hashes.values()))):
        raise Blocked("Invalid Editor or archive digest")
    return {
        "base": BASE, "version": VERSION, "revision": REVISION,
        "target": target, "install": install_command(target), "editor_sha256": editor_sha256,
        "archives": {item.name: dict(size=item.size, url=DOWNLOAD + item.path,
                                      sha256=archive_hashes[item.name]) for item in archives},
    }


def receipt_bytes(receipt):
    return (json.dumps(receipt, sort_keys=True) + "\n").encode()


def check_receipt(record, target):
    try:
        hashes = {name: item["sha256"] for name, item in record["archives"].items()}
        expected = editor_receipt(target, record["editor_sha256"], hashes)
    except (KeyError, TypeError, AttributeError):
        raise Blocked("Malformed Headless Editor receipt") from None
    if receipt_bytes(record) != receipt_bytes(expected):
        raise Blocked("Mismatched Headless Editor receipt")
    check_installer(record["install"], [a["url"] for a in record["archives"].values()], target)
    return hashes


def negative_control(target):
    """Fail closed if the ordinary Linux installer or a hidden GUI would be allowed."""
    argv = install_command(target)
    urls = [DOWNLOAD + HEADLESS.path, DOWNLOAD + module(target).path]
    check_installer(argv, urls, target)
    gui = urls[0].replace("LinuxEditorHeadlessInstaller/", "LinuxEditorInstaller/")
    for command, packages in ((argv, [gui, urls[1]]),
                              ([x for x in argv if x != "--headless"], urls),
                              (["xvfb-run", *argv], urls),
                              (["unityhub", *argv[1:]], urls)):
        try:
            check_installer(command, packages, target)
        except Blocked:
            continue
        raise Blocked("Forbidden installer negative control failed")
    for command in (["Unity", "-batchmode", "-nographics"],
                    ["/opt/unity/Editor/Unity", "-batchmode", "-nographics"],
                    ["xvfb-run", str(EDITOR), "-batchmode", "-nographics"]):
        try:
            check_editor_process(command)
        except Blocked:
            continue
        raise Blocked("Forbidden Editor invocation negative control failed")
    for command in ("/usr/bin/unreviewed build", "/tmp/UnityShaderCompiler",
                    f"{EDITOR.parent}/Data/Tools/unreviewed", "Unity Hub"):
        try:
            check_observed_process(command)
        except Blocked:
            continue
        raise Blocked("Unreviewed process negative control failed")


# Also apply this rule to inventory paths, process traces and build logs. Test and
# diagnose violations without echoing the offending line, which may contain a URL.
FORBIDDEN = re.compile(
    r"(?<![\w])(?:unity[\s._-]*hub(?:[\s._-]*(?:setup|installer))?|linuxeditorinstaller|maceditorinstaller|"
    r"windowseditorinstaller|unitydownloadassistant|unitysetup64|"
    r"unity\.app|unityci/editor|game-ci/unity-builder|xvfb(?:-run)?|"
    r"x11vnc|xvnc|xwayland|weston|xdotool|ydotool|pyautogui|"
    r"autoit|autohotkey|--accept-eula|(?:unity\s+)?terms\s+accept|"
    r"-serial)(?![\w])", re.IGNORECASE)


def check_surface(lines):
    for line in lines:
        if FORBIDDEN.search(unquote(line).replace("\\", "/")):
            raise Blocked("Forbidden GUI, automation or activation input")


def check_editor_process(argv):
    # This is an invocation check. The image must also verify the executable's
    # digest against the original Headless Editor archive before exec.
    if (not argv or argv[0] != str(EDITOR) or argv.count("-batchmode") != 1
            or argv.count("-nographics") != 1):
        raise Blocked("Only the verified Headless Editor batch invocation is allowed")
    check_surface(argv)
    check_surface([" ".join(argv)])


# Only direct native tools or explicitly identified managed tools in the
# pinned distribution. A basename in a writable project directory is unsafe.
NATIVE_TOOLS = frozenset(("UnityPackageManager", "UnityShaderCompiler", "Unity.Licensing.Client",
                          "UnityCrashHandler64", "UnityLinker", "bee_backend", "il2cpp",
                          "clang", "clang++", "ld.lld", "llvm-ar", "llvm-objcopy", "llvm-ranlib"))
MANAGED_TOOLS = frozenset(("csc.dll", "UnityLinker.dll", "il2cpp.dll", "Unity.ILPP.Runner.dll"))


def check_observed_process(command):
    """Recognize a logged executable, without executing it or retaining arguments."""
    check_surface((command,))
    # The Editor names this helper before the absolute executable path.
    if command == f"Unity Data Store - {EDITOR.parent}/Data/Tools/Unity.DataStore":
        return
    try:
        argv = shlex.split(command)
    except ValueError:
        raise Blocked("Malformed process event") from None
    if not argv or re.search(r"[;&|<>$%\x60\x00-\x08\x0b-\x1f]", command):
        raise Blocked("Unsupported process event")
    if argv[0] == str(EDITOR):
        check_editor_process(argv)
        return

    def packaged(token, names):
        path = Path(token)
        return (path.name in names and ".." not in path.parts
                and path.is_relative_to(EDITOR.parent / "Data"))

    if packaged(argv[0], NATIVE_TOOLS):
        return
    if len(argv) > 1 and packaged(argv[0], ("dotnet", "mono")) and packaged(argv[1], MANAGED_TOOLS):
        return
    raise Blocked("Unreviewed build process")


def check_signatures(payload):
    """Run after Notation verification. Unity also requires inspecting every leaf."""
    try:
        signatures = payload.get("signatures", payload.get("Signatures"))
        if not isinstance(signatures, list) or not signatures:
            raise Blocked("No Notation signatures")
        for item in signatures:
            if item["signedArtifact"]["digest"] != BASE.split("@")[1]:
                raise Blocked("Unity signature refers to a different image")
            leaf = item["certificates"][0]
            subject = {part.strip() for part in leaf["issuedTo"].split(",")}
            issuer = leaf["issuedBy"].split(",")[0].strip()
            if (not {"O=Unity Technologies SF", "SERIALNUMBER=3183233"} <= subject
                    or issuer != "CN=DigiCert Trusted G4 Code Signing RSA4096 SHA384 2021 CA1"):
                raise Blocked("Unexpected Unity base image signer")
    except (IndexError, KeyError, TypeError, AttributeError) as exc:
        raise Blocked("Unreadable Notation certificate report") from exc


def checksum(stream):
    # Unity publishes an MD5 checksum for transfer verification. Pin the actual
    # bytes seen by the builder separately in the SHA-256 receipt.
    transfer_md5 = hashlib.md5(usedforsecurity=False)
    digest = hashlib.sha256()
    for block in iter(lambda: stream.read(1024 * 1024), b""):
        transfer_md5.update(block)
        digest.update(block)
    return base64.b64encode(transfer_md5.digest()).decode(), digest.hexdigest()


def check_cache(root, expected):
    """Require the exact reviewed archive set in a fresh, per-layer CLI cache."""
    receipts = {}
    for path in root.rglob("*"):
        if path.is_symlink():
            raise Blocked("Linked installer cache entry")
        if path.is_dir() or (path.name.endswith(".lock") and path.stat().st_size == 0):
            continue
        check_surface([str(path)])
        item = one(a for a in expected if a.size == path.stat().st_size)
        with path.open("rb") as stream:
            transfer_md5, digest = checksum(stream)
        if transfer_md5 != item.checksum or item.name in receipts:
            raise Blocked("Unexpected or duplicate Unity installer bytes")
        receipts[item.name] = {"sha256": digest, "size": item.size, "url": DOWNLOAD + item.path}
    if set(receipts) != {a.name for a in expected}:
        raise Blocked("Missing Headless Editor or target archive")
    return receipts
