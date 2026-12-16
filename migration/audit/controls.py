"""In-memory positive and negative controls for the independent review."""

import gzip
import io
import tarfile
import unittest
import zipfile

import check
import quality


def packed(entries):
    data = io.BytesIO()
    with zipfile.ZipFile(data, "w", zipfile.ZIP_DEFLATED) as package:
        for name, payload in entries.items():
            package.writestr(name, payload)
    return data.getvalue()


def layer(blob):
    data = io.BytesIO()
    with tarfile.open(fileobj=data, mode="w") as archive:
        info = tarfile.TarInfo("./usr/game/harbor.data")
        info.size = len(blob)
        archive.addfile(info, io.BytesIO(blob))
    return gzip.compress(data.getvalue())


def scan(payload):
    contents = quality.Contents(check.inspect)
    contents.scan("delivery", io.BytesIO(payload))
    return contents


class Controls(unittest.TestCase):
    def test_ordinary_game_language_and_required_credits(self):
        check.inspect("Assets/Deck.cs", b"// Cargo in the hold, rust on the hinge, water in the bilge.")
        check.inspect("platform/cloudflare/migrations/0001.sql", b"CREATE TABLE rooms(id integer);")
        check.inspect("NOTICE.md", b"Copyright of the Rust Project Developers.", attribution=True)
        check.inspect("command", b"unity install 6000.7.0f1 --headless -m linux-server")
        self.assertEqual(len(scan(layer(b"sound")).files), 1)

    def test_stale_invocation_and_action(self):
        for name, command in (("command", b"/opt/tool/bin/cargo +stable build -p server"),
                              ("build.py", b'run(["cargo", "test"])'),
                              (".github/workflows/pr.yml", b"uses: Swatinem/rust-cache@v2"),
                              ("Tools/Launch.cs", b"// Previous engine transition notes"),
                              ("README.md", b"See docs/unity-migration.md"),
                              ("renamed.bin", b"pub fn update_world() {}")):
            with self.subTest(name=name), self.assertRaises(ValueError):
                check.inspect(name, command)

    def test_forbidden_installer_and_virtual_display(self):
        for command in (b"unity install 6000.7.0f1", b"xvfb-run Unity -batchmode", b"Unity -batchmode -nographics",
                        b"/tmp/Unity%20Hub.AppImage", b"download https://x/LinuxEditorInstaller/Unity.tar.xz"):
            with self.subTest(command=command), self.assertRaises(ValueError):
                check.inspect("command", command)
        with self.assertRaisesRegex(ValueError, "forbidden"):
            scan(packed({"LinuxEditorInstaller/Unity.tar.xz": b"not headless"}))

    def test_nested_archive_and_renamed_payloads(self):
        for bad in (b"\x7fELF" + bytes(64) + b"rust_eh_personality", b"salt\0MILLi002\0", b"cargo build",
                    b"thumbnail" + bytes(20) + b"\x7fELF" + bytes(64)):
            with self.subTest(blob=bad[:4]), self.assertRaises(ValueError):
                scan(packed({"layers/sha256": layer(bad)}))
        with self.assertRaises(ValueError):
            scan(packed({"../escape": b"hello"}))
        with self.assertRaises(ValueError):
            scan(packed({"textures/sand.wgsl": b"hello"}))

    def test_required_server_and_authority_assemblies(self):
        elf = b"\x7fELF\2\1\1" + bytes(9) + b"\2\0\x3e\0" + bytes(44)
        pe = b"MZ" + bytes(58) + b"\x40\0\0\0PE\0\0" + bytes(64)
        entries = {"UnityPlayer.so": elf, "Managed/Labyrinth.Simulation.dll": pe,
                   "Managed/Labyrinth.Session.dll": pe}
        with self.assertRaisesRegex(ValueError, "missing"):
            scan(packed(entries)).require_product("server")
        entries["LabyrinthServer"] = elf
        scan(packed(entries)).require_product("server")
        entries["Managed/Labyrinth.Player.dll"] = pe
        with self.assertRaisesRegex(ValueError, "contaminated"):
            scan(packed(entries)).require_product("server")

    def test_skipped_and_empty_fixture(self):
        xml = b'<test-run result="Passed" total="1" passed="1"><test-case fullname="Deck" result="Passed"/></test-run>'
        self.assertEqual({"Deck"}, quality.passed_tests(io.BytesIO(xml)))
        for invalid in (xml.replace(b'"Passed"', b'"Skipped"'), xml.replace(b'passed="1"', b'passed="0"'),
                        xml.replace(b'total="1"', b'total="1" skipped="1"'), b'<test-run result="Passed"/>'):
            with self.assertRaises(ValueError):
                quality.passed_tests(io.BytesIO(invalid))

    def test_missing_evidence_and_overlapping_resolutions(self):
        sources = {"a": {"test": "world.repeat", "owner": "survey"}}
        row = dict(target="Assets/World.cs", action="replaced", reason="Compiled survey",
                   paths=["a"], test="world.repeat")
        with self.assertRaises(ValueError):
            check.mapped([row, row], sources, {"Assets/World.cs"}, {})
        case = dict(id="world.repeat", owner="survey", test="Create", result="passed", seconds=3,
                    baseline="Terrain survey", observed="Same bytes", reference="before", artifact="after")
        records = {"before": dict(kind="reference"), "after": dict(kind="observation")}
        check.verify_case(case, "survey", records, {"Create"})
        with self.assertRaises(KeyError):
            check.verify_case(case, "survey", {}, {"Create"})
        with self.assertRaises(ValueError):
            check.verify_case(dict(case, result="skipped"), "survey", records, {"Create"})

    def test_offscreen_or_slow_is_not_acceptance(self):
        metrics = dict(hardware="MacBook Air M5", api="Metal", players=4, onscreen=True, audio=True,
                       release=True, fullVoyage=True, preset="Harbor", physical=[1440, 900], internal=[1440, 900],
                       warmupSeconds=120, durationSeconds=900, fps=60, p50=15, p95=16, p99=16.6,
                       worstFiveSecondsMs=16.4, cpuMs=7, gpuMs=10, residentBytes=1024, startupMs=20, serverHz=30,
                       serverP99=32, bytesPerSecondPerPlayer=45, missedFrames=1, allocationBytes=0, gcMs=0,
                       creationMs=40, streamingStallMs=0)
        quality.measure(metrics)
        for key, value in (("onscreen", False), ("audio", False), ("players", 1), ("fps", 59), ("serverP99", 34)):
            with self.subTest(key=key), self.assertRaises(ValueError):
                quality.measure(dict(metrics, **{key: value}))


def run():
    tests = unittest.defaultTestLoader.loadTestsFromTestCase(Controls)
    return int(not unittest.TextTestRunner().run(tests).wasSuccessful())
