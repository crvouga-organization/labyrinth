"""Only generated headers, package trees and receipts. No native code runs."""

import copy
from hashlib import sha256
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import promotion
import server_image as image
from player.build import NATIVE_EDITOR
from player.test_catalogue import make_catalogue
from player.test_server_payload import SERVER_ASSEMBLIES, make_server_payload


class ServerImage(unittest.TestCase):
    def setUp(self):
        scratch = image.HERE / "target"
        scratch.mkdir(mode=0o700, exist_ok=True)
        work = tempfile.TemporaryDirectory(dir=scratch)
        self.addCleanup(work.cleanup)
        self.root = Path(work.name)
        self.target = self.root / "contexts"
        self.server = self.root / "Server"
        self.receipt = self.root / "server.json"
        trees = dict.fromkeys(("Assets", "Packages", "ProjectSettings"), "b" * 40)
        self.source = image.Checkout(self.root, "a" * 40, "6000.7.0f1", trees, "c" * 64, False)
        self.data = self.server / "LabyrinthServer_Data"
        self.collection = self.data / "StreamingAssets/Labyrinth"
        make_catalogue(self.collection)
        ingredients = self.data / "StreamingAssets/Ingredients"
        ingredients.mkdir()
        self.index = ingredients / "ingredients.index"
        self.index.write_bytes(b"fixture ingredients")
        for i in range(11):
            payload = f"ingredient {i}".encode()
            self.ingredient = ingredients / (sha256(payload).hexdigest() + ".ingredient")
            self.ingredient.write_bytes(payload)
        self.names = list(SERVER_ASSEMBLIES)
        make_server_payload(self.server)
        header = b"\x7fELF\x02\x01" + bytes(12) + b"\x3e\x00" + b"synthetic"
        self.product = self.server / "LabyrinthServer"
        self.product.write_bytes(header)
        self.product.chmod(0o755)
        self.library = self.data / "Plugins/x86_64/lib_burst_generated.so"
        self.library.parent.mkdir(parents=True)
        self.library.write_bytes(header)
        inputs = {"format": 1, "trees": self.source.trees, "reusable": image.file_digest(self.index),
                  "islands.index": image.file_digest(self.collection / "islands.index")}
        identity = {"id": 0, "revision": self.source.revision, "protocol": 14, "generator": 2, "schema": 1,
                    "content": sha256(json.dumps(inputs, sort_keys=True, separators=(",", ":")).encode()).hexdigest()}
        build = dict(platform="StandaloneLinux64", subtarget="Server", editor=self.source.editor, backend="IL2CPP",
                     output="Builds/Server/LabyrinthServer", release=False, hz=30, protocol=14, generator=2, schema=1,
                     assemblies=self.names, size=100, unityBuildId="d" * 32)
        self.record = dict(job="server", release=False, build=build, identity=identity, contentInputs=inputs,
                           revision=self.source.revision, packagesSha256=self.source.packages, image="sha256:" + "e" * 64,
                           burstLibraries=[self.library.name],
                           executableSha256=image.file_digest(self.product), packageSha256=image.package_digest(self.server))
        self.receipt.write_text(json.dumps(self.record))

    def stage(self):
        return image.stage(self.source, self.server, self.receipt, self.target)[0]

    def test_native_worker_requires_isolation_and_never_creates_an_image_context(self):
        record = dict(self.record, nativeEditor=NATIVE_EDITOR)
        del record["image"]
        self.receipt.write_text(json.dumps(record))

        def loopback():
            return image.stage(self.source, self.server, self.receipt, self.target, loopback=True)[0]

        with patch.dict(os.environ, {"CI": "true"}, clear=True), patch("player.build.desktop", return_value="linux"), \
                patch.object(image.socket, "if_nameindex", return_value=[(1, "lo")]) as interfaces:
            with self.assertRaisesRegex(ValueError, "pinned local"):
                self.stage()
            with patch.dict(os.environ, {"GITHUB_ACTIONS": "true"}), self.assertRaisesRegex(ValueError, "pinned local"):
                loopback()
            for interface_list in ([], [(1, "lo"), (2, "eth0")]):
                interfaces.return_value = interface_list
                with self.assertRaisesRegex(ValueError, "isolated loopback"):
                    loopback()
            self.assertFalse(self.target.exists())
            interfaces.return_value = [(1, "lo")]
            frozen = loopback()
            self.assertRegex(frozen.name, "^loopback-[a-f0-9]{64}$")
            self.assertEqual([frozen / "Server"], list(frozen.iterdir()))
            self.assertEqual(image.package_digest(frozen / "Server"), record["packageSha256"])
            self.assertEqual(loopback(), frozen)
            with self.assertRaisesRegex(ValueError, "context"):
                promotion.room_configuration(frozen, record)
            with self.assertRaisesRegex(ValueError, "pinned local"):
                promotion.check_promotion(self.source, frozen, record, {})
            (frozen / "Dockerfile").write_text("untrusted")
            with self.assertRaisesRegex(ValueError, "loopback server directory"):
                loopback()
            (frozen / "Dockerfile").unlink()
            self.library.write_bytes(b"wrong library")
            with self.assertRaisesRegex(ValueError, "digest"):
                loopback()

    def test_loopback_does_not_relax_receipt_or_image_rules(self):
        with patch.dict(os.environ, {"CI": "true"}, clear=True), patch("player.build.desktop", return_value="linux"), \
                patch.object(image.socket, "if_nameindex", return_value=[(1, "lo")]):
            native = dict(self.record, nativeEditor=NATIVE_EDITOR)
            del native["image"]
            release = dict(native, release=True, build=dict(native["build"], release=True),
                           identity=dict(native["identity"], id=1))
            for case in (dict(native, image=self.record["image"]), release,
                         dict(native, nativeEditor=dict(NATIVE_EDITOR, revision="changed")),
                         dict(native, build=dict(native["build"], assemblies=self.names + ["Labyrinth.Audio"])),
                         dict(native, identity=dict(native["identity"], protocol=0))):
                self.receipt.write_text(json.dumps(case))
                with self.assertRaises(ValueError):
                    image.stage(self.source, self.server, self.receipt, self.target, loopback=True)
                self.assertFalse(self.target.exists())
            self.receipt.write_text(json.dumps(self.record))
            with patch.dict(os.environ, {"GITHUB_ACTIONS": "true"}):
                ordinary = self.stage()
                self.assertEqual(image.stage(self.source, self.server, self.receipt, self.target, loopback=True)[0],
                                 ordinary)
                self.assertTrue((ordinary / "Dockerfile").is_file())

    def test_complete_private_context_and_immutable_retry(self):
        first = self.stage()
        self.assertEqual({"Server", "room.sh", "Dockerfile", ".dockerignore"}, {p.name for p in first.iterdir()})
        self.assertEqual((first / ".dockerignore").read_text().splitlines(),
                         ["*", "!room.sh", "!Server/", "!Server/**"])
        docker = (first / "Dockerfile").read_text()
        self.assertRegex(docker, r"^FROM --platform=linux/amd64 ubuntu:\d+\.\d+@sha256:[0-9a-f]{64}\n")
        self.assertIn("COPY Server/ ./", docker)
        self.assertIn("COPY room.sh /opt/room.sh", docker)
        self.assertIn("test -x /usr/bin/taskset", docker)
        self.assertIn("USER 65534:65534\nEXPOSE 8080", docker)
        self.assertEqual(json.loads(docker.split("ENTRYPOINT ")[1]), [
            "/bin/sh", "/opt/room.sh", "/opt/labyrinth/LabyrinthServer",
            "-batchmode", "-nographics", "-noaudio", "-job-worker-count", "1", "-logFile", "-"])
        self.assertNotIn("LABYRINTH_SEED", docker)
        self.assertEqual(image.RUN_OPTIONS, ["--pull=never", "--platform=linux/amd64", "--read-only",
                                             "--tmpfs=/tmp:rw,nodev,nosuid,size=67108864,mode=1777"])
        self.assertEqual(image.package_digest(first / "Server"), self.record["packageSha256"])
        self.assertEqual(self.stage(), first)
        self.library.write_bytes(b"changed native library")
        with self.assertRaisesRegex(ValueError, "digest"):
            self.stage()
        self.assertEqual(image.package_digest(first / "Server"), self.record["packageSha256"])
        self.assertEqual([first], list(self.target.iterdir()))

    def test_package_and_context_must_both_be_intact(self):
        first = self.stage()
        (first / "Server/UnityPlayer.so").unlink()
        with self.assertRaisesRegex(ValueError, "digest"):
            self.stage()
        (first / "Dockerfile").write_text("different recipe")
        with self.assertRaisesRegex(ValueError, "recipe"):
            self.stage()

    def test_only_the_exact_repository_recipe_and_context_are_accepted(self):
        first = self.stage()
        for name in image.RECIPE:
            with self.subTest(name=name):
                path = first / name
                original = (image.HERE / name).read_bytes()
                self.assertEqual(path.read_bytes(), original)
                path.write_bytes(original + b"\n")
                with self.assertRaisesRegex(ValueError, "recipe"):
                    self.stage()
                path.unlink()
                path.symlink_to(image.HERE / name)
                with self.assertRaisesRegex(ValueError, "link"):
                    self.stage()
                path.unlink()
                path.write_bytes(original)
        (first / "extra").touch()
        with self.assertRaisesRegex(ValueError, "context"):
            self.stage()

    def test_missing_source_is_never_replaced_by_a_previously_staged_copy(self):
        self.stage()
        self.server.rename(self.root / "elsewhere")
        with self.assertRaisesRegex(ValueError, "Missing Builds/Server"):
            self.stage()
        self.server.symlink_to(self.root / "elsewhere", target_is_directory=True)
        with self.assertRaisesRegex(ValueError, "link"):
            self.stage()
        linked = self.target / "linked"
        linked.symlink_to(self.root, target_is_directory=True)
        with self.assertRaisesRegex(ValueError, "link"):
            image.read_receipt(linked / "server.json")

    def test_no_staging_for_a_different_receipt(self):
        for group, field, value in [
                (None, "job", "linux"), (None, "revision", "1" * 40), (None, "packagesSha256", "0" * 64),
                (None, "burstLibraries", None), (None, "burstLibraries", ["plugins/other.so"]),
                ("identity", "id", 1), ("identity", "content", "1" * 64), ("identity", "revision", "d" * 40),
                ("identity", "protocol", 13), ("identity", "schema", True), ("identity", "generator", 3),
                ("contentInputs", "trees", {}), ("contentInputs", "reusable", None),
                ("build", "subtarget", "Player"), ("build", "backend", "Mono2x"),
                ("build", "release", True), ("build", "protocol", 15), ("build", "schema", 2),
                ("build", "generator", 1), ("build", "hz", 60), ("build", "assemblies", ["Labyrinth.Session"]),
                ("build", "assemblies", self.names + ["Labyrinth.Rendering"])]:
            with self.subTest(group=group, field=field):
                changed = copy.deepcopy(self.record)
                (changed[group] if group else changed)[field] = value
                self.receipt.write_text(json.dumps(changed))
                with self.assertRaises(ValueError):
                    self.stage()
                self.assertFalse(self.target.exists())

    def reject_rehashed(self, path, change, reason="."):
        with self.subTest(name=path.name, reason=reason):
            original = path.read_bytes() if path.exists() else None
            if change is None:
                path.unlink()
            else:
                path.write_bytes(change)
            try:
                changed = dict(self.record, packageSha256=image.package_digest(self.server))
                self.receipt.write_text(json.dumps(changed))
                with self.assertRaisesRegex(ValueError, reason):
                    self.stage()
                self.assertEqual([], list(self.target.iterdir()))
            finally:
                if original is None:
                    path.unlink()
                else:
                    path.write_bytes(original)
                self.product.chmod(0o755)

    def test_reject_incomplete_or_wrong_product_even_with_updated_package_digest(self):
        for path, change in [(self.product, None), (self.server / "UnityPlayer.so", b"wrong platform"),
                             (self.library, None), (self.library, b"wrong architecture"),
                             (self.index, b"changed"), (self.ingredient, None), (self.ingredient, b"wrong"),
                             (self.collection / "islands.index", b"different catalogue"),
                             (self.collection / "0.island", None)]:
            self.reject_rehashed(path, change)

    def test_rehashed_package_still_requires_the_native_authority_and_both_startup_hooks(self):
        library = self.server / "GameAssembly.so"
        metadata = self.data / "il2cpp_data/Metadata/global-metadata.dat"
        table = self.data / "ScriptingAssemblies.json"
        methods = self.data / "RuntimeInitializeOnLoads.json"
        hooks = json.loads(methods.read_bytes())["root"]
        rows = json.loads(table.read_bytes())
        rows["names"].remove("Labyrinth.Session.dll")
        rows["types"].pop()
        managed = self.data / "Managed"
        managed.mkdir()
        for path, change, reason in [
                (library, None, "GameAssembly"),
                (library, self.product.read_bytes(), "native Linux x64 game library"),
                (metadata, None, "global-metadata"), (metadata, b"wrong magic", "IL2CPP metadata"),
                (managed / "Labyrinth.Player.dll", b"presentation", "Managed server payload"),
                (table, None, "ScriptingAssemblies"), (table, image.canonical(rows), "server assemblies"),
                (methods, None, "RuntimeInitializeOnLoads"),
                (methods, image.canonical(dict(root=hooks[:1])), "entry points"),
                (methods, image.canonical(dict(root=hooks[1:])), "entry points")]:
            self.reject_rehashed(path, change, reason)

    def test_missing_receipt_and_outside_link_fail_before_publication(self):
        self.receipt.write_text('{"job":"server","job":"server"}')
        with self.assertRaisesRegex(ValueError, "Duplicate"):
            self.stage()
        self.receipt.unlink()
        with self.assertRaisesRegex(ValueError, "receipt"):
            self.stage()
        self.receipt.write_text(json.dumps(self.record))
        (self.server / "outside").symlink_to(self.receipt)
        with self.assertRaisesRegex(ValueError, "link"):
            self.stage()
        self.assertEqual([], list(self.target.iterdir()))

    def candidate(self):
        self.record["release"] = self.record["build"]["release"] = True
        content = sha256(image.canonical(self.record["contentInputs"])).hexdigest()
        self.record["identity"].update(id=9007199254740993, content=content)
        self.receipt.write_text(json.dumps(self.record))
        return self.stage()

    def evidence(self):
        identity = self.record["identity"]
        prior = dict(identity, id=identity["id"] - 1, revision="9" * 40, content="3" * 64)
        room = dict(key="b" * 64, owner="c" * 64, seed=None, chart="d" * 64, checkpoint="e" * 64,
                    generation=78, epoch=4)
        seeded = dict(room, key="a" * 64, seed="18446744073709551615", checkpoint="f" * 64)
        profile = dict(key="8" * 64, platform="windows-x64", progress="1" * 64)
        installed = dict(identity=prior, counts={"rooms": 2, "profiles": 1}, ledger="a" * 64,
                         sessions=0, rooms=[room, seeded], profiles=[profile])
        reopened = copy.deepcopy(installed)
        reopened.update(identity=identity.copy(), packageSha256=self.record["packageSha256"])
        reopened["runtime"] = dict(User="65534:65534", ReadonlyRootfs=True, platform="linux/amd64",
                                   Tmpfs={"/tmp": image.SCRATCH}, image="sha256:" + "2" * 64)
        for record in reopened["rooms"]:
            record["epoch"] += 1
        reopened["rooms"].reverse()
        desktops = {target: dict(identity, format=2, platforms={target: {
            "archive": {"bytes": 512, "sha256": "4" * 64},
        }}) for target in ("macos-arm64", "linux-x64", "windows-x64")}
        return dict(installed=installed, reopened=reopened, rechecked=copy.deepcopy(installed), desktops=desktops)

    def test_local_configuration_changes_only_the_pinned_image_and_cannot_select_validation(self):
        context = self.stage()
        template = image.HERE / "wrangler.example.json"
        expected = json.loads(template.read_bytes())
        config = promotion.room_configuration(context, self.record)
        self.assertEqual(config["containers"][0]["images"]["server"].pop("dockerfile"),
                         f"./target/{context.name}/Dockerfile")
        self.assertEqual(expected["containers"][0]["images"]["server"].pop("dockerfile"), "./Dockerfile")
        self.assertEqual(config, expected)
        with self.assertRaisesRegex(ValueError, "validation"):
            promotion.check_promotion(self.source, context, self.record, {})

    def test_rehearsal_compares_every_issued_room_and_profile_and_never_writes_the_pointer(self):
        context = self.candidate()
        evidence = self.evidence()
        original = copy.deepcopy(evidence)
        result = promotion.check_promotion(self.source, context, self.record, evidence)
        self.assertEqual(result, dict(scope="isolated", worker="labyrinth", previous=9007199254740992,
                                     candidate=9007199254740993, rooms=2, profiles=1,
                                     desktops=["linux-x64", "macos-arm64", "windows-x64"]))
        self.assertEqual(evidence, original)
        self.assertEqual([context], list(self.target.iterdir()))
        for path, change in [
                (("installed", "identity", "id"), 9007199254740993),
                (("installed", "identity", "protocol"), 13),
                (("installed", "identity", "schema"), 2),
                (("installed", "sessions"), 1),
                (("rechecked", "identity", "id"), 9007199254740995),
                (("rechecked", "rooms", 0, "epoch"), 6),
                (("rechecked", "rooms", 0, "generation"), 79),
                (("reopened", "rooms", 0, "epoch"), 4),
                (("reopened", "rooms", 0, "owner"), "1" * 64),
                (("reopened", "rooms", 1, "seed"), "32"),
                (("reopened", "rooms", 1, "checkpoint"), "7" * 64),
                (("reopened", "rooms", 1, "chart"), "9" * 64),
                (("reopened", "rooms", 1, "key"), "a" * 64),
                (("reopened", "profiles"), []),
                (("reopened", "profiles", 0, "progress"), "2" * 64),
                (("reopened", "ledger"), "8" * 64),
                (("reopened", "packageSha256"), "6" * 64),
                (("reopened", "runtime", "User"), "0:0"),
                (("reopened", "runtime", "ReadonlyRootfs"), False),
                (("reopened", "runtime", "Tmpfs"), {}),
                (("desktops", "macos-arm64", "content"), "1" * 64),
                (("desktops", "linux-x64", "generator"), 3),
                (("desktops",), {k: evidence["desktops"][k] for k in promotion.PRIMARY})]:
            with self.subTest(path=path):
                changed = copy.deepcopy(original)
                member = changed
                for key in path[:-1]:
                    member = member[key]
                member[path[-1]] = change
                with self.assertRaises(ValueError):
                    promotion.check_promotion(self.source, context, self.record, changed)
                self.assertEqual(evidence, original)

    def test_unvisited_and_interrupted_rooms_keep_exactly_their_existing_records(self):
        context = self.candidate()
        evidence = self.evidence()
        named = dict(key="0" * 64, owner=None, seed=None, generation=0, epoch=0, chart=None, checkpoint=None)
        interrupted = dict(named, key="4" * 64, owner="a" * 64, epoch=1, seed="0", chart="1" * 64)
        for name in ("installed", "rechecked", "reopened"):
            snapshot = evidence[name]
            snapshot["rooms"].extend([named.copy(), interrupted.copy()])
            snapshot["counts"]["rooms"] += 2
        self.assertEqual(promotion.check_promotion(self.source, context, self.record, evidence)["rooms"], 4)
        evidence["reopened"]["rooms"][-1]["chart"] = None
        with self.assertRaisesRegex(ValueError, "recovery"):
            promotion.check_promotion(self.source, context, self.record, evidence)
