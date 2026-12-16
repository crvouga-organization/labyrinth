"""Review older desktop archives from two independently pinned local observations."""

import argparse
from hashlib import sha256
import json
from pathlib import Path
import re
import sys
import time

sys.path.insert(0, str(Path(__file__).resolve().parent))
from artifacts import MAX_ARCHIVE, MAX_PROOF, document, read, require


REPOSITORY = "crvouga-organization/labyrinth"
PLATFORMS = ("linux-arm64", "linux-x64", "macos-arm64", "macos-x64", "windows-x64")
KEEP = 30
MAX_AGE = 300
MAX_INVENTORY = 8 << 20


def positive(value, limit=2**63 - 1):
    return type(value) is int and 0 < value <= limit


def digest(value, length=64):
    return isinstance(value, str) and re.fullmatch(f"[0-9a-f]{{{length}}}", value)


def fields(row, names):
    require(isinstance(row, dict) and row.keys() == set(names.split()), "Unexpected evidence fields")


def pinned(raw, expected, limit):
    require(isinstance(raw, bytes) and 0 < len(raw) <= limit and digest(expected) and
            sha256(raw).hexdigest() == expected, "Evidence differs from the independent digest")
    return document(raw)


def references(snapshot, current):
    protected = {}
    for label in ("active", "pinned", "pending", "rollback"):
        values = snapshot[label]
        require(isinstance(values, list) and all(positive(n) for n in values) and
                len(set(values)) == len(values), "Invalid or repeated release reference")
        protected[label] = set(values)
    require(current in protected["active"] and protected["rollback"] and
            max(protected["rollback"]) < current and
            protected["pending"].isdisjoint(protected["rollback"] | protected["active"]),
            "Missing live or rollback reference, or conflicting pending release")
    return protected


def published(records):
    """Index the authenticated finalization summaries, including both signed digests."""
    require(isinstance(records, list), "Missing publication records")
    releases, identities = {}, {}
    for row in records:
        fields(row, "identity platform archive manifestSha256 proofSha256 verified")
        identity, platform, archive = row["identity"], row["platform"], row["archive"]
        fields(identity, "id revision content protocol generator schema")
        fields(archive, "bytes sha256")
        build = identity["id"]
        require(positive(build) and digest(identity["revision"], 40) and digest(identity["content"]) and
                positive(identity["protocol"], 65535) and positive(identity["schema"], 65535) and
                positive(identity["generator"], 2**31 - 1) and platform in PLATFORMS and
                positive(archive["bytes"], MAX_ARCHIVE) and digest(archive["sha256"]) and
                digest(row["manifestSha256"]) and digest(row["proofSha256"]) and row["verified"] is True,
                "Invalid finalization summary")
        require(identities.setdefault(build, identity) == identity, "Conflicting build identity")
        group = releases.setdefault(build, {})
        require(platform not in group, "Repeated publication")
        group[platform] = row
    return releases


def assets(snapshot):
    rows = snapshot["assets"]
    require(isinstance(rows, list) and positive(snapshot["assetCount"]) and
            len(rows) == snapshot["assetCount"], "Incomplete release inventory")
    names, ids, groups = set(), set(), {}
    for row in rows:
        fields(row, "id name uploader state size digest")
        key, name = row["id"], row["name"]
        require(positive(key) and isinstance(name, str) and 0 < len(name) <= 255 and
                key not in ids and name.casefold() not in names, "Invalid or repeated release asset")
        ids.add(key)
        names.add(name.casefold())
        # Include near matches in the group. A sidecar, partial upload or
        # unknown target holds the entire build even if another pair is valid.
        match = re.match(r"(?:game|channel)-([0-9]+)", name, re.ASCII | re.IGNORECASE)
        if match:
            groups.setdefault(int(match[1]), {})[name] = row
    return groups


def complete(group, releases):
    if len(group) != 2 * len(releases):
        return False
    for platform, row in releases.items():
        stem = f"{row['identity']['id']}-{platform}"
        archive = row["archive"]
        for name, expected, limit, size in (
            (f"channel-{stem}.json", row["proofSha256"], MAX_PROOF, None),
            (f"game-{stem}.zip", archive["sha256"], MAX_ARCHIVE, archive["bytes"]),
        ):
            asset = group.get(name)
            if not (asset and asset["uploader"] == "github-actions[bot]" and asset["state"] == "uploaded"
                    and positive(asset["size"], limit) and (size is None or asset["size"] == size)
                    and asset["digest"] == "sha256:" + expected):
                return False
    return True


def plan(channel, inventory, *, channel_sha256, inventory_sha256, now):
    pointer = pinned(channel, channel_sha256, 1024)
    fields(pointer, "id")
    current = pointer["id"]
    snapshot = pinned(inventory, inventory_sha256, MAX_INVENTORY)
    fields(snapshot, "format repository tag releaseId observedAt current channelSha256 complete "
                     "active pinned pending rollback assetCount assets published")
    require(positive(snapshot["format"], 1) and snapshot["repository"] == REPOSITORY and
            snapshot["tag"] == "desktop" and positive(snapshot["releaseId"]) and snapshot["complete"] is True,
            "Wrong or incomplete desktop release")
    require(positive(current) and positive(snapshot["current"]) and snapshot["current"] == current and
            snapshot["channelSha256"] == channel_sha256, "Channel and inventory disagree")
    require(positive(now) and positive(snapshot["observedAt"]) and
            0 <= now - snapshot["observedAt"] <= MAX_AGE, "Stale or future inventory")
    protected = references(snapshot, current)
    groups = assets(snapshot)
    records = published(snapshot["published"])
    ready = {build for build, rows in records.items() if build not in protected["pending"] and
             complete(groups.get(build, {}), rows)}
    require(current in ready, "Missing a complete current release")

    held = set.union(*protected.values())
    review, coverage = [], {}
    for platform in PLATFORMS:
        supported = {build for build in ready if platform in records[build]}
        rollback = sorted(supported & protected["rollback"])
        previous = sorted(build for build in supported - held if build < current)
        candidates = previous[:-KEEP] if current in supported and rollback else []
        coverage[platform] = {"current": current in supported, "rollback": rollback,
                              "unreferencedKept": len(previous) - len(candidates)}
        for build in candidates:
            row = records[build][platform]
            review.append({"build": build, "platform": platform, "archive": row["archive"],
                           "proofSha256": row["proofSha256"]})
    return {"scope": "review-only", "current": current, "releaseId": snapshot["releaseId"],
            "observedAt": snapshot["observedAt"], "channelSha256": channel_sha256,
            "inventorySha256": inventory_sha256, "coverage": coverage, "review": review}


def inspect(channel, inventory, **pins):
    pointer, snapshot = read(channel, 1024), read(inventory, MAX_INVENTORY)
    result = plan(pointer, snapshot, now=int(time.time()), **pins)
    require(read(inventory, MAX_INVENTORY) == snapshot and read(channel, 1024) == pointer,
            "Evidence changed during review")
    return result


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("channel", type=Path)
    parser.add_argument("inventory", type=Path)
    parser.add_argument("--channel-sha256", required=True)
    parser.add_argument("--inventory-sha256", required=True)
    args = parser.parse_args(argv)
    try:
        result = inspect(**vars(args))
    except (ValueError, OSError, RecursionError):
        parser.exit(1, "Retention review blocked. Check the pinned observations and release records.\n")
    print(json.dumps(result, sort_keys=True))


if __name__ == "__main__":
    main()
