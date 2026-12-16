"""Launch Services registration before signing and read-only Apple preflight."""

import platform
import plistlib
import re
import subprocess

from artifacts import files, regular, require


BUNDLE = "dev.chrisvouga.labyrinth"
TICKET = BUNDLE + ".ticket"
ARM64 = bytes.fromhex("cffaedfe0c000001")
REGISTRATION = {
    "CFBundleIdentifier": BUNDLE, "CFBundleName": "Labyrinth", "CFBundleDisplayName": "Labyrinth",
    "CFBundleExecutable": "Launcher", "CFBundlePackageType": "APPL",
    "CFBundleIconFile": "Labyrinth.icns", "NSHighResolutionCapable": True,
    "CFBundleURLTypes": [{"CFBundleURLName": BUNDLE + ".invitation",
                          "CFBundleTypeRole": "Viewer", "CFBundleURLSchemes": ["labyrinth"]}],
    "CFBundleDocumentTypes": [{"CFBundleTypeName": "Labyrinth return ticket",
                               "CFBundleTypeRole": "Viewer", "LSHandlerRank": "Owner",
                               "LSItemContentTypes": [TICKET]}],
    "UTExportedTypeDeclarations": [{"UTTypeIdentifier": TICKET, "UTTypeConformsTo": ["public.json"],
                                    "UTTypeDescription": "Labyrinth return ticket",
                                    "UTTypeTagSpecification": {"public.filename-extension": ["labyrinth"]}}],
}


def version(text):
    require(isinstance(text, str) and re.fullmatch(r"(0|[1-9][0-9]{0,3})(\.(0|[1-9][0-9]{0,3})){1,3}", text),
            "Invalid minimum operating system")
    return (*map(int, text.split(".")), 0, 0)[:4]


def info(app):
    path = app / "Contents/Info.plist"
    regular(path, 1 << 20)
    data = plistlib.loads(path.read_bytes())
    require(isinstance(data, dict) and data.get("CFBundleIdentifier") == BUNDLE and
            data.get("CFBundlePackageType") == "APPL", "Unexpected Mac bundle")
    return data


def register(app, minimum):
    """Apply only to the private copy of the Unity product before it is sealed."""
    data = info(app)
    require(data.get("CFBundleExecutable") == "Labyrinth", "Unexpected Unity executable")
    require(version(minimum) >= max((13, 0), version(data.get("LSMinimumSystemVersion", "13.0"))),
            "Cannot lower the minimum macOS version")
    data.pop("CFBundleIconName", None)
    data.pop("CFBundleIcons", None)
    data.update(REGISTRATION, LSMinimumSystemVersion=minimum)
    (app / "Contents/Info.plist").write_bytes(plistlib.dumps(data))


def signing_order(app):
    """Leaf Mach-O code, nested bundles, then the app (seals its own launcher)."""
    code = set()
    for name in files(app):
        path = app / name
        for parent in path.parents:
            if parent == app:
                break
            if parent.suffix in {".bundle", ".framework", ".app", ".appex", ".xpc"}:
                code.add(parent)
        with path.open("rb") as stream:
            header = stream.read(4)
        if header in {ARM64[:4], b"\xca\xfe\xba\xbe", b"\xbe\xba\xfe\xca", b"\xca\xfe\xba\xbf"}:
            code.add(path)
    main = app / "Contents/MacOS/Launcher"
    require({main, app / "Contents/MacOS/Labyrinth", app / "Contents/Helpers/Labyrinth.Bootstrap",
             app / "Contents/Helpers/cosign"} <= code, "Missing Mac code")
    code.remove(main)
    return sorted(code, key=lambda path: (-len(path.parts), path)) + [app]


def check(*command):
    # No shell, tool search path overrides, inherited input, credentials or tool diagnostics.
    result = subprocess.run(command, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                            stderr=subprocess.DEVNULL if "--xml" in command else subprocess.STDOUT, timeout=120,
                            env={"PATH": "/usr/bin:/bin", "LC_ALL": "C"})
    require(result.returncode == 0, "Apple signature or notarization verification failed")
    return result.stdout


def verify(app, team, minimum):
    require(platform.system() == "Darwin" and platform.machine() == "arm64",
            "Apple verification requires an Apple Silicon runner")
    require(isinstance(team, str) and re.fullmatch("[A-Z0-9]{10}", team), "Missing Apple team pin")
    data = info(app)
    require(app.name == "Labyrinth.app" and all(data.get(k) == v for k, v in REGISTRATION.items())
            and data.get("LSMinimumSystemVersion") == minimum and version(minimum) >= (13, 0),
            "Mac registration changed")
    developer = ('anchor apple generic and certificate 1[field.1.2.840.113635.100.6.2.6] exists '
                 'and certificate leaf[field.1.2.840.113635.100.6.1.13] exists '
                 f'and certificate leaf[subject.OU] = "{team}"')
    for item in signing_order(app):
        requirement = developer + (f' and identifier "{BUNDLE}"' if item == app else "")
        check("/usr/bin/codesign", "--verify", "--strict", "--all-architectures",
              *(["--deep"] if item == app else []), "-R=" + requirement, item)
        details = check("/usr/bin/codesign", "--display", "--verbose=4", item)
        require(re.search(rb"flags=0x[\da-fA-F]+\([^)]*\bruntime\b", details) and
                re.search(rb"(?m)^Timestamp=.+", details), "Missing hardened runtime or timestamp")
        if item in {app / "Contents/MacOS/Labyrinth", app / "Contents/Helpers/Labyrinth.Bootstrap"}:
            claims = check("/usr/bin/codesign", "--display", "--entitlements", "-", "--xml", item)
            require(plistlib.loads(claims) == {"com.apple.security.cs.allow-jit": True},
                    "Unexpected CoreCLR entitlements")
    check("/usr/bin/xcrun", "stapler", "validate", app)
    assessment = check("/usr/sbin/spctl", "--assess", "--type", "execute", "--verbose=4", app)
    require(b"source=Notarized Developer ID" in assessment.splitlines(), "Gatekeeper did not confirm notarization")
