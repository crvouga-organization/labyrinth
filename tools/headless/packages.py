"""Audit the 6000.7.0f1 package inputs without downloading any package archives."""

import json
import re
from urllib.request import urlopen

from policy import Blocked


# Unity's core-package pages link to changelogs for the Editor's package series.
# These are version observations. Only UPM in the pinned Editor can confirm that
# the complete dependency graph resolves identically on a clean import.
CORE = {
    "animation.rigging": "6.7.0", "collections": "6.7.0", "entities": "6.7.0",
    "inputsystem": "6.7.0", "physics": "6.7.0", "test-framework.performance": "6.7.0",
    "test-framework": "1.9.1", "profiling.core": "1.0.3",
    "render-pipelines.core": "17.7.0", "render-pipelines.universal": "17.7.0",
    "shadergraph": "17.7.0",
}
REGISTRY = {"nuget.mono-cecil": "1.11.6", "scriptablebuildpipeline": "1.23.1", "searcher": "4.9.5"}


def check_pins(lock):
    reviewed = {**CORE, **REGISTRY, "burst": "2.0.0", "mathematics": "1.4.0",
                "graph-authoring": "1.0.0", "render-pipelines.universal-config": "17.7.0"}
    for name, version in reviewed.items():
        entry = lock.get("com.unity." + name, {})
        if entry.get("version") != version:
            raise Blocked(f"Unreviewed version of com.unity.{name}")
    for name, entry in lock.items():
        short = name.removeprefix("com.unity.")
        source = "registry" if short in REGISTRY else "builtin"
        if (not name.startswith("com.unity.") or entry.get("source") != source
                or (source == "builtin" and "url" in entry)
                or (source == "registry" and entry.get("url") != "https://packages.unity.com")):
            raise Blocked("Unreviewed package source")
        for dependency, minimum in entry["dependencies"].items():
            version = lock[dependency]["version"]
            if (not re.fullmatch(r"\d+\.\d+\.\d+", minimum)
                    or tuple(map(int, minimum.split("."))) > tuple(map(int, version.split(".")))):
                raise Blocked("Invalid or unsatisfied package dependency")


def metadata(url):
    with urlopen(url, timeout=15) as response:
        if response.url != url:
            raise Blocked("Unexpected package metadata redirect")
        return response.read().decode()


def compare_public_metadata(lock):
    check_pins(lock)
    for name, version in CORE.items():
        package = "com.unity." + name
        series = version.rsplit(".", 1)[0]
        url = f"https://docs.unity3d.com/Packages/{package}@{series}/changelog/CHANGELOG.html"
        record = re.search(r'thisPackageMetaData\s*=\s*\{\s*name:\s*"([^"]+)",\s*version:\s*"([^"]+)"',
                           metadata(url))
        if not record or record.groups() != (package, version):
            raise Blocked(f"Published documentation changed for {package}. Review the pinned release.")
        print("MATCH  ", package, version, url)
    for name, version in REGISTRY.items():
        package = "com.unity." + name
        url = "https://packages.unity.com/" + package
        record = json.loads(metadata(url))["versions"][version]
        if ((record["name"], record["version"]) != (package, version)
                or record["dependencies"] != lock[package]["dependencies"]):
            raise Blocked(f"Registry metadata changed for {package}")
        print("MATCH  ", package, version, url)
    print("PENDING Verify all built-in dependencies against a clean Headless Editor import.")
