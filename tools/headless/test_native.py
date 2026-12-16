"""Local-only build controls. No Editor, license, player or network calls."""

import json
import os
from pathlib import Path
import shutil
import sys
import tempfile
import unittest
from unittest.mock import patch

import native
import run
from player import build
from player.package import file_digest

sys.path.insert(0, str(native.ROOT / "platform/cloudflare"))
import server_image
import test_server_image
import test_web_player


class NativePair(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.temp = Path(temp.name).resolve()
        self.enterContext(patch.dict(os.environ, dict(HOME=str(self.temp), PATH=os.defpath), clear=True))

    def test_refuse_ci_and_production_before_looking_up_installation(self):
        with patch.object(native, "installation") as check, patch.object(native.Checkout, "inspect") as inspect:
            for key in ("CI", "GITHUB_ACTIONS", "GITHUB_SHA", "GITHUB_WORKFLOW_REF", "BUILD"):
                with patch.dict(os.environ, {key: "1"}), self.assertRaisesRegex(ValueError, "validation only"):
                    native.pair()
            check.assert_not_called()
            inspect.assert_not_called()
        with patch.dict(os.environ, dict(DISPLAY=":0", WAYLAND_DISPLAY="display", UNITY_ARGUMENTS="-labRelease")):
            self.assertEqual(native.environment(), {"HOME": str(self.temp), "PATH": os.defpath})
        with self.assertRaises(KeyError):
            native.arguments("mac", self.temp, "unused", "unused")

    def test_detached_local_export_has_no_prior_build_or_remote(self):
        repo = self.temp / "origin"
        repo.mkdir()
        git = build.git
        git(repo, "init", "--quiet", "--template=")
        for file in ["Assets/script.cs", "Packages/packages-lock.json", "ProjectSettings/ProjectVersion.txt"]:
            path = repo / file
            path.parent.mkdir()
            path.write_text("m_EditorVersion: " + run.policy.VERSION)
        (repo / ".gitignore").write_text("/Library/\n/.local/\n/Builds/\n")
        git(repo, "add", ".")
        git(repo, "-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgsign=false",
            "commit", "--quiet", "-m", "fixture")
        for name in ("Library", ".local", "Builds"):
            (repo / name).mkdir()
            (repo / name / "old").touch()
        current = build.Checkout.inspect(repo)
        frozen = native.export(current, self.temp / "Source")
        self.assertEqual(git(frozen.root, "remote"), "")
        self.assertEqual(git(frozen.root, "rev-parse", "--abbrev-ref", "HEAD"), "HEAD")
        self.assertEqual(current.revision, frozen.revision)
        self.assertFalse(any((frozen.root / p).exists() for p in ("Library", ".local", "Builds")))
        with self.assertRaises(ValueError):
            native.export(current, frozen.root)
        (repo / "unknown").touch()
        with self.assertRaises(ValueError):
            native.export(build.Checkout.inspect(repo), self.temp / "other")

    def test_reject_replaced_cli_editor_module_or_archive(self):
        policy = run.policy
        cli = self.temp / ".local/bin/unity"
        editor = self.temp / "Unity/Hub/Editor" / policy.VERSION / "Editor/Unity"
        metadata = self.temp / f".local/share/labyrinth/unity-personal/headless-{policy.VERSION}.json"
        metadata.parent.mkdir(parents=True)
        module = editor.parent / "Data/PlaybackEngines/WebGLSupport"
        for path in (cli, editor, *(module / name for name in build.WEB_MODULE)):
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text("fixture")
            path.chmod(0o700)
        pin = file_digest(cli)
        record = dict(installation=policy.install_command("server"), editor_sha256=pin,
                      standalone_cli=dict(sha256=pin), archives={})
        for archive in (policy.HEADLESS, policy.module("server")):
            record["archives"][archive.name] = dict(url=policy.DOWNLOAD + archive.path, size=archive.size,
                                                     sha256=build.NATIVE_EDITOR["archives"][archive.name])
        metadata.write_text(json.dumps(record))
        with patch.object(native, "NATIVE_EDITOR", dict(build.NATIVE_EDITOR, cliSha256=pin, editorSha256=pin)), \
                patch.object(native, "WEB_MODULE", dict.fromkeys(build.WEB_MODULE, pin)):
            self.assertEqual(native.installation(run, self.temp), (cli, editor))
            for path in (cli, editor, *(module / name for name in build.WEB_MODULE)):
                path.write_text("other")
                with self.assertRaises(ValueError):
                    native.installation(run, self.temp)
                path.write_text("fixture")
            record["archives"]["headlessEditor"]["url"] = "different"
            metadata.write_text(json.dumps(record))
            with self.assertRaises(ValueError):
                native.installation(run, self.temp)

    def test_matched_products_reopen_through_the_worker_and_fail_on_drift(self):
        server, web = test_server_image.ServerImage(), test_web_player.BrowserPlayer()
        with patch.object(server_image, "HERE", self.temp):
            server.setUp()
        web.setUp()
        self.addCleanup(web.doCleanups)
        self.addCleanup(server.doCleanups)
        source = server.source
        self.enterContext(patch.object(run.doctor, "PROJECT", source.root))
        self.enterContext(patch.object(build, "desktop", return_value="linux"))
        self.enterContext(patch.object(native.Checkout, "inspect", return_value=source))
        self.enterContext(patch.object(native, "installation", return_value=("cli", "editor")))
        for name in run.identity.TREES:
            (source.root / name).mkdir()
        work = source.root / ".local/headless"
        work.mkdir(parents=True)
        stream = work / "content/StreamingAssets"
        shutil.copytree(server.collection, stream / "Labyrinth")
        shutil.copytree(web.index.parent, stream / "Ingredients")
        ingredients = run.identity.ingredient_files(stream / "Ingredients")
        islands = run.identity.catalogue_files(stream / "Labyrinth")
        recipe, content = run.identity.source_content(source.trees, islands["islands.index"],
                                                      ingredients["ingredients.index"], False)
        record = dict(format=1, revision=source.revision, content=content, contentInputs=recipe,
                      Ingredients=ingredients, Labyrinth=islands)
        (work / "content/receipt.json").write_text(json.dumps(record))
        with patch.object(native, "invoke"):
            self.assertEqual(native.bake(source, work, run), record)

        def simulate(command, stage, env, log):
            job = stage.name
            self.assertEqual(command[:5], ["cli", "run", stage / "Project", "--editor-path", "editor"])
            self.assertIn("-nographics", command)
            self.assertIn("-labNative", command)
            self.assertNotIn("-labRelease", command)
            self.assertIn("Labyrinth.Editor.Build." + job.title(), command)
            self.assertEqual("-standaloneBuildSubtarget" in command, job == "server")
            project = stage / "Project"
            self.assertFalse(list((project / "Library").iterdir()))
            evidence = stage / "run"
            approved = server.server if job == "server" else web.package
            output = project / "Builds" / job.title()
            shutil.copytree(approved, output)
            data = output / "LabyrinthServer_Data" if job == "server" else output
            shutil.rmtree(data / "StreamingAssets")
            shutil.copytree(project / "Assets/StreamingAssets", data / "StreamingAssets")
            report = server.record["build"] if job == "server" else web.job["build"]
            (evidence / "build.json").write_text(json.dumps(dict(report, release=False)))
            identity = json.dumps(dict(server.record["identity"], content=content))
            resources = project / "Assets/Generated/Resources/Labyrinth"
            resources.mkdir(parents=True)
            (resources / "Build.json").write_text(identity)
            (evidence / "identity.json").write_text(identity)
            (resources / "Islands.txt").write_text(recipe["islands.index"])
            (resources / "Ingredients.txt").write_text(recipe["reusable"])

        with patch.object(native, "invoke", side_effect=simulate):
            left, right = [native.compile_target(source, job, work, record, run) for job in ("server", "web")]
        result = native.verify_pair(source, left, right)
        self.assertEqual(result["identity"]["id"], 0)
        self.assertEqual(result["identity"]["content"], content)
        self.assertFalse(list((source.root / "Builds/Web").rglob("*.island")))
        self.assertEqual(len(list((source.root / "Builds/Server").rglob("*.island"))), 38)
        with self.assertRaisesRegex(ValueError, "identities"):
            native.verify_pair(source, left, dict(right, identity=dict(right["identity"], revision="1" * 40)))
        (source.root / "Builds/Web/Build/Labyrinth.wasm.gz").write_bytes(b"changed")
        with self.assertRaises(ValueError):
            native.verify_pair(source, left, right)
