"""Build or test in a verified Linux container on an authorized Actions runner."""

import argparse
import hashlib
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
from types import SimpleNamespace

import doctor
import identity
import image
import policy
from policy import Blocked

sys.path.insert(0, str(doctor.ROOT / "tools"))
from headless import trace
from player.package import package_digest


TESTS = trace.TESTS
PRODUCTS = {
    "server": "Server/LabyrinthServer",
    "mac": "Mac/Labyrinth.app",
    "linux": "Linux/Labyrinth",
}
BACKENDS = {"server": "Mono2x", "linux": "IL2CPP", "mac": "CoreCLR"}


def arguments(job, release=False, prepare=False):
    target = "linux" if job in TESTS else job
    policy.module(target, release)
    argv = ["-batchmode", "-nographics", "-projectPath", "/workspace/project",
            "-logFile", "/evidence/editor.log",
            "-buildTarget", "osxuniversal" if target == "mac" else "linux64",
            "-standaloneBuildSubtarget", "Server" if target == "server" else "Player"]
    if prepare:
        if job != "play":
            raise Blocked("Only a Play Mode run requires separate graphics preparation")
        argv += ["-executeMethod", "Labyrinth.Editor.Build.PreparePlay", "-quit"]
    elif job in TESTS:
        platform, assembly, _ = TESTS[job]
        # Play Mode runs on a built Linux player. -quit can exit before XML is written.
        argv += ["-runTests", "-testPlatform", platform, "-assemblyNames", assembly,
                 "-testResults", "/evidence/results.xml"]
    else:
        argv += ["-executeMethod", "Labyrinth.Editor.Build." + target.title(), "-quit"]
        if release:
            argv += ["-labRelease"]
    policy.check_editor_process([str(policy.EDITOR), *argv])
    return target, argv


def verify_tests(path, job):
    return trace.require_tests(path, job)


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
    elif target == "server":
        managed = product.with_name(product.name + "_Data") / "Managed"
        names = {p.stem for p in managed.glob("Labyrinth.*.dll")}
        if not {"Labyrinth.Session", "Labyrinth.Simulation"} <= names or names & {
                "Labyrinth.Player", "Labyrinth.Art", "Labyrinth.Rendering", "Labyrinth.Audio", "Labyrinth.Motion",
                "Labyrinth.Editor", "Labyrinth.Tests", "Labyrinth.PlayTests"}:
            raise Blocked("Dedicated server assemblies missing or contaminated")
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


def verify_report(path, target, release):
    report = json.loads(path.read_text())
    expected = {
        "platform": "StandaloneOSX" if target == "mac" else "StandaloneLinux64",
        "subtarget": "Server" if target == "server" else "Player",
        "output": "Builds/" + PRODUCTS[target], "editor": policy.VERSION,
        "release": release, "backend": BACKENDS[target], "hz": 30,
        "protocol": 14, "generator": 2, "schema": 1,
    }
    if (any(report.get(k) != v for k, v in expected.items()) or not report.get("unityBuildId")
            or not report.get("assemblies") or report.get("size", 0) <= 0):
        raise Blocked("BuildReport disagrees with the requested product")
    return report


def docker_args(iid, evidence, args):
    if not re.fullmatch("sha256:[0-9a-f]{64}", iid):
        raise Blocked("Missing content-addressed build image")
    stage = evidence.parent
    argv = ["docker", "run", "--rm", "--pull=never", "--shm-size=8g",
            "--cidfile", str(evidence.with_suffix(".cid")),
            "--user", f"{os.getuid()}:{os.getgid()}", "-e", "HOME=/tmp",
            "-e", "XDG_DATA_HOME=/tmp/data",
            "--mount", f"type=bind,src={stage / 'Project'},dst=/workspace/project",
            "--mount", f"type=bind,src={doctor.PROJECT / 'Library'},dst=/workspace/project/Library",
            "--mount", f"type=bind,src={stage / 'build-input.json'},dst=/run/labyrinth-build.json,readonly",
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
        with (evidence / "image.log").open("wb") as log:
            subprocess.run(["docker", "build", "--platform=linux/amd64", "--iidfile", str(iidfile),
                            "--file", "-", tmp], input=image.recipe(target), text=True, check=True,
                           stdout=log, stderr=subprocess.STDOUT)
    return iidfile.read_text().strip()


def clean():
    tools = Path(__file__).resolve().parent.relative_to(doctor.ROOT).as_posix()
    if doctor.probe(["git", "-C", str(doctor.ROOT), "status", "--porcelain=v1", "--untracked-files=all",
                     "--", *identity.TREES, "lab", tools, "tools/player", identity.CATALOGUE, identity.INGREDIENTS,
                     "content/islands"]):
        raise Blocked("Unity project has uncommitted files or was modified during import")


def imported_sources(root):
    # Mount private source copies to leave the checkout untouched on UPM drift.
    # Compare bytes after every invocation, excluding only manufactured assets.
    result = {}
    for folder in ("Assets", "Packages"):
        for path in (root / folder).rglob("*"):
            relative = path.relative_to(root)
            if path.is_symlink():
                raise Blocked("Linked Unity build input")
            if folder == "Assets" and relative.parts[1] in (
                    "Generated", "Generated.meta", "StreamingAssets", "StreamingAssets.meta"):
                continue
            if path.is_file():
                result[relative] = hashlib.sha256(path.read_bytes()).digest()
    return result


def stage_project(project):
    # StreamingAssets is exclusively produced by the verified offline stager.
    if (doctor.PROJECT / "Assets/StreamingAssets").exists():
        raise Blocked("Unexpected manually staged StreamingAssets")
    def ignore(directory, names):
        return {"Generated", "Generated.meta"} if Path(directory) == doctor.PROJECT / "Assets" else set()

    for folder in identity.TREES:
        shutil.copytree(doctor.PROJECT / folder, project / folder, ignore=ignore)
    for folder in ("Builds", "Library"):
        (doctor.PROJECT / folder).mkdir(exist_ok=True)
        (project / folder).mkdir()
    (project / "Assets/Generated").mkdir()


def check_catalogue(builds, target, expected, ingredients=None):
    product = builds / PRODUCTS[target]
    data = (product / "Contents/Resources/Data" if target == "mac" else
            product.with_name(product.name + "_Data"))
    if identity.catalogue_files(data / "StreamingAssets/Labyrinth") != expected:
        raise Blocked("Built player catalogue differs from the verified staging directory")
    if ingredients is not None and identity.ingredient_files(data / "StreamingAssets/Ingredients") != ingredients:
        raise Blocked("Built player ingredients differ from the verified staging directory")


def invoke(iid, evidence, args, audit):
    evidence.mkdir()
    argv = docker_args(iid, evidence, args)
    # Only the Docker client writes the ID. Its path is outside every mount.
    cid = evidence.with_suffix(".cid")
    if os.path.lexists(cid):
        raise Blocked("Expected a fresh Docker invocation")
    with (evidence / "container.log").open("wb") as log:
        attempt = dict(startedUnixMs=time.time_ns() // 1_000_000, exitCode=None, containerSha256=None)
        audit.invocations[evidence.name] = attempt
        try:
            result = subprocess.run(argv, stdin=subprocess.DEVNULL, stdout=log, stderr=subprocess.STDOUT)
            attempt["exitCode"] = result.returncode
        finally:
            attempt["endedUnixMs"] = time.time_ns() // 1_000_000
            attempt["containerSha256"] = trace.container_digest(cid)
    clean()
    if imported_sources(doctor.PROJECT) != imported_sources(evidence.parent / "Project"):
        raise Blocked("Import changed a source file or package lock. Review the private project copy.")
    if result.returncode:
        raise Blocked("Container failed. Verify lease return with the floating server before retrying.")
    if not attempt["containerSha256"]:
        raise Blocked("Missing Docker invocation identity")
    chain = trace.toolchain(evidence.parent, "linux" if audit.job in TESTS else audit.job, audit.invocations)
    if iid != "sha256:" + chain["imageSha256"]:
        raise Blocked("Docker image identity changed")
    if trace.observe(evidence / "editor.log")["policy"] != "checked":
        raise Blocked("Missing, rejected or unreadable Headless Editor process evidence")


def install_build(stage, job, receipt):
    # Replace a local build output only after a fresh successful report and file checks.
    folder = Path(PRODUCTS[job]).parent
    destination = doctor.PROJECT / "Builds" / folder
    fresh = stage / "Project/Builds" / folder
    receipt["packageSha256"] = package_digest(fresh)
    body = json.dumps(receipt, sort_keys=True) + "\n"
    (stage / "job.json").write_text(body)
    pending = stage / "receipt.tmp"
    pending.write_text(body)
    # The launcher compares the installed bytes to this pointer. If interrupted
    # between renames the old pointer cannot authorize the new package.
    pointer = stage.parent / (job + ".json")
    previous = stage / "previous"
    if destination.exists():
        destination.rename(previous)
    try:
        fresh.rename(destination)
        try:
            pending.replace(pointer)
        except OSError:
            destination.rename(fresh)
            raise
    except OSError:
        if previous.exists():
            previous.rename(destination)
        raise


def perform(job, release=False, plan=False, capture=None):
    target, args = arguments(job, release)
    if release:
        identity.release_id(os.getenv("GITHUB_SHA", ""))
    doctor.preflight(target, release, ci=not plan, offline=plan)
    if plan:
        print(image.recipe(target))
        if job == "play":
            print(json.dumps({"prepare": [str(policy.EDITOR), *arguments(job, prepare=True)[1]]}))
        print(json.dumps({"installer": policy.install_command(target),
                          "editor": [str(policy.EDITOR), *args]}))
        return

    # Acquire one project at a time. No writable Library or output is shared.
    import fcntl
    audit = capture or SimpleNamespace(job=job, invocations={})
    audit.phase = "checkout"
    work = doctor.ROOT / ".local/headless"
    work.mkdir(mode=0o700, parents=True, exist_ok=True)
    with (work / "project.lock").open("a") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        clean()
        stage = Path(tempfile.mkdtemp(dir=work, prefix=f"{job}-"))
        audit.stage = stage
        started = time.monotonic()
        def revision_of(ref):
            return doctor.probe(["git", "-C", str(doctor.ROOT), "rev-parse", ref])

        revision = revision_of("HEAD")
        if revision != os.environ.get("GITHUB_SHA"):
            raise Blocked("Checkout differs from the workflow commit")
        audit.phase = "staging"
        trees = {path: revision_of("HEAD:" + (doctor.PROJECT / path).relative_to(doctor.ROOT).as_posix())
                 for path in identity.TREES}
        packages = (doctor.PROJECT / "Packages/packages-lock.json").read_bytes()
        project = stage / "Project"
        stage_project(project)
        catalogue = identity.stage_catalogue(doctor.ROOT, project)
        if not catalogue:
            raise Blocked("A complete island catalogue is required for this job")
        ingredients = identity.stage_ingredients(doctor.ROOT, project)
        digest = ingredients["ingredients.index"]
        islands = catalogue["islands.index"]
        recipe, content = identity.source_content(trees, islands, digest, release)
        expected = identity.inputs(revision, content, release)
        (stage / "build-input.json").write_text(json.dumps({**expected, "ingredients": digest, "islands": islands}) + "\n")
        (stage / "content.json").write_text(json.dumps(recipe, sort_keys=True) + "\n")
        audit.phase = "image"
        iid = build_image(target, stage)
        if job == "play":
            audit.phase = "prepare"
            invoke(iid, stage / "prepare", arguments(job, prepare=True)[1], audit)
            identity.verify(project, stage / "prepare", expected, digest, islands)
        audit.phase = "run"
        evidence = stage / "run"
        invoke(iid, evidence, args, audit)
        audit.phase = "identity"
        if revision_of("HEAD") != revision:
            raise Blocked("Checkout moved while building")
        receipt = {"revision": revision, "job": job, "image": iid, "release": release,
                   "contentInputs": recipe,
                   "packagesSha256": hashlib.sha256(packages).hexdigest(),
                   "seconds": round(time.monotonic() - started, 3), "leaseReturn": "unverified"}
        if job != "edit":
            path = stage / "prepare" if job == "play" else evidence
            receipt["identity"] = identity.verify(project, path, expected, digest, islands)
        if job in TESTS:
            audit.phase = "tests"
            receipt["passed"] = verify_tests(evidence / "results.xml", job)
            (stage / "job.json").write_text(json.dumps(receipt, sort_keys=True) + "\n")
        else:
            audit.phase = "build"
            receipt["build"] = verify_report(evidence / "build.json", job, release)
            receipt["executableSha256"] = verify_build(project / "Builds", job)
            check_catalogue(project / "Builds", job, catalogue, ingredients)
            receipt["burstLibraries"] = sorted(
                p.name for p in (project / "Builds").rglob("*burst_generated*") if p.is_file())
            install_build(stage, job, receipt)


def execute(job, release=False, plan=False):
    if plan or not doctor.actions():
        return perform(job, release, plan)
    try:
        with trace.Capture(job, os.environ) as capture:
            perform(job, release, capture=capture)
    except Exception:
        # Never forward a private path, tool diagnostic or exception text.
        raise Blocked("Headless job failed. Review private evidence and verify lease return before retrying.") from None
    print("PASS    Headless job completed. Lease return remains unverified.")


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
    sys.exit(doctor.report(lambda: execute(options.job, getattr(options, "release", False), options.plan)))
