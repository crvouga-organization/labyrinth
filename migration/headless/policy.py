"""The only supported Unity installer inputs. This module never installs anything."""

import base64
import hashlib
import json
import re
from dataclasses import dataclass
from pathlib import Path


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
    if argv != install_command(target) or sorted(urls) != sorted(
            DOWNLOAD + item.path for item in (HEADLESS, module(target))):
        raise Blocked("Expected only the pinned Headless Editor and one supported target")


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
