import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "release"))
import publisher as p


class PublisherTest(unittest.TestCase):
    sha = "a" * 40

    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.enterContext(patch.object(p, "STATE", Path(directory.name)))
        self.run_cmd = self.enterContext(patch.object(p, "run", return_value=self.sha))
        self.api = self.enterContext(patch.object(p, "api"))
        self.real_report = p.report
        self.report = self.enterContext(patch.object(p, "report"))
        self.real_build = p.build
        self.build = self.enterContext(patch.object(p, "build"))
        self.live = self.enterContext(patch.object(p, "live", return_value="d"*64))
        self.moved = "c" * 40
        self.row = dict(head_sha=self.sha, status="completed", conclusion="success", id=7, run_attempt=1)
        self.plan = dict(revision=self.sha, id=7001, handoff="b"*64, package="d"*64)
        self.branch = dict(protected=True, commit=dict(sha=self.sha))
        self.variables = dict(total_count=0, variables=[])

    def state(self):
        return json.loads((p.STATE / "state.json").read_text())

    def posts(self):
        return [c.args[-1] for c in self.run_cmd.call_args_list if "POST" in c.args]

    def outcomes(self):
        return [c.args[1] for c in self.report.call_args_list]

    def test_failed_reservation_is_retried_once_and_cannot_launch_editor(self):
        self.api.return_value = dict(workflow_runs=[dict(self.row, conclusion="failure")])
        p.tick()
        p.tick()
        self.assertEqual(self.posts(), [f"repos/{p.REPO}/actions/runs/7/rerun"])
        self.api.return_value = dict(workflow_runs=[dict(self.row, conclusion="failure", run_attempt=2)])
        p.tick()
        p.tick()
        self.assertEqual(len(self.posts()), 1)
        self.assertEqual(self.outcomes(), ["pending", "failure"])
        self.build.assert_not_called()

    def test_reservation_that_passes_on_a_later_attempt_is_built(self):
        p.save(dict(phase="unprepared", revision=self.sha, id=7002))
        self.api.side_effect = [dict(workflow_runs=[dict(self.row, run_attempt=3)]), self.variables]
        self.build.side_effect = p.subprocess.CalledProcessError(75, "queue")
        with self.assertRaises(p.subprocess.CalledProcessError):
            p.tick()
        self.build.assert_called_once()

    def test_stale_build_cannot_upload(self):
        self.api.side_effect = [dict(workflow_runs=[self.row]), self.variables, dict(protected=False)]
        self.build.return_value = self.plan
        with self.assertRaises(ValueError):
            p.tick()
        self.assertEqual(self.api.call_count, 3)

    def test_publication_waits_for_exact_job_then_skips_duplicate(self):
        draft = dict(draft=True, target_commitish=self.sha, tag_name="browser-intake-7001", assets=[])
        self.build.return_value = self.plan
        self.api.side_effect = [dict(workflow_runs=[self.row]), self.variables, self.branch,
                                self.variables, dict(id=8), draft, self.branch, dict(workflow_run_id=9)]
        p.tick()
        self.assertEqual(self.state()["run"], 9)
        self.assertEqual(self.api.call_args.args[1]["inputs"], dict(delivery="publish-web",
                         reservation="7", draft="8", handoff="b"*64))
        self.assertEqual(sum("POST" in c.args for c in self.run_cmd.call_args_list), 4)
        job = dict(self.row, event="workflow_dispatch", path=".github/workflows/deploy.yml")
        self.api.side_effect = [job, dict(jobs=[])]
        with self.assertRaises(ValueError):
            p.tick()
        self.assertEqual(self.state()["phase"], "pending")
        self.api.side_effect = [job, dict(jobs=[dict(name="publish-web", conclusion="success")]), self.variables]
        self.live.return_value = "e"*64
        p.tick()
        self.assertEqual(self.state()["phase"], "confirming")
        self.assertNotIn("success", self.outcomes())
        self.live.return_value = "d"*64
        p.tick()
        self.run_cmd.assert_called_with("gh", "variable", "set", p.FLOOR, "--repo", p.REPO, "--body", "7001")
        p.tick()
        self.build.assert_called_once()
        self.assertEqual(self.state()["phase"], "published")

    def test_lost_dispatch_response_adopts_the_run_it_started(self):
        p.save(dict(self.plan, phase="dispatching", draft=8))
        self.api.side_effect = [self.branch, self.variables, dict(workflow_runs=[
            dict(id=5, display_title="Publish reservation 7 from draft 6"),
            dict(id=9, display_title="Publish reservation 7 from draft 8")])]
        p.tick()
        self.assertEqual((self.state()["phase"], self.state()["run"]), ("pending", 9))
        self.assertTrue(all(len(c.args) == 1 for c in self.api.call_args_list))

    def test_dispatch_title_matches_the_workflow(self):
        workflow = (Path(__file__).resolve().parents[2] / ".github/workflows/deploy.yml").read_text()
        self.assertIn("format('Publish reservation {0} from draft {1}', inputs.reservation, inputs.draft)", workflow)
        self.assertEqual(p.title(dict(id=7001, draft=8)), "Publish reservation 7 from draft 8")

    def test_ci_requires_live_room_directory_and_expected_package(self):
        self.live.side_effect = [ValueError("unavailable"), None, "e"*64, self.plan["package"]]
        with patch.object(p.time, "sleep") as sleep:
            p.verify_live(self.plan["package"])
            self.assertEqual(sleep.call_count, 3)
        self.live.side_effect = [None]
        with patch.object(p, "CONFIRM", 0), self.assertRaisesRegex(ValueError, "live site"):
            p.verify_live(self.plan["package"])

    def test_lost_draft_response_adopts_the_draft(self):
        p.save(dict(self.plan, phase="creating"))
        draft = dict(id=8, draft=True, target_commitish=self.sha, tag_name="browser-intake-7001", assets=[])
        self.api.side_effect = [self.branch, self.variables, [draft], draft, self.branch, dict(workflow_run_id=9)]
        p.tick()
        self.assertEqual((self.state()["phase"], self.state()["draft"]), ("pending", 8))

    def test_interrupted_release_never_blocks_the_next_commit(self):
        for phase in ("building", "ready", "creating", "dispatching"):
            with self.subTest(phase):
                self.report.reset_mock()
                p.save(dict(self.plan, phase=phase, revision=self.moved))
                self.api.side_effect = [dict(workflow_runs=[])]
                p.tick()
                self.assertEqual(self.report.call_args.args[:2], (self.moved, "error"))
                self.assertEqual(self.state()["phase"], "superseded")

    def test_interrupted_upload_is_replaced(self):
        p.save(dict(self.plan, phase="ready", draft=8))
        draft = dict(draft=True, target_commitish=self.sha, tag_name="browser-intake-7001",
                     assets=[dict(id=3, name="web-receipt.json", state="starter", size=0)])
        self.api.side_effect = [self.branch, self.variables, draft, self.branch, dict(workflow_run_id=9)]
        folder = p.STATE / "checkout/.local/browser-release/7001/handoff/web"
        folder.mkdir(parents=True)
        (folder / "receipt.json").write_text("{}")
        p.tick()
        deleted = [c.args[-1] for c in self.run_cmd.call_args_list if "DELETE" in c.args]
        self.assertEqual(deleted, [f"repos/{p.REPO}/releases/assets/3"])
        self.assertEqual(len(self.posts()), 4)

    def test_deployment_missing_from_the_live_site_turns_red(self):
        p.save(dict(self.plan, phase="confirming", run=9, deadline=p.time.time() - 1))
        self.live.side_effect = p.subprocess.CalledProcessError(22, "curl")
        with self.assertRaises(ValueError):
            p.tick()
        self.assertEqual(self.outcomes(), ["failure"])
        self.assertEqual(self.state()["phase"], "failed")

    def test_release_floor_prevents_rebuilding_on_a_fresh_host(self):
        self.api.side_effect = [dict(workflow_runs=[self.row]),
                                dict(total_count=1, variables=[dict(name=p.FLOOR, value="7002")])]
        p.tick()
        p.tick()
        self.build.assert_not_called()

    def test_failed_publication_is_superseded_when_main_moved(self):
        p.save(dict(self.plan, phase="pending", run=9))
        self.run_cmd.return_value = self.moved
        self.api.return_value = dict(self.row, event="workflow_dispatch",
                                     path=".github/workflows/deploy.yml", conclusion="cancelled")
        p.tick()
        self.assertEqual(self.posts(), [])
        self.assertEqual(self.outcomes(), ["error"])

    def test_failed_deployment_retries_once_and_never_advances_floor(self):
        p.save(dict(self.plan, phase="pending", run=9))
        self.api.return_value = dict(self.row, event="workflow_dispatch",
                                     path=".github/workflows/deploy.yml", conclusion="failure")
        p.tick()
        self.assertEqual(self.state()["phase"], "pending")
        with self.assertRaises(ValueError):
            p.tick()
        self.assertEqual(self.state()["phase"], "failed")
        self.assertEqual(self.posts(), [f"repos/{p.REPO}/actions/runs/9/rerun-failed-jobs"])
        self.assertFalse(any("variable" in c.args for c in self.run_cmd.call_args_list))

    def test_build_runs_the_checkout_and_leaves_the_queue_to_it(self):
        root = p.STATE / "checkout"
        folder = root / ".local/browser-release/7001/handoff/web"

        def run(*args, **_):
            if args[0] != p.sys.executable:
                return self.sha
            folder.mkdir(parents=True)
            (folder / "receipt.json").write_text(json.dumps(dict(packageSha256="d"*64)))
            return "log\n" + json.dumps(dict(id=7001))

        self.run_cmd.side_effect = run
        self.api.return_value = self.branch
        self.assertEqual(self.real_build(self.sha, 7, root), dict(id=7001, package="d"*64))
        self.assertEqual(self.run_cmd.call_args.args, (p.sys.executable, "-IB",
                         "tools/headless/browser_release.py", "build", "--run", "7"))

    def test_waiting_release_gives_way_to_a_newer_commit(self):
        """Every put-off build keeps its attempts, however long the computer stays busy."""
        self.api.side_effect = [dict(workflow_runs=[self.row]), self.variables] * 5 + [dict(workflow_runs=[])]
        self.build.side_effect = p.subprocess.CalledProcessError(75, "queue")
        for _ in range(5):
            with self.assertRaises(p.subprocess.CalledProcessError):
                p.tick()
        self.assertEqual((self.state()["phase"], self.state()["tries"]), ("building", 0))
        self.assertNotIn("failure", self.outcomes())
        self.run_cmd.return_value = self.moved
        p.tick()
        self.assertEqual(self.state()["phase"], "superseded")
        self.assertEqual(self.build.call_count, 5)

    def test_busy_worker_retries_without_a_draft(self):
        self.api.side_effect = [dict(workflow_runs=[self.row]), self.variables]
        self.build.side_effect = p.subprocess.CalledProcessError(75, "queue")
        with self.assertRaises(p.subprocess.CalledProcessError):
            p.tick()
        self.assertEqual((self.state()["phase"], self.state()["tries"]), ("building", 0))

    def test_changed_main_during_upload_blocks_dispatch(self):
        p.save(dict(self.plan, phase="ready", draft=8))
        draft = dict(draft=True, target_commitish=self.sha, tag_name="browser-intake-7001", assets=[])
        self.api.side_effect = [self.branch, self.variables, draft,
                                dict(protected=True, commit=dict(sha="c" * 40))]
        with self.assertRaises(ValueError):
            p.tick()
        self.assertEqual(self.state()["phase"], "ready")
        self.assertEqual(self.api.call_count, 4)

    def test_rejected_sign_in_waits_then_retries_the_same_commit(self):
        self.api.side_effect = lambda path, data=None: (
            self.variables if path.startswith("actions/variables") else dict(workflow_runs=[self.row]))
        self.build.side_effect = p.subprocess.CalledProcessError(p.SIGN_IN, "build")
        clock = self.enterContext(patch.object(p.time, "time", return_value=1000.0))
        with self.assertRaises(p.subprocess.CalledProcessError):
            p.tick()
        self.assertEqual(self.state()["phase"], "blocked")
        self.assertEqual(self.report.call_args.args[1], "failure")
        p.tick()
        self.build.assert_called_once()
        clock.return_value += p.RETRY
        with self.assertRaises(p.subprocess.CalledProcessError):
            p.tick()
        self.assertEqual(self.build.call_count, 2)

    def test_sign_in_releases_the_waiting_commit_at_once(self):
        with patch.object(p.subprocess, "run") as cli:
            p.save(dict(phase="blocked", revision=self.sha, id=7001, tries=0, retry=9e12))
            p.sign_in()
            self.assertEqual([c.args[0][1:] for c in cli.call_args_list], [["auth", "logout"], ["auth", "login"]])
            self.assertEqual(self.state()["retry"], 0)
            self.run_cmd.assert_called_once_with(
                "systemctl", "--user", "start", "--no-block", "labyrinth-publisher.service")
            self.run_cmd.reset_mock()
            p.save(dict(self.plan, phase="published"))
            p.sign_in()
            self.run_cmd.assert_not_called()
            p.save(dict(phase="blocked", revision=self.sha, id=7001, tries=0, retry=9))
            cli.side_effect = [None, p.subprocess.CalledProcessError(3, "login")]
            with self.assertRaises(p.subprocess.CalledProcessError):
                p.sign_in()
            self.assertEqual(self.state()["retry"], 9)

    def test_broken_build_is_tried_twice_then_marked_on_the_commit(self):
        self.api.side_effect = [dict(workflow_runs=[self.row]), self.variables] * 2
        self.build.side_effect = p.subprocess.TimeoutExpired("build", 7200)
        for _ in range(2):
            with self.assertRaises(p.subprocess.TimeoutExpired):
                p.tick()
        self.assertEqual(self.state()["phase"], "failed")
        self.assertEqual(self.report.call_args.args[1], "failure")
        p.tick()
        self.assertEqual(self.build.call_count, 2)

    def test_two_reboots_interrupt_one_build_without_consuming_its_retry(self):
        self.api.side_effect = [dict(workflow_runs=[self.row]), self.variables] * 4
        self.build.side_effect = [SystemExit(), SystemExit(), ValueError("compiler failed"), SystemExit()]
        with patch.object(p, "boot_id", side_effect=["one", "two", "three", "four"]):
            for boot in ("one", "two"):
                with self.assertRaises(SystemExit):
                    p.tick()
                self.assertEqual((self.state()["tries"], self.state()["buildingOn"]), (1, boot))
            with self.assertRaisesRegex(ValueError, "compiler failed"):
                p.tick()
            self.assertNotIn("buildingOn", self.state())
            with self.assertRaises(SystemExit):
                p.tick()
            self.assertEqual((self.state()["tries"], self.state()["buildingOn"]), (2, "four"))
        self.assertEqual(self.build.call_count, 4)
        self.assertEqual(self.posts(), [])

    def test_same_boot_crash_does_not_reset_attempts(self):
        p.save(dict(phase="building", revision=self.sha, id=7001, tries=2, buildingOn=p.boot_id()))
        self.api.side_effect = [dict(workflow_runs=[self.row]), self.variables]
        p.tick()
        self.build.assert_not_called()
        self.assertEqual(self.state()["phase"], "failed")

    def test_host_that_dies_during_every_build_stops_trying(self):
        p.save(dict(phase="building", revision=self.sha, id=7001, tries=2))
        self.api.side_effect = [dict(workflow_runs=[self.row]), self.variables]
        p.tick()
        self.build.assert_not_called()
        self.assertEqual(self.outcomes(), ["failure"])

    def test_build_interrupted_by_a_newer_commit_is_superseded(self):
        self.run_cmd.side_effect = [self.sha, self.moved]
        self.api.side_effect = [dict(workflow_runs=[self.row]), self.variables]
        self.build.side_effect = ValueError("Checkout changed")
        p.tick()
        self.assertEqual(self.state()["phase"], "superseded")

    def test_unreachable_status_does_not_stop_the_release(self):
        self.api.side_effect = p.subprocess.CalledProcessError(1, "gh")
        self.real_report(self.sha, "success", "done")
        self.api.assert_called_once()
