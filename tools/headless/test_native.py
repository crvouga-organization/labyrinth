"""Local-only build controls. No Editor, license, player or network calls."""

import contextlib
import fcntl
import io
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

import native
import retention
import run
import scratch
import turns
from player import build
from player.package import file_digest

sys.path.insert(0, str(native.ROOT / "platform/cloudflare"))
import server_image
import test_server_image
import test_web_player


def results(job):
    _, assembly, required = run.TESTS[job]
    rows = "".join(f'<test-case fullname="{name}" result="Passed"/>' for name in required)
    counts = f'passed="{len(required)}" total="{len(required)}"'
    return (f'<test-run {counts} result="Passed">'
            f'<test-suite type="Assembly" name="{assembly}.dll" result="Passed" {counts}>'
            f'{rows}<output>private test output</output></test-suite></test-run>')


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
            self.assertEqual(native.environment(), {"HOME": str(self.temp), "PATH": os.defpath,
                "UPM_CACHE_ROOT": str(self.temp / ".local/share/labyrinth/upm-cache")})
        with self.assertRaises(KeyError):
            native.arguments("windows", self.temp, "unused", "unused")

    def repository(self):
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
        return build.Checkout.inspect(repo)

    def test_detached_local_export_has_no_prior_build_or_remote(self):
        current = self.repository()
        repo, git = current.root, build.git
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

    def isolated_build(self):
        server, web = test_server_image.ServerImage(), test_web_player.BrowserPlayer()
        with patch.object(server_image, "HERE", self.temp):
            server.setUp()
        web.setUp()
        self.addCleanup(web.doCleanups)
        self.addCleanup(server.doCleanups)
        source = self.repository()
        self.enterContext(patch.object(native, "ROOT", source.root))
        self.enterContext(contextlib.chdir(source.root))
        self.enterContext(contextlib.redirect_stderr(io.StringIO()))
        self.enterContext(patch.object(build, "native_host", return_value="linux"))
        self.enterContext(patch.object(os, "geteuid", return_value=1000))
        self.enterContext(patch.object(native, "installation", return_value=("cli", "editor")))
        self.enterContext(patch.object(run.doctor, "project_lock"))
        self.enterContext(patch.object(turns, "obstacle", return_value=None))
        # Each test chooses where projects are staged, whatever this host has free.
        self.headroom = self.enterContext(patch.object(scratch, "headroom", return_value=0))
        ingredients = run.identity.ingredient_files(web.index.parent)
        islands = run.identity.catalogue_files(server.collection)
        recipe, content = run.identity.source_content(source.trees, islands["islands.index"],
                                                      ingredients["ingredients.index"], False)
        record = dict(format=1, revision=source.revision, content=content, contentInputs=recipe,
                      Ingredients=ingredients, Labyrinth=islands)

        def simulate(command, stage, env, log):
            if command[0] == sys.executable:
                directory = command[-1]
                shutil.copytree(server.collection, directory / "StreamingAssets/Labyrinth")
                shutil.copytree(web.index.parent, directory / "StreamingAssets/Ingredients")
                (directory / "receipt.json").write_text(json.dumps(record))
                return
            job = stage.name
            self.assertIn("-nographics", command)
            self.assertNotIn("-labRelease", command)
            project = command[2]
            evidence = project.parent / "run"
            identity = json.dumps(dict(server.record["identity"], revision=source.revision, content=content))
            resources = project / "Assets/Generated/Resources/Labyrinth"
            if job in ("edit", "play"):
                self.assertNotIn("DISPLAY", env)
                self.assertNotIn("WAYLAND_DISPLAY", env)
                self.assertIn("-noaudio", command)
                self.assertEqual(build.read_json(stage / "build-input.json")["id"], 0)
                self.assertEqual(run.identity.catalogue_files(project / "Assets/StreamingAssets/Labyrinth"), islands)
                self.assertEqual(run.identity.ingredient_files(project / "Assets/StreamingAssets/Ingredients"), ingredients)
                if command[1] == "test":
                    self.assertEqual(command[:3], ["cli", "test", project])
                    self.assertEqual(command[command.index("--mode") + 1], "PlayMode" if job == "play" else "EditMode")
                    self.assertEqual(command[command.index("-assemblyNames") + 1], run.TESTS[job][1])
                    self.assertEqual(command[command.index("-logFile") + 1], stage / f"{job}.log")
                    self.assertEqual(command[command.index("--editor-path") + 1], "editor")
                    self.assertNotIn("-quit", command)
                    self.assertEqual(resources.exists(), job == "play")
                    command[command.index("--output") + 1].write_text(results(job))
                    return
                self.assertEqual(job, "play")
                self.assertEqual(command[command.index("-standaloneBuildSubtarget") + 1], "Player")
                self.assertIn("Labyrinth.Editor.Build.PreparePlay", command)
            else:
                self.assertIn("Labyrinth.Editor.Build." + job.title(), command)
                self.assertEqual("-standaloneBuildSubtarget" in command, job == "server")
                approved = server.server if job == "server" else web.package
                output = project / "Builds" / job.title()
                shutil.copytree(approved, output)
                data = output / "LabyrinthServer_Data" if job == "server" else output
                shutil.rmtree(data / "StreamingAssets")
                shutil.copytree(project / "Assets/StreamingAssets", data / "StreamingAssets")
                report = server.record["build"] if job == "server" else web.job["build"]
                (evidence / "build.json").write_text(json.dumps(dict(report, release=False)))
            self.assertEqual(command[:5], ["cli", "run", project, "--editor-path", "editor"])
            self.assertIn("-labNative", command)
            self.assertFalse(list((project / "Library").iterdir()))
            resources.mkdir(parents=True)
            (resources / "Build.json").write_text(identity)
            (evidence / "identity.json").write_text(identity)
            (resources / "Islands.txt").write_text(recipe["islands.index"])
            (resources / "Ingredients.txt").write_text(recipe["reusable"])

        return self.enterContext(patch.object(native, "invoke", side_effect=simulate))

    def test_editor_modes_use_separate_private_projects_and_real_case_contracts(self):
        invoke = self.isolated_build()
        with patch.dict(os.environ, {"DISPLAY": ":0", "WAYLAND_DISPLAY": "display"}):
            for job in ("edit", "play"):
                invoke.reset_mock()
                report = native.command(["--test", job])
                source = Path(report["source"])
                self.assertEqual(source.parent.parent, native.ROOT / ".local/tests")
                self.assertEqual(invoke.call_count, 3 if job == "play" else 2)
                self.assertEqual(report["passed"], len(run.TESTS[job][2]))
                self.assertEqual(report["assembly"], run.TESTS[job][1] + ".dll")
                self.assertEqual(report["validation"]["id"], 0)
                self.assertEqual("preparedIdentity" in report, job == "play")
                self.assertEqual(report["resultsSha256"], file_digest(source / ".local/headless" / job / "results.xml"))
                self.assertEqual(build.read_json(source.parent / "tests.json"), report)
                self.assertNotIn("private test output", json.dumps(report))
                self.assertFalse((source.parent / "verified.json").exists())
                self.assertFalse(list((source / "Builds").iterdir()))

    def test_invalid_or_incomplete_assembly_xml_is_rejected(self):
        path = self.temp / "results.xml"
        good = results("play")
        for changed in (good.replace("Labyrinth.PlayTests.dll", "Other.dll"),
                        good.replace("Assembly", "TestFixture"),
                        good.replace('passed="4"', 'passed="3"'),
                        good.replace('result="Passed" passed="4"', 'result="Passed" passed="2"'),
                        good.replace("BoardFromDeck", "OtherCase"),
                        good.replace("Passed", "Skipped"), "<invalid>"):
            path.write_text(changed)
            with self.assertRaises(ValueError):
                native.test_result(path, "play")

    def test_play_stops_before_testing_on_stale_xml_or_changed_preparation(self):
        invoke = self.isolated_build()
        normal = invoke.side_effect
        for path in ("results.xml", "run/identity.json", "Project/Packages/packages-lock.json"):
            def change(command, stage, env, log):
                normal(command, stage, env, log)
                if command[0] == "cli":
                    (stage / path).write_text(results("play") if path == "results.xml" else "{}")
            invoke.side_effect = change
            invoke.reset_mock()
            with self.subTest(path=path), self.assertRaises(ValueError):
                native.command(["--test", "play"])
            self.assertEqual(invoke.call_count, 2)
        self.assertFalse(list((native.ROOT / ".local/tests").glob("*/tests.json")))

    def test_matched_products_reopen_through_the_worker_and_fail_on_drift(self):
        invoke = self.isolated_build()
        result = native.command([])
        source = build.Checkout.inspect(Path(result["source"]))
        left, right = [build.read_json(build.receipt_path(source.root, job)) for job in ("server", "web")]
        self.assertEqual(invoke.call_count, 3)
        self.assertEqual(result["identity"]["id"], 0)
        self.assertEqual(result["identity"], left["identity"])
        self.assertFalse(list((source.root / "Builds/Web").rglob("*.island")))
        self.assertEqual(len(list((source.root / "Builds/Server").rglob("*.island"))), 38)
        with self.assertRaisesRegex(ValueError, "identities"):
            native.verify_pair(source, left, dict(right, identity=dict(right["identity"], revision="1" * 40)))
        (source.root / "Builds/Web/Build/Labyrinth.wasm.gz").write_bytes(b"changed")
        with self.assertRaises(ValueError):
            native.verify_pair(source, left, right)

    def test_two_jobs_use_only_the_trusted_caller_and_the_same_bake(self):
        invoke = self.isolated_build()
        result = native.command(["--server-only"])
        source = Path(result["source"])
        self.assertEqual(invoke.call_count, 2)
        self.assertFalse((source / "Builds/Web").exists())
        self.assertFalse((source.parent / "verified.json").exists())
        self.assertEqual(result, build.read_json(source.parent / "server-only.json"))
        git = build.git

        def trusted(directory, *args):
            self.assertEqual(directory, native.ROOT)
            return git(directory, *args)

        with patch.object(build, "git", side_effect=trusted), patch.object(native, "export") as clone, \
                patch.dict(os.environ, {"PATH": str(source / "bin")}):
            pair = native.command(["--finish-web", str(source.relative_to(native.ROOT))])
            clone.assert_not_called()
        self.assertEqual(invoke.call_count, 3)
        self.assertEqual(invoke.call_args.args[1].name, "web")
        self.assertEqual(invoke.call_args.args[2]["PATH"], os.defpath)
        self.assertEqual(result["identity"], pair["identity"])
        self.assertEqual(result["serverSha256"], pair["serverSha256"])
        self.assertEqual(pair, build.read_json(source.parent / "verified.json"))
        with self.assertRaises(ValueError):
            native.command(["--finish-web", str(source)])
        self.assertEqual(invoke.call_count, 3)
        another = native.command(["--server-only"])
        self.assertNotEqual(result["source"], another["source"])
        self.assertEqual(native.command(["--finish-web", another["source"]])["identity"], pair["identity"])

    def test_success_keeps_the_products_and_drops_the_staging(self):
        self.isolated_build()
        source = Path(native.command(["--server-only"])["source"])
        work = source / ".local/headless"
        self.assertTrue((work / "content").is_dir())
        self.assertFalse((work / "server/Project").exists())
        native.command(["--finish-web", str(source)])
        for name in ("content", "server/Project", "web/Project", "server/server-debug"):
            self.assertFalse((work / name).exists(), name)
        for name in ("server.json", "web.json", "server/job.json", "web/job.json"):
            self.assertTrue((work / name).is_file(), name)
        self.assertEqual(sorted(p.name for p in (source / "Builds").iterdir()), ["Server", "Web"])
        usage = build.read_json(source.parent / "usage.json")
        self.assertEqual(set(usage["written"]), {"export", "bake", "server", "web"})
        self.assertGreater(usage["held"], 0)

    def test_content_is_linked_within_one_run_and_a_write_through_a_link_fails(self):
        invoke = self.isolated_build()
        normal = invoke.side_effect
        linked = []

        def change(command, stage, env, log):
            normal(command, stage, env, log)
            if stage.name == "server":
                page = stage / "Project/Assets/StreamingAssets/Labyrinth/0.island"
                linked.append(page.samefile(stage.parent / "content/StreamingAssets/Labyrinth/0.island"))
                page.write_bytes(b"changed")
        invoke.side_effect = change
        with self.assertRaises(ValueError):
            native.command([])
        self.assertEqual(linked, [True])

    def test_project_in_memory_gives_the_same_verified_pair_and_leaves_nothing(self):
        invoke = self.isolated_build()
        disk = native.command([])
        self.headroom.return_value = 1 << 50
        shm = self.temp / "shm"
        shm.mkdir()
        with patch.object(scratch, "SHM", shm), patch.object(scratch, "VALIDATION", (0, 0)):
            memory = native.command(["--rebuild"])
            project = invoke.call_args.args[0][2]
            self.assertTrue(project.is_relative_to(shm))
            for key in ("identity", "serverSha256", "webSha256"):
                self.assertEqual(memory[key], disk[key])
            normal = invoke.side_effect

            def fail(command, stage, env, log):
                normal(command, stage, env, log)
                if stage.name == "web":
                    (command[2] / "Logs").mkdir()
                    (command[2] / "Logs/upm.log").write_text("the reason")
                    raise subprocess.CalledProcessError(1, command)
            invoke.side_effect = fail
            with self.assertRaises(subprocess.CalledProcessError):
                native.command(["--rebuild"])
            self.assertEqual([p.read_text() for p in native.ROOT.glob(
                ".local/pairs/*/Source/.local/headless/web/Project/Logs/upm.log")], ["the reason"])
            self.assertEqual([list(p.iterdir()) for p in shm.iterdir()], [[]])

    def test_failed_run_keeps_its_logs_and_a_bounded_number_stay(self):
        invoke = self.isolated_build()
        normal = invoke.side_effect

        def fail(command, stage, env, log):
            normal(command, stage, env, log)
            if stage.name == "server":
                (stage / "editor.log").write_text("the reason")
                (stage / "Project/Library/cache").touch()
                raise subprocess.CalledProcessError(1, command)
        invoke.side_effect = fail
        for _ in range(retention.KEEP["failed"] + 2):
            with self.assertRaises(subprocess.CalledProcessError):
                native.command([])
        # The fixture's commit was never pushed, so its copies lose only their products.
        copies = sorted((native.ROOT / ".local/pairs").iterdir(), key=lambda p: p.stat().st_mtime)
        for directory in copies:
            work = directory / "Source/.local/headless"
            self.assertEqual((work / "server/editor.log").read_text(), "the reason")
            self.assertFalse((work / "server/Project/Library").exists())
        self.assertEqual([(p / "Source/.local/headless/server/Project").exists() for p in copies],
                         [False] * 2 + [True] * retention.KEEP["failed"])

    def test_verified_pair_is_reused_only_while_it_still_matches(self):
        invoke = self.isolated_build()
        first = native.command([])
        invoke.reset_mock()
        self.assertEqual(native.command([]), first)
        invoke.assert_not_called()
        self.assertNotEqual(native.command(["--rebuild"])["source"], first["source"])
        self.assertEqual(invoke.call_count, 3)
        for directory in (native.ROOT / ".local/pairs").iterdir():
            (directory / "Source/Builds/Web/Build/Labyrinth.wasm.gz").write_bytes(b"changed")
        invoke.reset_mock()
        self.assertNotIn(native.command([])["source"], {first["source"]})
        self.assertEqual(invoke.call_count, 3)

    def test_another_worktree_copies_and_verifies_the_pair_instead_of_building(self):
        invoke = self.isolated_build()
        first = native.command([])
        invoke.reset_mock()
        other = self.temp / "other"
        build.git(native.ROOT, "worktree", "add", "--quiet", "--detach", str(other), "HEAD")
        product = Path("Builds/Web/Build/Labyrinth.wasm.gz")
        with patch.object(native, "ROOT", other), contextlib.chdir(other):
            second = native.command([])
            invoke.assert_not_called()
            self.assertTrue(Path(second["source"]).is_relative_to(other))
            self.assertEqual(dict(second, source=None), dict(first, source=None))
            theirs, mine = [Path(pair["source"]) / product for pair in (first, second)]
            self.assertEqual(mine.read_bytes(), theirs.read_bytes())
            self.assertNotEqual(mine.stat().st_ino, theirs.stat().st_ino)
            self.assertEqual(native.command([]), second)
            # A damaged original is never copied. This worktree builds its own.
            shutil.rmtree(other / ".local/pairs")
            theirs.write_bytes(b"changed")
            third = native.command([])
            self.assertEqual(invoke.call_count, 3)
            self.assertEqual([p.parent for p in (other / ".local/pairs").glob("*/Source")],
                             [Path(third["source"]).parent])

    def test_finish_refuses_a_copy_that_another_run_holds(self):
        invoke = self.isolated_build()
        source = Path(native.command(["--server-only"])["source"])
        invoke.reset_mock()
        handle = retention.lock(source.parent)
        with self.assertRaisesRegex(ValueError, "Another run"):
            native.command(["--finish-web", str(source)])
        os.close(handle)
        native.command(["--finish-web", str(source)])
        self.assertEqual(invoke.call_count, 1)

    def test_projects_sharing_preferences_cannot_write_them_together(self):
        invoke = self.isolated_build()
        env = dict(os.environ, XDG_DATA_HOME=str(self.temp / "data"))
        folder = Path(env["XDG_DATA_HOME"]) / "unity3d"
        folder.mkdir(parents=True)
        prefs = folder / "prefs"
        prefs.write_bytes(b"<unity_prefs></unity_prefs>")
        simulate = invoke.side_effect

        def check_lock(command, *args):
            if command[0] == "cli":
                with (folder / ".labyrinth-editor.lock").open("a") as other, self.assertRaises(BlockingIOError):
                    fcntl.flock(other, fcntl.LOCK_EX | fcntl.LOCK_NB)
            return simulate(command, *args)

        invoke.side_effect = check_lock
        with patch.dict(os.environ, env):
            native.command(["--test", "edit"])
        with native.editor_preferences(env):
            pass
        damaged = prefs.read_bytes() + b"efs>"
        prefs.write_bytes(damaged)
        with self.assertRaisesRegex(ValueError, "Malformed Unity preferences"), native.editor_preferences(env):
            self.fail("launched with damaged preferences")
        self.assertEqual(prefs.read_bytes(), damaged)

    def test_invoke_reports_failure_and_waits_for_cleanup(self):
        with patch.object(native, "host"):
            env = dict(os.environ, HOME=str(self.temp))
            native.invoke(["true"], self.temp, env, self.temp / "good.log")
            with self.assertRaises(subprocess.CalledProcessError):
                native.invoke(["bash", "-c", "echo reason; exit 4"], self.temp, env, self.temp / "bad.log")
        self.assertEqual((self.temp / "bad.log").read_text(), "reason\n")

    def test_finish_stops_before_any_launch_on_one_changed_input(self):
        invoke = self.isolated_build()
        source = Path(native.command(["--server-only"])["source"])
        work = source / ".local/headless"
        invoke.reset_mock()

        def reject(path=source):
            with self.assertRaises((OSError, ValueError)):
                native.command(["--finish-web", str(path)])
            invoke.assert_not_called()

        with patch.object(native, "installation") as check:
            for path in (source / ".git/config", source / ".git/index", source / ".git/HEAD",
                         source / "Assets/script.cs", source / "Packages/packages-lock.json",
                         source / "ProjectSettings/ProjectVersion.txt", work / "server.json",
                         work / "server/job.json", work / "content/receipt.json",
                         work / "content/StreamingAssets/Labyrinth/0.island",
                         next((work / "content/StreamingAssets/Ingredients").glob("*.ingredient")),
                         source / "Builds/Server/LabyrinthServer"):
                with self.subTest(path=path):
                    old = path.read_bytes()
                    path.write_bytes(old + b" ")
                    reject()
                    path.write_bytes(old)
            for path in (source / "Assets/extra.tmp", source / "ignored.py",
                         work / "content/StreamingAssets/surprise", source / "Builds/Web", work / "web.json"):
                with self.subTest(path=path):
                    path.touch()
                    reject()
                    path.unlink()
            receipts = (work / "server.json", work / "server/job.json")
            original = receipts[0].read_bytes()
            for path in receipts:
                path.write_bytes(original + b" ")
            reject()
            for path in receipts:
                path.write_bytes(original)
            script = source / "Assets/script.cs"
            mode = script.stat().st_mode
            script.chmod(mode ^ 0o100)
            reject()
            script.chmod(mode)
            alias = source.parent.with_name(source.parent.name[:-8] + "12345678")
            alias.symlink_to(source.parent)
            reject(alias / "Source")
            reject(source.parent)
            reject(self.temp / "Source")
            with patch.dict(os.environ, {"CI": "true"}):
                reject()
            check.assert_not_called()
        with patch.object(native, "installation", side_effect=ValueError("changed pin")):
            reject()
        build.git(native.ROOT, "-c", "user.name=Test", "-c", "user.email=test@example.invalid",
                  "-c", "commit.gpgsign=false", "commit", "--allow-empty", "--quiet", "-m", "different")
        reject()
