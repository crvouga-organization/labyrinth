"""Select old CI-owned desktop files for cleanup after a verified rollout.

GitHub permits 1,000 assets in one release. Keep the live build, every
in-flight upload, and at least 30 prior complete or partial IDs per platform.
https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases
"""
import json
import re
import sys

from desktop import TARGETS


def expired(pages, live):
    if not (0 < live < 2**64):
        raise ValueError("Invalid live build number")
    versions = {name: {} for name in TARGETS}
    for page in pages:
        for asset in page:
            if asset["uploader"]["login"] != "github-actions[bot]":
                continue
            match = re.fullmatch(r"(game|channel)-([1-9][0-9]{0,19})-([a-z0-9-]+)\.(zip|json)", asset["name"])
            if not match:
                continue
            kind, number, target, extension = match.groups()
            if target not in versions or (kind == "game") != (extension == "zip"):
                continue
            if int(number) < live and type(asset["id"]) is int and asset["id"] > 0:
                versions[target].setdefault(int(number), []).append(asset["id"])
    for builds in versions.values():
        for build in sorted(builds)[:-30]:
            yield from builds[build]


if __name__ == "__main__":
    for identity in expired(json.load(sys.stdin), int(sys.argv[1])):
        print(identity)
