"""Disposable, offline Unity source and URP admission checks."""

import hashlib
from pathlib import Path
import shutil
import tempfile
import unittest
from unittest.mock import patch

import doctor
from policy import Blocked
import run


def sidecar(guid):
    return (f"fileFormatVersion: 2\nguid: {guid}\nNativeFormatImporter:\n"
            "  externalObjects: {}\n  mainObjectFileID: 11400000\n"
            "  userData:\n  assetBundleName:\n  assetBundleVariant:\n")


def settings(profile, first):
    # Exercise both reference tables with a small synthetic settings body.
    result = ("  m_Script: {fileID: 11500000, guid: 2ec995e51a6e251468d2a3fd8a686257, type: 3}\n"
              "  m_EditorClassIdentifier: Unity.RenderPipelines.Universal.Runtime::"
              "UnityEngine.Rendering.Universal.UniversalRenderPipelineGlobalSettings\n"
              f"        m_VolumeProfile: {{fileID: 11400000, guid: {profile}, type: 2}}\n")
    return result + "".join(f"{indent}- rid: {i}\n" for indent in ("      ", "    ")
                            for i in range(first, first + 47))


class ImportTests(unittest.TestCase):
    def setUp(self):
        work = tempfile.TemporaryDirectory()
        self.addCleanup(work.cleanup)
        self.source = Path(work.name) / "source"
        self.project = Path(work.name) / "copy"
        self.enterContext(patch.object(doctor, "PROJECT", self.source))
        for name in ("Assets", "Packages"):
            (self.source / name).mkdir(parents=True)
        (self.source / "Assets/Menu.cs").write_text("class Menu {}")
        (self.source / "Assets/Menu.cs.meta").write_text("guid: " + "c" * 32 + "\nMonoImporter:\n")
        (self.source / "Packages/packages-lock.json").write_text("{}")
        shutil.copytree(self.source, self.project)
        for name in ("Generated", "StreamingAssets"):
            folder = self.project / "Assets" / name
            folder.mkdir()
            (folder / "build").write_text("generated")
        self.profile = self.project / run.PROFILE
        self.settings = self.project / run.GLOBALS
        self.meta = self.profile.with_suffix(".asset.meta")
        self.other = self.settings.with_suffix(".asset.meta")
        self.profile.write_text("  m_EditorClassIdentifier: UnityEngine.Rendering.VolumeProfile\n  components: []\n")
        self.settings.write_text(settings("a" * 32, 100))
        self.meta.write_text(sidecar("a" * 32))
        self.other.write_text(sidecar("b" * 32))
        # Change only the two body fingerprints. Use the same canonical numbering
        # and profile token as the two production imports, independent of the parser.
        self.enterContext(patch.object(run, "PROFILE_SHA256", hashlib.sha256(self.profile.read_bytes()).hexdigest()))
        canonical = settings("<profile>", 0).encode()
        self.enterContext(patch.object(run, "GLOBALS_SHA256", hashlib.sha256(canonical).hexdigest()))

    def reject(self, path, *changes):
        original = path.read_text()
        for changed in changes:
            self.assertNotEqual(original, changed)
            path.write_text(changed)
            with self.subTest(asset=path.name, change=changed[:60]), self.assertRaises(Blocked):
                run.check_import(self.project)
        path.write_text(original)

    def test_complete_set_or_no_urp_products(self):
        run.check_import(self.project)
        self.meta.write_text(sidecar("d" * 32))
        self.settings.write_text(settings("d" * 32, 5000000000000000000))
        run.check_import(self.project)
        for path in (self.profile, self.settings, self.meta, self.other):
            original = path.read_bytes()
            path.unlink()
            with self.subTest(missing=path.name), self.assertRaises(Blocked):
                run.check_import(self.project)
            path.write_bytes(original)
        self.profile.unlink()
        self.meta.unlink()
        with self.assertRaises(Blocked):
            run.check_import(self.project)
        self.settings.unlink()
        self.other.unlink()
        run.check_import(self.project)

    def test_no_extra_products_or_source_exceptions(self):
        for relative in ("Assets/DefaultVolumeProfile-extra.asset", "Assets/Other.asset.meta",
                         "Assets/Extra.cs", "Packages/surprise.json"):
            path = self.project / relative
            path.write_text("extra")
            with self.subTest(unexpected=relative), self.assertRaises(Blocked):
                run.check_import(self.project)
            path.unlink()
        for relative in ("Assets/Menu.cs", "Assets/Menu.cs.meta", "Packages/packages-lock.json"):
            self.reject(self.project / relative, "changed")
        for relative in run.URP_FILES:
            shutil.copyfile(self.project / relative, self.source / relative)
        with self.assertRaises(Blocked):
            run.check_import(self.project)

    def test_wrong_importer_guid_collision_or_unrelated_volume_rejected(self):
        meta = self.meta.read_text()
        self.reject(self.meta, meta.replace("NativeFormat", "Default"), meta + "DefaultImporter:\n",
                    meta.replace("11400000", "0"), sidecar("0" * 32), sidecar("a" * 31), sidecar("A" * 32))
        self.reject(self.other, sidecar("c" * 32), sidecar("a" * 32), sidecar("not-a-guid"),
                    sidecar("2ec995e51a6e251468d2a3fd8a686257"))
        self.reject(self.settings, settings("d" * 32, 100), settings("<profile>", 100))
        self.other.unlink()
        self.other.symlink_to(self.meta)
        with self.assertRaises(Blocked):
            run.check_import(self.project)

    def test_script_class_body_and_managed_reference_changes_rejected(self):
        self.reject(self.profile, self.profile.read_text().replace("VolumeProfile", "Other"))
        body = self.settings.read_text()
        self.reject(self.settings, body.replace("11500000", "0"), body + "--- !u!114 &2\n",
                    body.replace("rid: 100", "rid: 101", 1), body.replace("rid: 100", "rid: 101"),
                    body.replace("rid: 100", "rid: 9223372036854775808"), body.replace("rid: 100", "rid: 0"))

    def test_populated_profile_pins_links_and_fields_across_editor_id_changes(self):
        def profile(ids):
            refs = "".join(f"  - {{fileID: {key}}}\n" for key in ids)
            objects = [(11400000, "components:\n" + refs)]
            objects.extend((key, f"  m_Name: Volume {i}\n") for i, key in enumerate(ids))
            return "%YAML 1.1\n" + "".join(f"--- !u!114 &{key}\n{body}" for key, body in sorted(objects))
        old = profile(range(100, 123))
        new = profile(range(-30, -53, -1))
        with patch.object(run, "POPULATED_PROFILE_SHA256", run.profile_digest(old.encode())):
            self.profile.write_text(new)
            run.check_import(self.project)
            self.reject(self.profile, new.replace("Volume 2", "Volume X"),
                        new.replace("&-30\n", "&-31\n"), new.replace("fileID: -30", "fileID: -31"),
                        new.replace("-30", "-9999999999999999999"),
                        new.replace("fileID: -30", "fileID: -61").replace("fileID: -31", "fileID: -30")
                        .replace("fileID: -61", "fileID: -31"))
