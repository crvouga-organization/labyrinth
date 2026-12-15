"""Check source ownership without compiling the game, generating content or fetching crates."""
import json
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
import unittest

import content


def reachable(packages, root):
    """Cargo lists the original path even for renamed, optional and target-specific deps."""
    pending = [root]
    seen = set()
    while pending:
        name = pending.pop()
        if name in seen:
            continue
        seen.add(name)
        for dep in packages[name]["dependencies"]:
            if dep.get("path") and dep["kind"] != "dev":
                pending.append(dep["name"])
    return seen


def modules(roots):
    # The pinned Rust formatter resolves out-of-line modules and #[path], even
    # behind target cfgs. Its stdout mode prints a source path before each file.
    output = subprocess.check_output(
        ["rustfmt", "--edition", "2024", "--emit", "stdout", *sorted(roots)],
        cwd=content.ROOT, text=True, encoding="utf-8")
    paths = {Path(line[:-1]).resolve() for line in output.splitlines()
             if line.endswith(".rs:") and Path(line[:-1]).is_absolute()}
    if missing := roots - paths:
        raise ValueError(f"Could not verify Rust module ownership for {missing}")
    return paths


class Systemic(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        metadata = json.loads(subprocess.check_output(
            ["cargo", "metadata", "--format-version", "1", "--locked", "--offline", "--no-deps"],
            cwd=content.ROOT))
        cls.packages = {p["name"]: p for p in metadata["packages"]}
        cls.authority = reachable(cls.packages, "server")
        # The geometry representation and metre survey are pure value
        # contracts shared by readers and compilers. No runtime or renderer
        # dependencies are allowed to hide behind either one.
        cls.contracts = {content.ROOT / "wire/src", content.ROOT / "client/geometry/src"}
        shipping = cls.authority | reachable(cls.packages, "client")
        roots = {
            Path(t["src_path"]).resolve() for name in shipping for t in cls.packages[name]["targets"]
            if not {"test", "bench", "example"}.intersection(t["kind"])
        }
        # The server's isolated, on-demand compiler owns one entry point.
        # Include its build scripts, if any, in the ordinary no-generation rule.
        entry = content.ROOT / "cartography/src/lib.rs"
        roots.remove(entry)
        cls.runtime = modules(roots)
        cls.compiler = modules({entry})

    def test_routes_cannot_drive_authority_even_indirectly(self):
        self.assertFalse(self.authority.intersection({"scenario", "tools", "client"}),
                         "Keep input walks in tests, tools or the client. Use dev-dependencies.")

    def test_an_optional_build_edge_would_expose_the_scenario_library(self):
        packages = dict(self.packages)
        wire = packages["wire"]
        edge = {"name": "scenario", "rename": "walks", "path": "scenario",
                "kind": "build", "optional": True}
        packages["wire"] = dict(wire, dependencies=[*wire["dependencies"], edge])
        self.assertIn("scenario", reachable(packages, "server"))

    def test_generators_stay_out_of_play_and_build_modules(self):
        for path in self.runtime:
            self.assertNotIn("generators", path.relative_to(content.ROOT).parts,
                             f"Runtime reached {path}. Load its validated pack instead.")

    def test_geometry_is_a_value_contract_and_has_no_gameplay_or_engine_dependencies(self):
        self.assertEqual(reachable(self.packages, "lab-paint"), {"lab-paint", "wire"})
        self.assertEqual(reachable(self.packages, "cartography"), {"cartography", "lab-paint", "wire"})
        for name in self.authority - {"cartography", "lab-paint"}:
            for dep in self.packages[name]["dependencies"]:
                if dep["kind"] == "dev":
                    continue
                self.assertNotEqual(dep["name"], "lab-paint")
                if dep["name"] == "cartography":
                    self.assertEqual((name, dep["kind"]), ("server", None))
        self.assertNotIn("cartography", reachable(self.packages, "client"))
        for source in self.runtime:
            if source.is_relative_to(content.ROOT / "client/src"):
                self.assertFalse(any(source.is_relative_to(d) for d in self.contracts))

    def test_in_game_creation_only_uses_seed_dependent_recipes(self):
        # Imported art, media, and the default list of seeds stay offline.
        # Check both directions so adding a spatial bank cannot silently
        # reintroduce a dependency on one of the shipped islands.
        recipes = content.recipes()
        spatial = {k for k, spec in recipes.items() if spec.get("requires")}
        inputs = {p.resolve() for k in spatial for pattern in recipes[k]["inputs"]
                  for p in content.ROOT.glob(pattern)}
        entries = {path for path in self.compiler if not path.is_relative_to(content.ROOT / "cartography")}
        self.assertFalse(entries - inputs, f"Missing from release receipts: {entries - inputs}")
        # Shared helpers like the house survey can belong to a reusable
        # art library. Only its seed-dependent consumers may run in game.
        seen = {p.parent.name for p in entries if p.name == "compile.rs"}
        self.assertEqual(seen, spatial)

    def test_recipe_inputs_separate_shared_facts_from_implementations(self):
        for name, spec in content.recipes().items():
            with self.subTest(pack=name):
                targets = self.packages[spec["package"]]["targets"]
                entries = {Path(t["src_path"]).resolve() for t in targets
                           if "example" in t["kind"] and t["name"] == spec["example"]}
                self.assertEqual(len(entries), 1, "Point the recipe at a Cargo example")
                inputs = {p.resolve() for s in spec["inputs"] for p in content.ROOT.glob(s)}
                self.assertLessEqual(entries, inputs, "Include the compiler entry in the cache key")
                self.assertFalse(modules(entries) & self.runtime,
                                 "Move shared facts to wire and consume its public API")
                for path in inputs:
                    self.assertFalse(path.is_relative_to(content.BUNDLED),
                                     f"{path} would feed a release back into its own build")
                for path in inputs & self.runtime:
                    self.assertTrue(any(path.is_relative_to(d) for d in self.contracts),
                                    f"{path} couples an offline bake to live gameplay or rendering")

    def test_path_attribute_cannot_hide_an_offline_module(self):
        with TemporaryDirectory() as tmp:
            root = Path(tmp).resolve()
            source = root / "lib.rs"
            compiler = root / "generators" / "compile.rs"
            compiler.parent.mkdir()
            compiler.write_text("fn bake() {}")
            source.write_text('#[path = "generators/compile.rs"] mod disguised;')
            self.assertEqual(modules({source}), {source, compiler})


if __name__ == "__main__":
    unittest.main()
