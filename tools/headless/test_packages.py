"""Exercise the pinned UPM graph and public metadata comparisons offline."""

from contextlib import redirect_stdout
from io import StringIO
import json
import unittest
from unittest.mock import patch

import doctor
import packages
from policy import Blocked


class PackageTests(unittest.TestCase):
    def setUp(self):
        self.lock = doctor.project_lock(doctor.PROJECT)

    def test_server_import_uses_resolved_versions_and_linux_sysroot(self):
        lock = self.lock
        self.assertEqual(38, len(lock))
        self.assertEqual(18, sum(entry["depth"] == 0 for entry in lock.values()))
        self.assertEqual(7, sum(entry["source"] == "registry" for entry in lock.values()))
        self.assertEqual("1.9.0", lock["com.unity.test-framework"]["version"])
        self.assertEqual("2.1.1", lock["com.unity.ext.nunit"]["version"])
        self.assertEqual("4.0.3", lock["com.unity.scriptablebuildpipeline"]["version"])
        for name in ("sdk.linux-arm64", "sdk.linux-x86_64", "toolchain.linux-x86_64-linux"):
            entry = lock["com.unity." + name]
            self.assertEqual((0, "1.1.1"), (entry["depth"], entry["version"]))
            self.assertEqual({"com.unity.sysroot.base": "1.1.1"}, entry["dependencies"])
        self.assertEqual(1, lock["com.unity.sysroot.base"]["depth"])

    def test_unreviewed_packages_blocked_before_metadata_fetch(self):
        for name, change in (
                ("test-framework", {"version": "1.9.1"}),
                ("scriptablebuildpipeline", {"version": "1.23.1"}),
                ("sdk.linux-arm64", {"source": "builtin"}),
                ("sdk.linux-x86_64", {"url": "https://invalid.invalid"}),
                ("toolchain.linux-x86_64-linux", {"dependencies": {"com.unity.sysroot.base": "1.1.2"}}),
                ("sysroot.base", {"version": "1.1.2"}),
                ("modules.hierarchy", {"dependencies": {"com.unity.unknown": "1.0.0"}})):
            with (self.subTest(package=name), patch.dict(self.lock["com.unity." + name], change),
                  patch.object(packages, "urlopen") as fetch, self.assertRaises(Blocked)):
                packages.compare_public_metadata(self.lock)
            fetch.assert_not_called()

        del self.lock["com.unity.sdk.linux-arm64"]
        with self.assertRaises(Blocked):
            packages.check_pins(self.lock)
        self.lock["com.unity.unknown"] = self.lock["com.unity.modules.ui"]
        with self.assertRaises(Blocked):
            packages.check_pins(self.lock)

    def test_public_changelog_patch_cannot_replace_the_builtin_package(self):
        records = {}
        for name, version in packages.CORE.items():
            series = version.rsplit(".", 1)[0]
            url = f"https://docs.unity3d.com/Packages/com.unity.{name}@{series}/changelog/CHANGELOG.html"
            if name == "test-framework":
                version = "1.9.1"
            records[url] = f'thisPackageMetaData = {{name: "com.unity.{name}", version: "{version}"}}'
        for name, entry in self.lock.items():
            if entry["source"] == "registry":
                records[f"https://packages.unity.com/{name}"] = json.dumps(
                    {"versions": {entry["version"]: dict(entry, name=name)}})
        with patch.object(packages, "metadata", side_effect=records.__getitem__) as read, redirect_stdout(StringIO()):
            packages.compare_public_metadata(self.lock)
            self.assertEqual(set(records), {call.args[0] for call in read.call_args_list})
            self.assertEqual("1.9.0", self.lock["com.unity.test-framework"]["version"])
            records["https://packages.unity.com/com.unity.sysroot.base"] = json.dumps({"versions": {
                "1.1.1": {"name": "com.unity.sysroot.base", "version": "1.1.1", "dependencies": {"extra": "1.0.0"}}
            }})
            with self.assertRaises(Blocked):
                packages.compare_public_metadata(self.lock)
