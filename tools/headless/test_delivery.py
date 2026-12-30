"""Exercise the protected candidate path with generated server bytes only."""

from dataclasses import replace
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tarfile
import tempfile
import unittest
from unittest.mock import patch

import delivery
import browser_release
import turns
from player.build import NATIVE_EDITOR, WEB_MODULE
from policy import Blocked
from player.build import receipt_path
from player.package import file_digest
sys.path.insert(0, str(delivery.ROOT / "platform/cloudflare"))
import server_image
import test_server_image
import test_web_player


class Delivery(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        fixture = test_server_image.ServerImage()
        with patch.object(server_image, "HERE", Path(temp.name).resolve()):
            fixture.setUp()
        self.addCleanup(fixture.doCleanups)
        self.source = fixture.source
        self.root = fixture.root
        self.job = fixture.record
        self.job["release"] = self.job["build"]["release"] = True
        self.job["identity"]["id"] = 721002
        self.recipe = dict(format=1, revision=self.source.revision, content=self.job["identity"]["content"],
                           contentInputs=self.job["contentInputs"])
        env = dict(GITHUB_WORKFLOW_REF=delivery.identity.DEPLOY, GITHUB_REF="refs/heads/main",
                   GITHUB_WORKFLOW_SHA=self.source.revision, GITHUB_SHA=self.source.revision,
                   GITHUB_REF_PROTECTED="true", GITHUB_EVENT_NAME="push", GITHUB_RUN_ID="721",
                   GITHUB_RUN_ATTEMPT="2", LABYRINTH_PREVIOUS_RELEASE_ID="718002", RELEASE_GROUP="org/Private",
                   BUILD="721002", EXPECTED_CONTENT=self.recipe["content"])
        self.enterContext(patch.dict(os.environ, env, clear=True))
        self.enterContext(patch.object(delivery.Checkout, "inspect", return_value=self.source))
        self.pointer = receipt_path(self.root, "server")
        self.pointer.parent.mkdir(parents=True)
        (self.root / "Builds").mkdir()
        fixture.server.rename(self.root / "Builds/Server")

    def test_preparation_covers_only_the_browser_pair_and_rejects_drift(self):
        with patch.object(delivery.policy, "module", wraps=delivery.policy.module) as module:
            seq = delivery.prepare(self.source, self.recipe)
            self.assertEqual(seq, dict(id=721002, group="org/Private", content=self.recipe["content"],
                                       previous="718002"))
            self.assertEqual([c.args[0] for c in module.call_args_list], ["server", "web"])
            self.assertTrue(all(c.kwargs == {"release": True} for c in module.call_args_list))
        for key, value in (("RELEASE_GROUP", "Default"), ("RELEASE_GROUP", "org/Default"),
                           ("RELEASE_GROUP", "Name\nkey=bad"), ("LABYRINTH_PREVIOUS_RELEASE_ID", "721002"),
                           ("GITHUB_WORKFLOW_SHA", "d" * 40), ("GITHUB_REF_PROTECTED", "false")):
            with self.subTest(key=key), patch.dict(os.environ, {key: value}), self.assertRaises((ValueError, Blocked)):
                delivery.prepare(self.source, self.recipe)
        with self.assertRaises(ValueError):
            delivery.prepare(self.source, dict(self.recipe, content="1" * 64))
        with patch.dict(delivery.policy.TARGETS, {"server": delivery.policy.TARGETS["server"]}, clear=True), \
                self.assertRaises(Blocked):
            delivery.prepare(self.source, self.recipe)
        for target in ("linux", "mac"):
            with self.subTest(target=target), self.assertRaisesRegex(ValueError, "delivery"):
                delivery.package(self.source, target, self.root)

    def test_browser_pair_requires_success_on_current_protected_main(self):
        repo = browser_release.REPO
        branch = dict(protected=True, commit=dict(sha=self.source.revision))
        run = dict(id=721, head_sha=self.source.revision, head_branch="main", event="push",
                   path=".github/workflows/deploy.yml", repository=dict(full_name=repo),
                   head_repository=dict(full_name=repo), status="completed", conclusion="success", run_attempt=2)
        job = dict(head_sha=self.source.revision, conclusion="success",
                   name="Browser reservation 721002 " + self.recipe["content"])
        with patch.dict(os.environ, GITHUB_ACTIONS="true", GITHUB_REPOSITORY=repo):
            expected = browser_release.reserve(self.source, self.recipe)
        with patch.object(browser_release, "api", side_effect=[branch, run, dict(jobs=[job])]):
            self.assertEqual(browser_release.reservation(self.source, "721"), expected)
        for target, fields in [(branch, dict(protected=False)), (run, dict(event="pull_request")),
                               (run, dict(head_sha="e" * 40)), (run, dict(conclusion="failure")),
                               (run, dict(run_attempt=3)), (job, dict(conclusion="skipped"))]:
            with patch.dict(target, fields), patch.object(browser_release, "api",
                    side_effect=[branch, run, dict(jobs=[job])]), self.assertRaises(ValueError):
                browser_release.reservation(self.source, "721")

    def test_homelab_build_requires_the_protected_workflow_and_attempt(self):
        with patch.dict(os.environ, GITHUB_ACTIONS="true", GITHUB_REPOSITORY=browser_release.REPO,
                        GITHUB_EVENT_NAME="workflow_dispatch", RUNNER_ENVIRONMENT="self-hosted",
                        RUNNER_ARCH="X64"):
            plan = browser_release.ci_plan(self.source)
            self.assertEqual(plan, dict(id=721002, content=self.recipe["content"],
                                        revision=self.source.revision))
            for key, value in (("GITHUB_REF", "refs/heads/feature"), ("GITHUB_REF_PROTECTED", "false"),
                               ("GITHUB_WORKFLOW_SHA", "d" * 40), ("GITHUB_EVENT_NAME", "pull_request"),
                               ("RUNNER_ENVIRONMENT", "github-hosted"), ("RUNNER_ARCH", "ARM64"),
                               ("GITHUB_RUN_ATTEMPT", "1"), ("LABYRINTH_PREVIOUS_RELEASE_ID", "721002")):
                with self.subTest(key=key), patch.dict(os.environ, {key: value}), self.assertRaises(ValueError):
                    browser_release.ci_plan(self.source)

    def test_stale_runner_sign_in_survives_the_isolated_build_boundary(self):
        native = browser_release.native
        with patch.object(browser_release, "compile_pair", side_effect=native.SignInRequired()), self.assertRaises(SystemExit) as stop:
            browser_release.compile_isolated("{}", self.root)
        self.assertEqual(stop.exception.code, 77)
        with patch.dict(os.environ, HOME=str(self.root), GH_TOKEN="private"), patch.object(
                subprocess, "check_output", side_effect=subprocess.CalledProcessError(77, "build")) as build:
            with self.assertRaisesRegex(native.SignInRequired, "ERR_UPM_UNAUTHORIZED"):
                browser_release.ci_build(self.source, self.root, {})
            self.assertNotIn("GH_TOKEN", build.call_args.kwargs["env"])

    def test_publisher_build_waits_for_its_turn_and_drops_a_replaced_commit(self):
        plan, moved, failure = dict(id=721002), ValueError("moved"), subprocess.CalledProcessError(1, "gh")
        for answers, started, targets, error in (
                ([plan] * 5, True, ["server", "web"], None),
                ([plan, moved], True, [], ValueError),                       # While it waited.
                ([plan, plan, plan, moved], True, ["server"], ValueError),   # During the first target.
                ([plan, failure, failure, failure, plan], True, ["server", "web"], None),
                ([plan, plan, plan, plan, failure], True, ["server", "web"], subprocess.CalledProcessError),
                ([plan], False, [], turns.Busy)):
            with self.subTest(answers=answers), tempfile.TemporaryDirectory() as home, \
                    patch.dict(os.environ, dict(HOME=home), clear=True), \
                    patch.object(turns, "obstacle", return_value=None if started else "io pressure is 69%"), \
                    patch.object(browser_release, "WAIT", 0), patch.object(browser_release, "ROOT", self.root), \
                    patch.object(browser_release, "reservation", side_effect=answers) as asked, \
                    patch.object(browser_release.native, "host"):
                built = []

                def compile_pair(source, plan, base, still_current):
                    # The queue sees this release for as long as it compiles.
                    rows = [json.loads(path.read_text()) for path in turns.folder().glob("*.job")]
                    self.assertEqual([(row["kind"], row["label"]) for row in rows], [("unity", "release 721002")])
                    self.assertIsNotNone(rows[0]["started"])
                    still_current()
                    for target in delivery.TARGETS:
                        still_current()
                        built.append(target)
                    return "built"

                with patch.object(browser_release, "compile_pair", compile_pair):
                    if error:
                        with self.assertRaises(error):
                            browser_release.build(self.source, "721")
                    else:
                        self.assertEqual(browser_release.build(self.source, "721"), "built")
                self.assertEqual(built, targets)
                self.assertEqual(asked.call_count, len(answers))
                self.assertEqual(list(turns.folder().glob("*.job")), [])

    def test_replaced_commit_stops_the_real_compile_between_targets(self):
        native = browser_release.native
        plan = dict(id=721002, content=self.recipe["content"])
        answers = iter([None, None, ValueError("moved")])

        def still_current():
            if error := next(answers):
                raise error

        base = self.root / "release"

        def package(source, target, folder, reservation):
            (folder / "candidate").mkdir()

        with patch.object(native, "host"), patch.object(native, "installation"), \
                patch.object(native, "export", return_value=replace(self.source, root=self.root / "copy")), \
                patch.object(native.run.doctor, "project_lock"), \
                patch.object(native, "bake", return_value=self.recipe), \
                patch.object(native, "compile_target") as compiled, patch.object(delivery, "package", package), \
                self.assertRaisesRegex(ValueError, "moved"):
            browser_release.compile_pair(self.source, plan, base, still_current)
        self.assertEqual([call.args[1] for call in compiled.call_args_list], ["server"])

    def test_browser_host_handoff_binds_all_four_private_files(self):
        self.browser_handoff(True)

    def test_browser_candidate_uses_the_release_stager_and_only_web_files(self):
        web = test_web_player.BrowserPlayer()
        web.setUp()
        self.addCleanup(web.doCleanups)
        web.job["identity"]["id"] = 721002
        os.environ["EXPECTED_CONTENT"] = web.job["identity"]["content"]
        product = self.root / "Builds/Web"
        web.package.rename(product)
        pointer = receipt_path(self.root, "web")
        pointer.write_text(json.dumps(web.job))
        archive = self.root / "candidate/product.tar.gz"
        wasm = product / "Build" / web.wasm.name
        original = wasm.read_bytes()
        wasm.write_bytes(original + b"tampered")
        with self.assertRaises(ValueError):
            delivery.package(self.source, "web", self.root)
        self.assertFalse(archive.exists())
        wasm.write_bytes(original)
        output = delivery.package(self.source, "web", self.root)
        self.assertEqual(output, dict(archive_sha256=file_digest(archive), receipt_sha256=file_digest(pointer)))
        with tarfile.open(archive) as bundle:
            self.assertTrue(bundle.getmember("Web/Build/" + web.wasm.name).isfile())
            self.assertTrue(all(Path(m.name).parts[0] == "Web" for m in bundle))

    def package(self):
        self.pointer.write_text(json.dumps(self.job))
        return delivery.package(self.source, "server", self.root)

    def test_browser_pair_reopens_only_with_both_independent_digests(self):
        self.browser_handoff(False)

    def test_push_reopens_the_builder_draft_for_this_attempt_only(self):
        self.browser_handoff(True, push=True)

    def browser_handoff(self, personal, push=False):
        web = test_web_player.BrowserPlayer()
        web.setUp()
        self.addCleanup(web.doCleanups)
        builds = self.root / "Builds"
        server = builds / "Server"
        assets = server / "LabyrinthServer_Data/StreamingAssets"
        shutil.copyfile(assets / "Labyrinth/islands.index", web.package / "StreamingAssets/Labyrinth/islands.index")
        shutil.copyfile(web.index, assets / "Ingredients/ingredients.index")
        recipe = self.job["contentInputs"]
        recipe["reusable"] = file_digest(web.index)
        self.job["identity"]["content"] = delivery.content_digest(recipe, self.source.trees)
        os.environ["EXPECTED_CONTENT"] = self.job["identity"]["content"]
        self.job["packageSha256"] = server_image.package_digest(server)
        web.job.update(identity=self.job["identity"], contentInputs=recipe,
                       packageSha256=server_image.package_digest(web.package))
        web.package.rename(builds / "Web")
        artifacts = self.root / "handoff"
        artifacts.mkdir()
        plan = {k: self.job["identity"][k] for k in ("id", "revision", "content")} if personal else None
        for target, job in (("server", self.job), ("web", web.job)):
            if personal:
                del job["image"]
                job.update(browserEditor=NATIVE_EDITOR, reservation=721)
                if target == "web":
                    job["webModule"] = WEB_MODULE
                for change in (dict(reservation=722), dict(release=False), dict(nativeEditor=NATIVE_EDITOR),
                               dict(browserEditor={}), dict(image="sha256:" + "a" * 64)):
                    with self.assertRaises(ValueError):
                        delivery.verify(self.source, target, dict(job, **change), builds / target.title(),
                                        reservation=plan)
            receipt_path(self.root, target).write_text(json.dumps(job))
            pins = delivery.package(self.source, target, self.root, reservation=plan)
            (self.root / "candidate").rename(artifacts / target)
            for name, value in pins.items():
                os.environ[(target + "_" + name).upper()] = value
        shutil.rmtree(builds)
        shutil.rmtree(self.pointer.parent)
        for name in ("SERVER_ARCHIVE_SHA256", "SERVER_RECEIPT_SHA256", "WEB_ARCHIVE_SHA256",
                     "WEB_RECEIPT_SHA256", "EXPECTED_CONTENT"):
            with self.subTest(name=name), patch.dict(os.environ, {name: "0" * 64}), self.assertRaises(ValueError):
                delivery.restore_browser(self.source, artifacts)
            self.assertFalse(builds.exists() or self.pointer.parent.exists())
        if personal:
            original, digest = browser_release.inventory(artifacts)
            data = {(t + "-" + f): (artifacts / t / f).read_bytes()
                    for t in ("server", "web") for f in browser_release.FILES}
            assets = [dict(name=k, id=i, size=len(v), state="uploaded") for i, (k, v) in enumerate(data.items(), 1)]
            draft = dict(draft=True, target_commitish=self.source.revision, tag_name="browser-intake-721002",
                         author=dict(login="owner"), assets=assets)

            def api(path, stream=None):
                if stream is None:
                    return draft
                stream.write(data[assets[int(path.split("/")[-1]) - 1]["name"]])

            self.enterContext(patch.object(browser_release, "api", api))
            if push:
                self.enterContext(patch.dict(os.environ, GITHUB_ACTIONS="true", GITHUB_REPOSITORY=browser_release.REPO,
                                             HANDOFF=digest, DRAFT="99", RUNNER_ARCH="X64",
                                             RUNNER_ENVIRONMENT="self-hosted"))
                self.enterContext(patch.object(browser_release, "ROOT", self.root))
                head = self.enterContext(patch.object(browser_release.publisher, "check_main"))
                upload = self.enterContext(patch.object(browser_release.publisher, "upload",
                    side_effect=lambda state, folder, checkpoint: state.update(draft=99)))
                self.assertEqual(browser_release.ci_plan(self.source), plan)
                with patch.dict(os.environ, HANDOFF="0" * 64), self.assertRaises(ValueError):
                    browser_release.ci_upload(self.source, self.root, plan)
                upload.assert_not_called()
                self.assertEqual(browser_release.ci_upload(self.source, self.root, plan), dict(draft=99))
                self.assertEqual(upload.call_args.args[1], artifacts)
                os.environ["RUNNER_ENVIRONMENT"] = "github-hosted"
                destination = self.root / "review"
                destination.mkdir()
                with self.assertRaisesRegex(ValueError, "Wrong handoff draft"):
                    browser_release.restore(self.source, destination)
                draft["author"]["login"] = "github-actions[bot]"
                head.side_effect = ValueError("The release is no longer on main")
                with self.assertRaisesRegex(ValueError, "no longer on main"):
                    browser_release.restore(self.source, destination)
                head.side_effect = None
                for change in (dict(GITHUB_RUN_ATTEMPT="3"), dict(LABYRINTH_PREVIOUS_RELEASE_ID="721002"),
                               dict(GITHUB_EVENT_NAME="pull_request")):
                    with patch.dict(os.environ, change), self.assertRaises((Blocked, ValueError)):
                        browser_release.restore(self.source, destination)
                checked = browser_release.restore(self.source, destination)
                self.assertEqual(checked["id"], plan["id"])
            else:
                os.environ.update(GITHUB_ACTOR="owner", GITHUB_EVENT_NAME="workflow_dispatch")
                with self.assertRaises(ValueError):
                    browser_release.download(plan, "99", self.root / "wrong", "0" * 64)
                target = self.root / "verified"
                pins = browser_release.download(plan, "99", target, digest)
                self.assertEqual(pins, original)
                checked = delivery.restore_browser(self.source, target, reservation=plan, digests=pins)
        else:
            checked = delivery.restore_browser(self.source, artifacts)
        self.assertEqual(checked["web_package"], server_image.package_digest(builds / "Web"))
        self.assertEqual(checked["server_package"], server_image.package_digest(server))
        self.assertEqual(json.loads(self.pointer.read_bytes()), self.job)
        self.assertTrue((server / "LabyrinthServer").stat().st_mode & 0o111)
        with self.assertRaises(ValueError):
            delivery.restore_browser(self.source, artifacts)

    def test_independent_product_receipt_and_executable(self):
        digests = self.package()
        output = self.root / "candidate"
        archive = output / "product.tar.gz"
        self.assertEqual(digests, dict(archive_sha256=file_digest(archive), receipt_sha256=file_digest(self.pointer)))
        self.assertEqual(self.pointer.read_bytes(), (output / "receipt.json").read_bytes())
        with tarfile.open(archive) as bundle:
            self.assertTrue(bundle.getmember("Server/LabyrinthServer").mode & 0o111)
            self.assertTrue(all(Path(m.name).parts[0] == "Server" and not m.uname for m in bundle))
        with self.assertRaises(ValueError):
            self.package()

    def test_product_requires_matching_build_bake_and_bytes(self):
        for changed in ({"EXPECTED_CONTENT": "0" * 64}, {"BUILD": "721001"}):
            with self.subTest(changed=changed), patch.dict(os.environ, changed), self.assertRaises(ValueError):
                self.package()
        with self.assertRaises(ValueError):
            delivery.source(replace(self.source, dirty=True))
        self.job["release"] = False
        with self.assertRaises(ValueError):
            self.package()
        self.job["release"] = True
        (self.root / "Builds/Server/LabyrinthServer").write_bytes(b"changed")
        with self.assertRaises(ValueError):
            self.package()
        self.assertFalse((self.root / "candidate").exists())
