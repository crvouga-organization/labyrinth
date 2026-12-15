"""Build or test in a verified Linux container on an authorized Actions runner."""

import argparse
import json
import os
from pathlib import Path
import plistlib
import re
import shutil
import subprocess
import sys
import tempfile
import time
import xml.etree.ElementTree as ET

import doctor
import image
import policy
from policy import Blocked


TESTS = {
    "edit": ("EditMode", "Labyrinth.Tests", "Labyrinth.Tests.AuthorityTests.AdmitOnlyFreshInput"),
    "play": ("StandaloneLinux64", "Labyrinth.PlayTests", "Labyrinth.PlayTests.VoyageTests.BoardFromDeck"),
}
PRODUCTS = {
    "server": "Server/LabyrinthServer",
    "mac": "Mac/Labyrinth.app",
    "linux": "Linux/Labyrinth",
}


def arguments(job, release=False):
    target = "linux" if job in TESTS else job
    policy.module(target, release)
    argv = ["-batchmode", "-nographics", "-projectPath", "/workspace/project",
            "-logFile", "/evidence/editor.log",
            "-buildTarget", "osxuniversal" if target == "mac" else "linux64",
            "-standaloneBuildSubtarget", "Server" if target == "server" else "Player"]
    if job in TESTS:
        platform, assembly, _ = TESTS[job]
        # Play Mode runs on a built Linux player. -quit can exit before XML is written.
        argv += ["-runTests", "-testPlatform", platform, "-assemblyNames", assembly,
                 "-testResults", "/evidence/results.xml"]
    else:
        argv += ["-executeMethod", "Labyrinth.Editor.Build." + target.title(), "-quit"]
        if release:
            argv += ["-labRelease"]
    policy.check_surface(argv)
    return target, argv


def verify_tests(path, job):
    try:
        root = ET.parse(path).getroot()
        cases = list(root.iter("test-case"))
        expected = TESTS[job][2]
        if (root.tag != "test-run" or root.get("result") != "Passed" or not cases
                or int(root.get("total", "-1")) != len(cases)
                or int(root.get("passed", "-1")) != len(cases)
                or any(int(root.get(field, "0")) for field in ("failed", "skipped", "inconclusive"))
                or any(t.get("result") != "Passed" for t in cases)
                or expected not in {t.get("fullname") for t in cases}):
            raise Blocked("Missing, skipped or unsuccessful Unity tests")
    except (ET.ParseError, OSError, ValueError) as exc:
        raise Blocked("Missing or unsuccessful required Unity test evidence") from exc
    return len(cases)


def verify_build(builds, target):
    product = builds / PRODUCTS[target]
    if target == "mac":
        contents = product / "Contents"
        info = plistlib.loads((contents / "Info.plist").read_bytes())
        name = info["CFBundleExecutable"]
        if info["CFBundleIdentifier"] != "dev.chrisvouga.labyrinth" or Path(name).name != name:
            raise Blocked("Invalid Mac app identity")
        product = contents / "MacOS" / name
        if not any(contents.rglob("libcoreclr.dylib")):
            raise Blocked("No Mac CoreCLR runtime in validation player")
    elif not (product.parent / "UnityPlayer.so").is_file() or not product.with_name(product.name + "_Data").is_dir():
        raise Blocked("Missing Linux player data or runtime")
    if product.is_symlink() or not os.access(product, os.X_OK):
        raise Blocked("Expected a fresh executable player")
    with product.open("rb") as stream:
        header = stream.read(32)
    if target == "mac":
        if header[:8] != bytes.fromhex("cffaedfe0c000001"):
            raise Blocked("Expected an arm64 Mach-O validation player")
    elif header[:6] != b"\x7fELF\x02\x01" or header[18:20] != b"\x3e\x00":
        raise Blocked("Expected an x86-64 ELF player")
    return image.digest(product)


def docker_args(iid, evidence, args):
    if not re.fullmatch("sha256:[0-9a-f]{64}", iid):
        raise Blocked("Missing content-addressed build image")
    argv = ["docker", "run", "--rm", "--pull=never", "--shm-size=8g",
            "--user", f"{os.getuid()}:{os.getgid()}", "-e", "HOME=/tmp",
            "-e", "XDG_DATA_HOME=/tmp/data",
            "--mount", f"type=bind,src={doctor.PROJECT},dst=/workspace/project",
            "--mount", f"type=bind,src={evidence},dst=/evidence",
            "--mount", f"type=bind,src={doctor.CONFIG},dst=/usr/share/unity3d/config/services-config.json,readonly",
            "--mount", f"type=bind,src={doctor.TERMS},dst=/run/terms,readonly", iid, *args]
    policy.check_surface(argv)
    return argv


def build_image(target, evidence):
    # Send only the reviewed recipe and policy. No project, signing or license
    # material enters an image layer, build argument or build context.
    iidfile = evidence / "image-id"
    with tempfile.TemporaryDirectory() as tmp:
        for file in ("image.py", "policy.py"):
            shutil.copyfile(Path(__file__).with_name(file), Path(tmp) / file)
        subprocess.run(["docker", "build", "--platform=linux/amd64", "--iidfile", str(iidfile),
                        "--file", "-", tmp], input=image.recipe(target), text=True, check=True)
    return iidfile.read_text().strip()


def clean():
    if doctor.probe(["git", "-C", str(doctor.ROOT), "status", "--porcelain=v1", "--untracked-files=all", "--", "Unity"]):
        raise Blocked("Unity project has uncommitted files or was modified during import")


def perform(job, release=False, plan=False):
    target, args = arguments(job, release)
    doctor.preflight(target, release, ci=not plan, offline=plan)
    if plan:
        print(image.recipe(target))
        print(json.dumps({"installer": policy.install_command(target),
                          "editor": [str(policy.EDITOR), *args]}))
        return

    # Acquire one project at a time. No writable Library or output is shared.
    import fcntl
    work = doctor.ROOT / ".local/headless"
    work.mkdir(mode=0o700, parents=True, exist_ok=True)
    with (work / "project.lock").open("a") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        clean()
        evidence = Path(tempfile.mkdtemp(dir=work, prefix=f"{job}-"))
        started = time.monotonic()
        revision = doctor.probe(["git", "-C", str(doctor.ROOT), "rev-parse", "HEAD"])
        iid = build_image(target, evidence)
        argv = docker_args(iid, evidence, args)
        builds = doctor.PROJECT / "Builds"
        if job in PRODUCTS:
            previous = (builds / PRODUCTS[job]).parent
            if previous.exists():
                previous.rename(evidence / "previous")
        print(f"Private job logs in {evidence}")
        with (evidence / "container.log").open("wb") as log:
            result = subprocess.run(argv, stdin=subprocess.DEVNULL, stdout=log, stderr=subprocess.STDOUT)
        clean()
        if result.returncode:
            raise Blocked("Container failed. Verify lease return with the floating server before retrying.")
        if not (evidence / "editor.json").is_file() or not (evidence / "editor.log").stat().st_size:
            raise Blocked("Missing Headless Editor receipt or log")
        receipt = {"revision": revision, "job": job, "image": iid, "release": release,
                   "seconds": round(time.monotonic() - started, 3), "leaseReturn": "unverified"}
        if job in TESTS:
            receipt["passed"] = verify_tests(evidence / "results.xml", job)
        else:
            receipt["executableSha256"] = verify_build(builds, job)
        (evidence / "job.json").write_text(json.dumps(receipt, sort_keys=True) + "\n")
        print(json.dumps(receipt, sort_keys=True))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    commands = parser.add_subparsers(required=True, dest="command")
    for command, jobs in (("build", PRODUCTS), ("test", TESTS)):
        action = commands.add_parser(command, allow_abbrev=False)
        action.add_argument("job", choices=jobs)
        action.add_argument("--plan", action="store_true", help="print the offline recipe without invoking Docker")
        if command == "build":
            action.add_argument("--release", action="store_true")
    options = parser.parse_args()
    sys.exit(doctor.report(lambda: perform(options.job, getattr(options, "release", False), options.plan)))
