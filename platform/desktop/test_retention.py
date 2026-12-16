"""Synthetic desktop observations. No downloads, signatures or installed files."""

from contextlib import redirect_stderr, redirect_stdout
from copy import deepcopy
from hashlib import sha256
from io import StringIO
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import retention


NOW = 2_000_000_000
BASE = 2**53
CURRENT = BASE + 100
TARGET = "linux-x64"


def encode(record):
    return json.dumps(record, sort_keys=True).encode() + b"\n"


def digest(raw):
    return sha256(raw).hexdigest()


def add_asset(rows, name):
    rows.append({"id": len(rows) + 1, "name": name, "state": "uploaded", "size": 100,
                 "uploader": "github-actions[bot]", "digest": "sha256:" + digest(name.encode())})
    return rows[-1]["digest"][7:]


def evidence(count=33, targets=(TARGET,)):
    assets, records = [], []
    for target in targets:
        for number in [*range(1, count + 1), 94, 95, 96, 99, 100, 101]:
            build = number + BASE
            identity = {"id": build, "protocol": 14, "schema": 1, "generator": 2,
                        "revision": "f" * 40, "content": "a" * 64}
            stem = f"{build}-{target}"
            archive = add_asset(assets, f"game-{stem}.zip")
            proof = add_asset(assets, f"channel-{stem}.json")
            records.append({"identity": identity, "platform": target, "verified": True,
                            "manifestSha256": digest(stem.encode()), "proofSha256": proof,
                            "archive": {"sha256": archive, "bytes": 100}})
    return {"format": 1, "tag": "desktop", "repository": "crvouga-organization/labyrinth",
            "releaseId": 88, "complete": True, "current": CURRENT, "observedAt": NOW,
            "channelSha256": digest(encode({"id": CURRENT})), "published": records,
            "active": [CURRENT, BASE + 96], "pinned": [BASE + 95], "pending": [BASE + 94],
            "rollback": [BASE + 99], "assetCount": len(assets), "assets": assets}


def review(snapshot, channel=None, **options):
    channel = encode({"id": CURRENT}) if channel is None else channel
    inventory = encode(snapshot)
    pins = dict(channel_sha256=digest(channel), inventory_sha256=digest(inventory), now=NOW)
    pins.update(options)
    return retention.plan(channel, inventory, **pins)


def selected(snapshot):
    return [(r["platform"], r["build"] - BASE) for r in review(snapshot)["review"]]


class RetentionTests(unittest.TestCase):
    def test_exact_floor_references_and_future(self):
        for n in (0, 29, 30, 31, 33):
            with self.subTest(previous=n):
                snapshot = evidence(n)
                result = review(snapshot)
                self.assertEqual(result["scope"], "review-only")
                self.assertEqual(result["current"], CURRENT)
                self.assertEqual(result["coverage"][TARGET]["unreferencedKept"], min(30, n))
                self.assertEqual(selected(snapshot), [(TARGET, i) for i in range(1, n - 29)])
        snapshot = evidence()
        for key in ("active", "pinned", "rollback", "pending"):
            with self.subTest(reference=key):
                held = deepcopy(snapshot)
                held[key].append(BASE + 1)
                self.assertEqual(selected(held), [(TARGET, 2), (TARGET, 3)])

    def test_targets_order_and_intact_signed_material(self):
        targets = ("linux-arm64", "linux-x64", "macos-arm64", "macos-x64", "windows-x64")
        snapshot = evidence(31, targets)
        for name in ("current.json", "Labyrinth-linux-x64.zip", "Labyrinth-linux-x64.zip.sigstore.json",
                     "trusted_root.json", "channel.json", "notes.txt", "game-test-linux-x64.zip"):
            add_asset(snapshot["assets"], name)
        snapshot["assetCount"] = len(snapshot["assets"])
        original = deepcopy(snapshot)
        self.assertEqual(selected(snapshot), [(target, 1) for target in targets])
        first = review(snapshot)
        self.assertEqual(snapshot, original)
        self.assertEqual(first, review(snapshot))
        for row in first["review"]:
            self.assertEqual(set(row), {"build", "platform", "archive", "proofSha256"})
        for key in ("assets", "published", "active"):
            snapshot[key].reverse()
        second = review(snapshot)
        self.assertNotEqual(first.pop("inventorySha256"), second.pop("inventorySha256"))
        self.assertEqual(first, second)

    def test_independent_platform_history_and_rollback(self):
        mac = "macos-arm64"
        for omitted in (1, 99, 100):
            with self.subTest(missing=omitted):
                snapshot = evidence(31, (TARGET, mac))
                snapshot["assets"] = [a for a in snapshot["assets"]
                                      if f"-{BASE + omitted}-{mac}." not in a["name"]]
                snapshot["assetCount"] = len(snapshot["assets"])
                snapshot["published"] = [r for r in snapshot["published"]
                                         if (r["identity"]["id"], r["platform"]) != (BASE + omitted, mac)]
                self.assertEqual(selected(snapshot), [(TARGET, 1)])

    def test_missing_member_or_record_preserves_whole_build(self):
        for table in ("assets", "published"):
            with self.subTest(table=table):
                snapshot = evidence(32, ("macos-arm64", TARGET))
                snapshot[table].pop(0)
                snapshot["assetCount"] = len(snapshot["assets"])
                self.assertEqual(selected(snapshot), [(TARGET, 2), ("macos-arm64", 2)])

    def test_partial_unknown_or_modified_pair_cannot_fill_floor(self):
        for key, value in (("uploader", "someone"), ("uploader", None), ("state", "starter"),
                           ("size", 0), ("size", True), ("digest", None), ("digest", "sha256:" + "f" * 64)):
            for index in (2, 3):
                with self.subTest(key=key, value=value, index=index):
                    snapshot = evidence(31)
                    snapshot["assets"][index][key] = value
                    self.assertEqual(selected(snapshot), [])
        snapshot = evidence(31)
        snapshot["assets"][2]["size"] += 1
        self.assertEqual(selected(snapshot), [])
        for name in ("game-0{}-linux-x64.zip", "channel-{}-linux-x64.json.sigstore.json",
                     "channel-{}-linux-x64.zip", "game-{}-unrecognized.zip"):
            with self.subTest(name=name):
                snapshot = evidence(31)
                add_asset(snapshot["assets"], name.format(BASE + 1))
                snapshot["assetCount"] += 1
                self.assertEqual(selected(snapshot), [])

    def test_stale_mismatched_and_unbound_evidence(self):
        snapshot = evidence(1)
        for kwargs in ({"channel_sha256": "0" * 64}, {"inventory_sha256": "0" * 64},
                       {"now": NOW + 301}, {"now": NOW - 1},
                       {"channel": encode({"id": CURRENT - 1})}, {"channel": encode({"id": CURRENT}) + b" "}):
            with self.subTest(kwargs=kwargs), self.assertRaises(ValueError):
                review(snapshot, **kwargs)
        for key, value in (("repository", "elsewhere"), ("tag", "preview"), ("complete", False),
                           ("format", True), ("releaseId", -1), ("current", CURRENT - 1),
                           ("active", []), ("pending", [CURRENT]), ("rollback", []), ("pinned", [True]),
                           ("assetCount", snapshot["assetCount"] - 1), ("observedAt", NOW + 1)):
            with self.subTest(key=key), self.assertRaises(ValueError):
                review(dict(snapshot, **{key: value}))
        for pointer in ({"id": 0}, {"id": -1}, {"id": True}, {"id": 2**63}, {"id": 1.0},
                        {"id": str(CURRENT)}, {"id": CURRENT, "unknown": 1}):
            raw = encode(pointer)
            with self.subTest(pointer=pointer), self.assertRaises(ValueError):
                review(dict(snapshot, current=pointer["id"], channelSha256=digest(raw)), raw)
        with self.assertRaisesRegex(ValueError, "Duplicate"):
            review(snapshot, b'{"id":1,"id":1}')

    def test_duplicate_or_inconsistent_records_fail_closed(self):
        for table in ("published", "active", "assets"):
            with self.subTest(table=table), self.assertRaises(ValueError):
                snapshot = evidence(1)
                snapshot[table].append(snapshot[table][0])
                snapshot["assetCount"] = len(snapshot["assets"])
                review(snapshot)
        for key in ("id", "name"):
            with self.subTest(key=key), self.assertRaises(ValueError):
                snapshot = evidence(1)
                first, second = snapshot["assets"][:2]
                first[key] = second["name"].upper() if key == "name" else second[key]
                review(snapshot)
        for key, value in (("verified", 1), ("verified", False), ("proofSha256", ""),
                           ("platform", "unexpected"), ("archive", {"bytes": False, "sha256": "a" * 64})):
            with self.subTest(key=key), self.assertRaises(ValueError):
                snapshot = evidence(1)
                snapshot["published"][0][key] = value
                review(snapshot)
        snapshot = evidence(1, (TARGET, "macos-arm64"))
        snapshot["published"][0]["identity"]["content"] = "b" * 64
        with self.assertRaisesRegex(ValueError, "Conflicting"):
            review(snapshot)
        snapshot = evidence(1)
        snapshot["assets"][-3]["uploader"] = None
        with self.assertRaisesRegex(ValueError, "current"):
            review(snapshot)

    def test_cli_is_read_only_and_refuses_replacement_before_output(self):
        with TemporaryDirectory() as work, patch("retention.time.time", return_value=NOW):
            directory = Path(work).resolve()
            channel, inventory = directory / "current.json", directory / "inventory.json"
            inputs = {channel: encode({"id": CURRENT}), inventory: encode(evidence(31))}
            for path, raw in inputs.items():
                path.write_bytes(raw)
            args = [str(channel), str(inventory), "--channel-sha256", digest(inputs[channel]),
                    "--inventory-sha256", digest(inputs[inventory])]
            with redirect_stdout(StringIO()) as output:
                retention.main(args)
            self.assertEqual(json.loads(output.getvalue()), review(evidence(31)))
            self.assertEqual({p: p.read_bytes() for p in directory.iterdir()}, inputs)
            for changed in (channel, inventory):
                def concurrent(path, limit):
                    raw = read(path, limit)
                    if path == changed:
                        changed.write_bytes(raw + b" ")
                    return raw

                read = retention.read
                with (self.subTest(file=changed.name), patch("retention.read", side_effect=concurrent),
                      redirect_stdout(StringIO()) as output, redirect_stderr(StringIO()),
                      self.assertRaises(SystemExit) as stopped):
                    retention.main(args)
                self.assertEqual(stopped.exception.code, 1)
                self.assertEqual(output.getvalue(), "")
                changed.write_bytes(inputs[changed])


if __name__ == "__main__":
    unittest.main()
