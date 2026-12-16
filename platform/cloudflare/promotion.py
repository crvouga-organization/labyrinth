"""Read-only compatibility checks for an isolated rehearsal. Never advance a channel."""

import json
import re
import subprocess
import sys

from server_image import (CONTRACT, HERE, ROOT, SCRATCH, Checkout, canonical, check_context, check_receipt,
                          context_name, digest, read_receipt, require, unique)

PRIMARY = {"macos-arm64", "linux-x64"}
PLATFORMS = PRIMARY | {"macos-x64", "linux-arm64", "windows-x64"}


def room_configuration(context, receipt):
    """Bind a verified local context to the one Room image in a private copy."""
    check_context(context, receipt)
    config = json.loads((HERE / "wrangler.example.json").read_bytes())
    app, = config["containers"]
    database, = config["d1_databases"]
    require(config["name"] == "labyrinth" and config["main"] == "worker.ts" and
            config["durable_objects"]["bindings"] == [{"name": "ROOMS", "class_name": "Room"}] and
            app["class_name"] == "Room" and app["name"] == "labyrinth-rooms-room" and
            app["scheduling_policy"] == "durable_object" and app["images"] == {"server": {"dockerfile": "./Dockerfile"}} and
            database == {"binding": "TROPHIES", "database_name": "labyrinth-trophies"},
            "Unexpected room service identity")
    app["images"]["server"]["dockerfile"] = f"./target/{context.name}/Dockerfile"
    return config


def inventory(snapshot):
    # The inventory contains digests only. A C# reader must reopen every copy
    # and recompute these facts before any comparison is meaningful.
    require(snapshot["sessions"] == 0 and type(snapshot["sessions"]) is int, "Rooms must be drained")
    require(digest(snapshot["ledger"]), "Missing trophy ledger digest")
    rooms, profiles, writers = {}, {}, {}
    named = False
    for row in snapshot["rooms"]:
        key, seed = row["key"], row["seed"]
        # The one named expedition has no D1 owner and no explicit seed.
        if row["owner"] is None:
            require(not named and seed is None, "Unexpected named expedition")
            named = True
        else:
            require(digest(row["owner"]), "Missing room owner")
        require(digest(key) and key not in rooms and
                (seed is None or (isinstance(seed, str) and re.fullmatch("0|[1-9][0-9]{0,19}", seed)
                                  and int(seed) < 2**64)), "Unknown room ownership or seed")
        require(all(type(row[k]) is int and 0 <= row[k] < 2**53 for k in ("generation", "epoch")),
                "Invalid room generation or writer")
        if row["generation"]:
            require(row["epoch"] and digest(row["chart"]) and digest(row["checkpoint"]),
                    "Missing room recovery evidence")
        else:
            # A room can exist before its first visit, or after publishing
            # just the chart. Do not start it to fill in absent evidence.
            require(row["checkpoint"] is None and (row["chart"] is None or
                    (seed is not None and row["epoch"] and digest(row["chart"]))),
                    "Inconsistent first publication")
        writers[key] = (row["epoch"], row["generation"] > 0)
        rooms[key] = {k: v for k, v in row.items() if k != "epoch"}
    for row in snapshot["profiles"]:
        key = row["key"]
        require(digest(key) and key not in profiles and digest(row["progress"]) and row["platform"] in PLATFORMS,
                "Unknown profile or missing progress")
        profiles[key] = row
    require(canonical(snapshot["counts"]) == canonical({"rooms": len(rooms), "profiles": len(profiles)}),
            "Incomplete installed inventory")
    return canonical([rooms, profiles, snapshot["ledger"]]), writers


def check_promotion(source, context, receipt, evidence):
    # This is a comparison of already authenticated build summaries. It has no
    # signing credentials, service access, installation paths or publish step.
    check_receipt(receipt, source)
    require(receipt["release"], "A validation build cannot advance the channel")
    config = room_configuration(context, receipt)
    candidate = receipt["identity"]
    before, reopened, fresh = (evidence[k] for k in ("installed", "reopened", "rechecked"))
    current = before["identity"]
    require(type(current["id"]) is int and 0 < current["id"] < candidate["id"] and
            digest(current["content"]) and re.fullmatch("[0-9a-f]{40}", current["revision"]) and
            all(type(current[k]) is int and current[k] == v for k, v in CONTRACT.items()),
            "Unknown, incompatible or newer installed build")
    require(canonical(reopened["identity"]) == canonical(candidate) and
            reopened["packageSha256"] == receipt["packageSha256"], "Rehearsal used another server")
    runtime = reopened["runtime"]
    require(runtime["User"] == "65534:65534" and runtime["ReadonlyRootfs"] is True and
            runtime["Tmpfs"] == {"/tmp": SCRATCH} and runtime["platform"] == "linux/amd64" and
            re.fullmatch("sha256:[0-9a-f]{64}", runtime["image"]), "Unexpected isolated runtime")
    require(canonical(fresh["identity"]) == canonical(current), "Channel moved during the rehearsal")
    original, writers = inventory(before)
    restored, replacements = inventory(reopened)
    require(inventory(fresh) == (original, writers), "Installed state changed during the rehearsal")
    require(restored == original and all(replacements[k][0] > epoch if saved else replacements[k][0] == epoch
            for k, (epoch, saved) in writers.items()),
            "Room, profile, ledger or writer recovery mismatch")

    desktops = evidence["desktops"]
    required = PRIMARY | {row["platform"] for row in before["profiles"]}
    require(required <= set(desktops) <= PLATFORMS, "Missing desktop target for an installed profile")
    for platform, manifest in desktops.items():
        require(type(manifest["format"]) is int and manifest["format"] == 2 and
                set(manifest["platforms"]) == {platform} and
                canonical({k: manifest[k] for k in candidate}) == canonical(candidate),
                "Desktop and authority builds differ")
        archive = manifest["platforms"][platform]["archive"]
        require(digest(archive["sha256"]) and type(archive["bytes"]) is int and archive["bytes"] > 0,
                "Missing desktop archive")
    return {"scope": "isolated", "worker": config["name"], "previous": current["id"],
            "candidate": candidate["id"], "desktops": sorted(desktops), **before["counts"]}


if __name__ == "__main__":
    try:
        record = read_receipt(ROOT / ".local/headless/server.json")
        directory = HERE / "target" / context_name(record)
        report = check_promotion(Checkout.inspect(ROOT), directory, record, json.load(sys.stdin, object_pairs_hook=unique))
        print(json.dumps(report))
    except (ValueError, TypeError, KeyError, OSError, subprocess.CalledProcessError) as error:
        raise SystemExit(f"Isolated promotion check failed: {error}")
