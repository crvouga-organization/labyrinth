"""Inert Linux server output, shared by package and handoff tests."""

import json
from pathlib import Path
import tempfile
import unittest

from .server_payload import check_server_runtime


# Independent of the reader. Neither the report nor the package may define the expected set.
SERVER_ASSEMBLIES = ("Labyrinth.Contracts", "Labyrinth.Life", "Labyrinth.Persistence",
                     "Labyrinth.Session", "Labyrinth.Simulation", "Labyrinth.World")


def make_server_payload(server):
    data = server / "LabyrinthServer_Data"
    metadata = data / "il2cpp_data/Metadata/global-metadata.dat"
    metadata.parent.mkdir(parents=True)
    metadata.write_bytes(bytes.fromhex("af1bb1fa") + b"inert")
    shared = b"\x7fELF\x02\x01" + bytes(10) + b"\x03\x00\x3e\x00" + b"inert"
    (server / "GameAssembly.so").write_bytes(shared)
    (server / "UnityPlayer.so").write_bytes(shared)
    names = ["UnityEngine.CoreModule.dll", *(n + ".dll" for n in SERVER_ASSEMBLIES)]
    (data / "ScriptingAssemblies.json").write_text(json.dumps(dict(names=names, types=[2] + [16] * 6)))
    hooks = [dict(assemblyName="Labyrinth.Session", nameSpace="Labyrinth.Session",
                  className=owner, methodName=method, loadTypes=phase)
             for owner, method, phase in (("DedicatedServer", "StartServer", 1), ("SessionStartup", "Install", 3))]
    (data / "RuntimeInitializeOnLoads.json").write_text(json.dumps(dict(root=hooks)))
    return data


class ServerPayload(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.data = make_server_payload(self.root)
        check_server_runtime(self.root)

    def test_requires_each_project_assembly_exactly_once(self):
        path = self.data / "ScriptingAssemblies.json"
        names = json.loads(path.read_bytes())["names"]
        for changed in (names[:-1], names + names[-1:], names + ["Labyrinth.Future.dll"],
                        names + ["labyrinth.Player.dll"], names[:-1] + ["Labyrinth.Art.dll"]):
            path.write_text(json.dumps(dict(names=changed, types=[2] + [16] * (len(changed) - 1))))
            with self.subTest(changed=changed), self.assertRaisesRegex(ValueError, "server assemblies"):
                check_server_runtime(self.root)
        for types in ([2] * (len(names) - 1), [True] + [2] * (len(names) - 1)):
            path.write_text(json.dumps(dict(names=names, types=types)))
            with self.subTest(types=types), self.assertRaisesRegex(ValueError, "assembly table"):
                check_server_runtime(self.root)

    def test_rejects_wrong_assembly_kind_and_non_leaf_names(self):
        path = self.data / "ScriptingAssemblies.json"
        rows = json.loads(path.read_bytes())
        path.write_text(json.dumps(dict(names=rows["names"])))
        with self.assertRaisesRegex(ValueError, "assembly table"):
            check_server_runtime(self.root)
        path.write_text(json.dumps(dict(rows, types=[2] * len(rows["names"]))))
        with self.assertRaisesRegex(ValueError, "server assemblies"):
            check_server_runtime(self.root)
        for name in ("Managed/Labyrinth.Player.dll", "Managed\\Labyrinth.Player.dll", "A\0B.dll", None):
            path.write_text(json.dumps(dict(names=rows["names"] + [name], types=rows["types"] + [2])))
            with self.subTest(name=name), self.assertRaisesRegex(ValueError, "assembly table"):
                check_server_runtime(self.root)

    def test_entry_points_must_run_in_the_right_namespace_and_phase(self):
        path = self.data / "RuntimeInitializeOnLoads.json"
        hooks = json.loads(path.read_bytes())["root"]
        for index, hook in enumerate(hooks):
            path.write_text(json.dumps(dict(root=hooks + [hook])))
            with self.assertRaisesRegex(ValueError, "entry points"):
                check_server_runtime(self.root)
            for key, value in (("loadTypes", True), ("loadTypes", float(hook["loadTypes"])),
                               ("loadTypes", 0), ("nameSpace", "Other"), ("assemblyName", "Other"),
                               ("methodName", "Other"), ("className", "Other")):
                changed = hooks.copy()
                changed[index] = dict(hook, **{key: value})
                path.write_text(json.dumps(dict(root=changed)))
                with self.subTest(index=index, key=key), self.assertRaisesRegex(ValueError, "entry points"):
                    check_server_runtime(self.root)

    def test_mixed_runtime_and_redirected_native_code_are_rejected(self):
        mono = self.data / "MonoBleedingEdge"
        mono.mkdir()
        with self.assertRaisesRegex(ValueError, "Managed server payload"):
            check_server_runtime(self.root)
        mono.rmdir()
        library = self.root / "GameAssembly.so"
        library.unlink()
        library.symlink_to("UnityPlayer.so")
        with self.assertRaisesRegex(ValueError, "GameAssembly"):
            check_server_runtime(self.root)
