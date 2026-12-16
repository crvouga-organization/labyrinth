"""Bind an isolated build to its source revision and immutable content."""

import hashlib
import json
import os
import re
import subprocess

from policy import Blocked


DEPLOY = "crvouga-organization/labyrinth/.github/workflows/deploy.yml@refs/heads/main"
TREES = ("Assets", "Packages", "ProjectSettings")
CATALOGUE = "migration/catalogue"
MISSING = "validation-only:missing"


def source_content(trees, catalogue, reusable, release):
    if set(trees) != set(TREES) or any(not re.fullmatch("[0-9a-f]{40}", tree) for tree in trees.values()):
        raise Blocked("Missing committed Unity input tree")
    for value in (catalogue, reusable):
        if value is None:
            if release:
                raise Blocked("Releases require verified islands and reusable assets")
        elif not re.fullmatch("[0-9a-f]{64}", value):
            raise Blocked("Invalid content receipt")
    recipe = {"format": 1, "trees": trees, "islands.index": catalogue or MISSING,
              "reusable": reusable or MISSING}
    canonical = json.dumps(recipe, sort_keys=True, separators=(",", ":")).encode("ascii")
    return recipe, hashlib.sha256(canonical).hexdigest()


def catalogue_files(directory):
    result = {}
    if directory.is_symlink():
        raise Blocked("Linked catalogue directory")
    if directory.exists():
        for path in directory.iterdir():
            if path.is_symlink() or not path.is_file():
                raise Blocked("Unexpected catalogue object")
            if path.suffix == ".meta":
                continue
            if not re.fullmatch(r"(?:islands\.index|(?:0|[1-9][0-9]{0,19})\.island)", path.name):
                raise Blocked("Unexpected catalogue payload")
            digest = hashlib.sha256()
            with path.open("rb") as stream:
                for block in iter(lambda: stream.read(1024 * 1024), b""):
                    digest.update(block)
            result[path.name] = digest.hexdigest()
    return result


def stage_catalogue(root, project):
    pin = root / CATALOGUE / "islands.sha256"
    if not pin.exists():
        return {}
    expected = pin.read_text().strip()
    if pin.is_symlink() or not re.fullmatch("[0-9a-f]{64}", expected):
        raise Blocked("Invalid pinned catalogue digest")
    # The standalone stager reads the real C# archive and verifies every page.
    # A present but damaged or unavailable catalogue must never become "missing".
    streaming = project / "Assets/StreamingAssets"
    streaming.mkdir()
    subprocess.run(["dotnet", "run", "--project", CATALOGUE, "-c", "Release",
                    "--", "stage", str(streaming)], cwd=root, stdin=subprocess.DEVNULL, check=True)
    files = catalogue_files(streaming / "Labyrinth")
    if files.get("islands.index") != expected or len(files) < 3:
        raise Blocked("Staged catalogue differs from the reviewed island index")
    return files


def release_id(revision):
    # The protected workflow's prepare job owns BUILD, shared across every
    # platform. Rerunning a failed matrix job can retain the earlier prepare ID.
    if (os.getenv("GITHUB_WORKFLOW_REF") != DEPLOY or os.getenv("GITHUB_SHA") != revision
            or os.getenv("GITHUB_REF") != "refs/heads/main" or os.getenv("GITHUB_REF_PROTECTED") != "true"
            or os.getenv("GITHUB_EVENT_NAME") not in ("push", "workflow_dispatch")):
        raise Blocked("Releases require the protected deploy workflow at this commit")

    def number(name):
        value = os.getenv(name, "")
        if not re.fullmatch(r"(?:0|[1-9][0-9]{0,19})", value):
            raise Blocked("Missing or invalid protected release sequence")
        return int(value)

    run, attempt = number("GITHUB_RUN_ID"), number("GITHUB_RUN_ATTEMPT")
    build, previous = number("BUILD"), number("LABYRINTH_PREVIOUS_RELEASE_ID")
    if (not 0 <= previous < build < 2**64 or run == 0 or build // 1000 != run
            or not 1 <= build % 1000 <= attempt < 1000):
        raise Blocked("Release ID is stale or does not belong to this run")
    return build


def inputs(revision, content, release):
    if not re.fullmatch("[0-9a-f]{40}", revision) or not re.fullmatch("[0-9a-f]{64}", content):
        raise Blocked("Expected the actual Git revision and a SHA-256 content ID")
    return {"id": release_id(revision) if release else 0, "revision": revision, "content": content}


def verify(project, evidence, expected):
    # Read the staged asset and the independent Editor receipt. Neither a
    # CLI argument nor a user profile can supply the packaged identity.
    asset = project / "Assets/Generated/Resources/Labyrinth/Build.json"
    raw = asset.read_bytes()
    if (evidence / "identity.json").read_bytes() != raw:
        raise Blocked("Build resource and Editor receipt differ")
    value = json.loads(raw)
    if (value != {**expected, "protocol": 14, "generator": 2, "schema": 1}
            or any(type(value[key]) is not int for key in ("id", "protocol", "generator", "schema"))):
        raise Blocked("Build identity disagrees with this revision, content or contract")
    return value
