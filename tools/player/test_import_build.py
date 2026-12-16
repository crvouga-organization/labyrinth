"""Exercise the validation package handoff without running an executable."""

from dataclasses import replace
import fcntl
import hashlib
import io
import json
import os
from pathlib import Path
import plistlib
import stat
import tarfile
import tempfile
import unittest
from unittest.mock import patch

from . import build, import_build as importer
from .package import file_digest, package_digest
from .test_catalogue import make_catalogue
from .test_server_payload import SERVER_ASSEMBLIES, make_server_payload


class ImportBuild(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory()
        self.addCleanup(scratch.cleanup)
        self.base = Path(scratch.name).resolve()
        self.root = self.base / "checkout"
        self.root.mkdir()
        self.checkout = build.Checkout(self.root, "a" * 40, "6000.7.0f1",
                                       {k: "b" * 40 for k in ("Assets", "Packages", "ProjectSettings")},
                                       "c" * 64, False)
        self.inspect = self.enterContext(patch.object(build.Checkout, "inspect", return_value=self.checkout))
        self.host = self.enterContext(patch.object(importer, "desktop", return_value="linux"))
        self.artifact = self.base / "validation"
        self.artifact.mkdir()
        self.archive = self.artifact / "player.tar.gz"
        self.record = self.artifact / "receipt.json"

    def make(self, target="linux", marker=b"one"):
        # Header bytes only. No runnable machine code or real profiles.
        folder, name, platform, backend = build.PRODUCTS[target]
        self.target = target
        self.source = Path(tempfile.mkdtemp(dir=self.base)) / folder
        self.destination = self.root / "Builds" / folder
        self.pointer = build.receipt_path(self.root, target)
        self.source.mkdir()
        self.source.chmod(0o750)
        product = self.source / name
        if target == "mac":
            self.host.return_value = "mac"
            contents = product / "Contents"
            self.executable = contents / "MacOS/Labyrinth"
            self.executable.parent.mkdir(parents=True)
            self.executable.write_bytes(bytes.fromhex("cffaedfe0c000001") + marker)
            (contents / "Info.plist").write_bytes(plistlib.dumps({
                "CFBundleIdentifier": "dev.chrisvouga.labyrinth", "CFBundleExecutable": "Labyrinth"}))
            (contents / "libcoreclr.dylib").write_bytes(b"runtime")
            data = contents / "Resources/Data"
        else:
            self.host.return_value = "linux"
            self.executable = product
            self.executable.write_bytes(b"\x7fELF\x02\x01" + bytes(12) + b"\x3e\x00" + marker)
            (self.source / "UnityPlayer.so").write_bytes(b"runtime")
            data = self.source / (name + "_Data")
        self.executable.chmod(0o751)
        self.streaming = data / "StreamingAssets"
        index = self.streaming / "Labyrinth/islands.index"
        make_catalogue(index.parent)
        parts = self.streaming / "Ingredients/ingredients.index"
        parts.parent.mkdir()
        parts.write_bytes(b"fixture ingredients")
        for i in range(11):
            payload = bytes([i])
            (parts.parent / (hashlib.sha256(payload).hexdigest() + ".ingredient")).write_bytes(payload)
        (self.source / "support").mkdir()
        (self.source / "support/current").symlink_to("../" + name)
        recipe = {"format": 1, "trees": self.checkout.trees, "islands.index": file_digest(index),
                  "reusable": file_digest(parts)}
        rules = dict(protocol=14, generator=2, schema=1)
        if target == "server":
            self.assertEqual(backend, "IL2CPP")
            make_server_payload(self.source)
            assemblies = list(SERVER_ASSEMBLIES)
        else:
            assemblies = ["Labyrinth.Session", "Labyrinth.Simulation", "Labyrinth.Player"]
        self.burst = data / ("lib_burst_generated.bundle" if target == "mac" else "lib_burst_generated.so")
        self.burst.write_bytes(self.executable.read_bytes())
        self.job = dict(job=target, burstLibraries=[self.burst.name], revision=self.checkout.revision,
                        release=False, image="sha256:" + "d" * 64,
                        contentInputs=recipe, packagesSha256=self.checkout.packages,
                        executableSha256=file_digest(self.executable),
                        identity=dict(rules, revision=self.checkout.revision, id=0,
                                      content=build.content_digest(recipe, self.checkout.trees)),
                        build=dict(rules, editor=self.checkout.editor, platform=platform, backend=backend,
                                   subtarget="Server" if target == "server" else "Player", release=False,
                                   output=f"Builds/{folder}/{name}", hz=30, unityBuildId="e" * 32, size=1,
                                   assemblies=assemblies))
        self.pack()

    def pack(self):
        with tarfile.open(self.archive, "w:gz") as stream:
            stream.add(self.source, arcname=self.source.name, filter=importer.clean_member)
        self.job["packageSha256"] = package_digest(self.source)
        self.job = importer.receipt(self.checkout, self.target, self.job)
        self.job["archiveSha256"] = file_digest(self.archive)
        self.write(self.job)

    def write(self, job):
        self.record.write_text(json.dumps(job, sort_keys=True) + "\n")
        self.receipt_hash = file_digest(self.record)

    def install(self):
        return importer.install(self.root, self.artifact, self.job["archiveSha256"], self.receipt_hash)

    def test_all_native_targets_open_through_the_launcher_and_preserve_modes(self):
        for target in ("linux", "server", "mac"):
            with self.subTest(target=target):
                self.make(target)
                self.assertEqual(self.install(), target)
                self.assertEqual(file_digest(self.pointer), self.receipt_hash)
                self.assertEqual(build.read_json(self.pointer)["burstLibraries"], [self.burst.name])
                self.assertEqual(stat.S_IMODE(self.destination.stat().st_mode), 0o750)
                self.assertEqual((self.destination / "support/current").readlink(),
                                 (self.source / "support/current").readlink())
                with patch.object(build, "git", return_value=self.checkout.revision):
                    staged = build.Build.stage(self.checkout, target, self.base / "staged")
                self.assertEqual(staged.digest, self.job["packageSha256"])
                self.assertEqual(stat.S_IMODE(staged.executable.stat().st_mode), 0o751)
        self.assertEqual({p.name for p in (self.root / "Builds").iterdir()}, {"Linux", "Mac", "Server"})

    def test_command_uses_only_the_selected_checkout_and_keeps_the_download(self):
        self.make()
        args = [str(self.artifact), "--archive-sha256", self.job["archiveSha256"],
                "--receipt-sha256", self.receipt_hash]
        with patch.object(importer, "ROOT", self.root), patch.object(importer.os, "umask"), \
                patch("sys.stdout", new=io.StringIO()), patch("sys.stderr", new=io.StringIO()):
            self.assertEqual(importer.main([*args[:-1], "not_a_digest"]), 1)
            self.assertFalse(self.destination.exists())
            self.assertEqual(importer.main(args), 0)
        self.assertEqual(file_digest(self.archive), self.job["archiveSha256"])
        self.assertEqual(file_digest(self.record), self.receipt_hash)
        self.assertEqual({p.name for p in self.root.iterdir()}, {"Builds", ".local"})
        self.assertEqual({p.name for p in (self.root / ".local").iterdir()}, {"headless"})

    def test_both_trusted_hashes_and_exact_checkout_required_before_extraction(self):
        self.make()
        with patch.object(importer, "extract") as extract:
            for archive, report in [("0" * 64, self.receipt_hash), (self.job["archiveSha256"], "0" * 64)]:
                with self.assertRaises(ValueError):
                    importer.install(self.root, self.artifact, archive, report)
            for fields in [dict(dirty=True), dict(packages="e" * 64), dict(revision="f" * 40)]:
                self.inspect.return_value = replace(self.checkout, **fields)
                with self.assertRaises(ValueError):
                    self.install()
            self.inspect.return_value = self.checkout
            for fields in [dict(release=True), dict(archiveSha256="a" * 64), dict(extra="unexpected"),
                           dict(identity=dict(self.job["identity"], id=1)), dict(job="windows")]:
                self.write(dict(self.job, **fields))
                with self.assertRaises(ValueError):
                    self.install()
            for target in ("linux", "mac", "server"):
                self.make(target)
                self.host.return_value = "linux" if target == "mac" else "mac"
                with self.assertRaisesRegex(ValueError, "platform"):
                    self.install()
            extract.assert_not_called()
        self.assertEqual(list(self.root.iterdir()), [])

    def test_fresh_archive_digest_cannot_bypass_product_validation(self):
        self.make()
        self.install()
        previous = package_digest(self.destination), file_digest(self.pointer)
        for change in ("header", "index", "payload", "package"):
            with self.subTest(change=change):
                self.make(marker=b"replacement")
                if change == "header":
                    self.executable.write_bytes(b"invalid")
                    self.job["executableSha256"] = file_digest(self.executable)
                elif change == "index":
                    (self.streaming / "Labyrinth/islands.index").write_bytes(b"changed")
                elif change == "payload":
                    next((self.streaming / "Ingredients").glob("*.ingredient")).write_bytes(b"changed")
                self.pack()
                if change == "package":
                    self.write(dict(self.job, packageSha256="0" * 64))
                with self.assertRaises(ValueError):
                    self.install()
                self.assertEqual((package_digest(self.destination), file_digest(self.pointer)), previous)

    def test_fresh_package_hashes_cannot_replace_or_omit_catalogue_pages(self):
        self.make()
        self.install()
        previous = package_digest(self.destination), file_digest(self.pointer)
        for case in ("single page", "missing", "extra", "length", "same size", "link"):
            with self.subTest(case=case):
                self.make(marker=b"replacement")
                collection = self.streaming / "Labyrinth"
                page = collection / "7.island"
                if case == "single page":
                    for other in collection.glob("*.island"):
                        if other != page:
                            other.unlink()
                elif case == "missing":
                    page.unlink()
                elif case == "extra":
                    (collection / "07.island").write_bytes(page.read_bytes())
                elif case == "length":
                    page.write_bytes(page.read_bytes()[:-1])
                elif case == "same size":
                    page.write_bytes((collection / "8.island").read_bytes())
                else:
                    page.rename(self.source / "outside")
                    page.symlink_to(os.path.relpath(self.source / "outside", page.parent))
                self.pack()
                with self.assertRaisesRegex(ValueError, "island"):
                    self.install()
                self.assertEqual((package_digest(self.destination), file_digest(self.pointer)), previous)

    def test_every_target_checks_burst_inventory_before_activation(self):
        for target in ("linux", "mac", "server"):
            self.make(target)
            with self.subTest(target=target):
                absent = dict(self.job)
                del absent["burstLibraries"]
                self.write(absent)
                with patch.object(importer, "extract") as extraction, self.assertRaisesRegex(ValueError, "Burst"):
                    self.install()
                extraction.assert_not_called()
                self.write(dict(self.job, burstLibraries=[]))
                with self.assertRaisesRegex(ValueError, "Burst"):
                    self.install()
                self.burst.write_bytes(b"wrong platform")
                self.pack()
                with self.assertRaisesRegex(ValueError, "native"):
                    self.install()
                self.burst.unlink()
                self.pack()
                with self.assertRaisesRegex(ValueError, "Burst"):
                    self.install()
                self.assertFalse(self.destination.exists())
                self.assertFalse(self.pointer.exists())
                self.job["burstLibraries"] = []
                self.pack()
                self.assertEqual(self.install(), target)
                self.assertEqual(build.read_json(self.pointer)["burstLibraries"], [])

    def test_import_and_local_stage_require_the_native_server_payload(self):
        self.make("server")
        self.install()
        previous = package_digest(self.destination), file_digest(self.pointer)
        code = Path("LabyrinthServer_Data/il2cpp_data/Metadata/global-metadata.dat")
        (self.source / code).write_bytes(b"invalid")
        self.pack()
        with self.assertRaisesRegex(ValueError, "IL2CPP metadata"):
            self.install()
        self.assertEqual((package_digest(self.destination), file_digest(self.pointer)), previous)

        (self.destination / code).write_bytes(b"invalid")
        job = dict(self.job, nativeEditor=build.NATIVE_EDITOR)
        del job["image"]
        self.pointer.write_text(json.dumps(job))
        with patch.dict(os.environ, {}, clear=True), patch.object(build, "desktop", return_value="linux"), \
                patch.object(build, "git", return_value=self.checkout.revision), \
                self.assertRaisesRegex(ValueError, "IL2CPP metadata"):
            build.Build.stage(self.checkout, "server", self.base / "staged", local_server=True)

    def test_restaging_checks_the_frozen_native_inventory(self):
        self.make()
        self.install()
        self.pointer.write_text(json.dumps(dict(self.job, burstLibraries=[])))
        with self.assertRaisesRegex(ValueError, "Burst"):
            build.Build.stage(self.checkout, self.target, self.base / "staged")

    def test_local_server_pin_cannot_travel_with_a_validation_artifact(self):
        self.make("server")
        for mixed in (True, False):
            record = dict(self.job, nativeEditor=build.NATIVE_EDITOR)
            if not mixed:
                del record["image"]
            self.write(record)
            with self.subTest(mixed=mixed), patch.object(importer, "extract") as extract:
                with self.assertRaisesRegex(ValueError, "cannot be packaged"):
                    self.install()
                extract.assert_not_called()
                self.assertFalse(self.pointer.exists())

    def test_only_the_explicit_local_server_check_can_copy_native_output(self):
        self.make("server")
        self.install()
        record = dict(self.job, nativeEditor=build.NATIVE_EDITOR)
        del record["image"]
        self.pointer.write_text(json.dumps(record))
        staging = self.base / "staged"
        with patch.dict(os.environ, {"CI": "true"}, clear=True), patch.object(build, "desktop", return_value="linux"), \
                patch.object(build, "git", return_value=self.checkout.revision):
            with self.assertRaisesRegex(ValueError, "pinned local"):
                build.Build.stage(self.checkout, "server", staging)
            with patch.dict(os.environ, {"GITHUB_ACTIONS": "true"}), self.assertRaisesRegex(ValueError, "pinned local"):
                build.Build.stage(self.checkout, "server", staging, local_server=True)
            self.assertFalse(staging.exists())
            package = build.Build.stage(self.checkout, "server", staging, local_server=True)
            self.assertEqual(package.digest, self.job["packageSha256"])
            self.pointer.write_text(json.dumps(dict(record, burstLibraries=[])))
            with self.assertRaisesRegex(ValueError, "Burst"):
                build.Build.stage(self.checkout, "server", self.base / "other", local_server=True)

    def test_local_pin_checks_editor_archives_host_job_and_accounting(self):
        self.make("server")
        editor = build.NATIVE_EDITOR
        native = dict(self.job, nativeEditor=editor)
        del native["image"]
        with patch.dict(os.environ, {}, clear=True), patch.object(build, "desktop", return_value="linux") as host:
            for field in editor:
                with self.subTest(field=field), self.assertRaises(ValueError):
                    build.check_report(self.checkout, "server", dict(native, nativeEditor=dict(editor, **{field: ""})),
                                       local_server=True)
            for archive in (*editor["archives"], "extra"):
                changed = dict(editor, archives=dict(editor["archives"], **{archive: "0" * 64}))
                with self.subTest(archive=archive), self.assertRaises(ValueError):
                    build.check_report(self.checkout, "server", dict(native, nativeEditor=changed), local_server=True)
            for change in (dict(image=self.job["image"]), dict(image=None), dict(nativeEditor=None),
                           dict(nativeEditor=dict(editor, extra=True)), dict(release=True),
                           dict(identity=dict(native["identity"], id=False)),
                           dict(identity=dict(native["identity"], id=1)),
                           dict(build=dict(native["build"], release=True))):
                with self.subTest(change=list(change)), self.assertRaises(ValueError):
                    build.check_report(self.checkout, "server", dict(native, **change), local_server=True)
            with self.assertRaises(ValueError):
                build.check_builder(replace(self.checkout, editor="new"), native, local_server=True)
            host.return_value = "mac"
            with self.assertRaises(ValueError):
                build.check_report(self.checkout, "server", native, local_server=True)
            host.return_value = "linux"
            for target in ("mac", "linux"):
                self.make(target)
                record = dict(self.job, nativeEditor=editor)
                del record["image"]
                with self.assertRaises(ValueError):
                    build.check_report(self.checkout, target, record, local_server=True)

    def test_failure_before_pointer_commit_and_retry(self):
        self.make()
        self.install()
        previous = package_digest(self.destination), self.pointer.read_bytes()
        self.make(marker=b"two")
        with patch.object(Path, "replace", side_effect=OSError("interrupted")), self.assertRaises(OSError):
            self.install()
        self.assertEqual((package_digest(self.destination), self.pointer.read_bytes()), previous)
        self.install()
        self.assertEqual(package_digest(self.destination), self.job["packageSha256"])
        self.assertEqual(self.pointer.read_bytes(), self.record.read_bytes())

    def test_recover_after_abrupt_stop_on_either_side_of_publication(self):
        for phase in ("old moved", "new moved", "receipt moved"):
            with self.subTest(phase=phase):
                self.make()
                self.install()
                old = package_digest(self.destination), self.pointer.read_bytes()
                self.make(marker=b"two")
                pending = self.pointer.parent / "linux.importing"
                pending.mkdir()
                record = pending / "receipt.json"
                record.write_bytes(self.record.read_bytes())
                self.destination.rename(pending / "previous")
                self.source.rename(pending / "Linux" if phase == "old moved" else self.destination)
                if phase == "receipt moved":
                    record.replace(self.pointer)
                with patch.object(importer, "extract", side_effect=OSError("full")), self.assertRaises(OSError):
                    self.install()
                expected = (self.job["packageSha256"], self.record.read_bytes()) if phase == "receipt moved" else old
                self.assertEqual((package_digest(self.destination), self.pointer.read_bytes()), expected)
                self.assertFalse(pending.exists())

    def test_checkout_movement_and_project_lock_block_import(self):
        self.make()
        self.pointer.parent.mkdir(parents=True)
        with (self.pointer.parent / "project.lock").open("a") as lock:
            fcntl.flock(lock, fcntl.LOCK_EX)
            with self.assertRaises(BlockingIOError):
                self.install()
        self.inspect.side_effect = [self.checkout, replace(self.checkout, revision="0" * 40)]
        with self.assertRaisesRegex(ValueError, "Checkout changed"):
            self.install()
        self.assertFalse(self.destination.exists())
        self.assertFalse(self.pointer.exists())

    def test_linked_artifact_and_linked_output_are_refused(self):
        self.make()
        external = self.base / "outside"
        external.mkdir()
        real = self.archive.rename(external / "player.tar.gz")
        self.archive.symlink_to(real)
        with self.assertRaises(ValueError):
            self.install()
        self.archive.unlink()
        real.rename(self.archive)
        for name in ("Builds", ".local"):
            link = self.root / name
            link.symlink_to(external)
            with self.assertRaises(ValueError):
                self.install()
            link.unlink()
        self.assertEqual(list(external.iterdir()), [])

    def test_low_space_and_unexpected_downloads_leave_no_partial_build(self):
        self.make()
        with patch.object(importer.shutil, "disk_usage") as usage:
            usage.return_value.free = 1
            with self.assertRaisesRegex(ValueError, "space"):
                self.install()
        (self.artifact / "extra").write_bytes(b"unrelated")
        with self.assertRaisesRegex(ValueError, "artifact contents"):
            self.install()
        self.assertFalse(self.destination.exists())
        self.assertFalse(self.pointer.exists())
        self.assertEqual([p.name for p in self.pointer.parent.iterdir()], ["project.lock"])

    def test_wrong_product_and_deferred_links_cannot_redirect_archive_writes(self):
        for name, link in [("Mac/file", None), ("Linux/../out", None),
                           ("Linux/link", "../out"), ("Linux/link", "/tmp"),
                           ("Linux/link", "missing"), ("Linux/link", "inner")]:
            with self.subTest(name=name, link=link), tempfile.TemporaryDirectory(dir=self.base) as tmp:
                directory = Path(tmp)
                with tarfile.open(self.archive, "w:gz") as stream:
                    for item in ("Linux", "Linux/inner"):
                        entry = tarfile.TarInfo(item)
                        entry.type = tarfile.DIRTYPE
                        stream.addfile(entry)
                    member = tarfile.TarInfo(name)
                    if link:
                        member.type, member.linkname = tarfile.SYMTYPE, link
                    stream.addfile(member)
                    if link == "inner":
                        stream.addfile(tarfile.TarInfo("Linux/link/redirected"))
                with self.assertRaises((OSError, ValueError)):
                    importer.extract(self.archive, directory, "linux")
                self.assertFalse((directory / "out").exists())
                self.assertFalse((directory / "Linux/inner/redirected").exists())


if __name__ == "__main__":
    unittest.main()
