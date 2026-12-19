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
        self.build = self.enterContext(patch.object(p, "build"))
        self.row = dict(head_sha=self.sha, status="completed", conclusion="success", id=7, run_attempt=1)
        self.plan = dict(revision=self.sha, id=7001, handoff="b"*64)
        self.branch = dict(protected=True, commit=dict(sha=self.sha))
        self.variables = dict(total_count=0, variables=[])

    def state(self):
        return json.loads((p.STATE / "state.json").read_text())

    def test_failed_reservation_cannot_launch_editor(self):
        self.api.return_value = dict(workflow_runs=[dict(self.row, conclusion="failure")])
        p.tick()
        self.build.assert_not_called()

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
        p.tick()
        self.run_cmd.assert_called_with("gh", "variable", "set", p.FLOOR, "--repo", p.REPO, "--body", "7001")
        p.tick()
        self.build.assert_called_once()
        self.assertEqual(self.state()["phase"], "published")

    def test_lost_dispatch_response_never_repeats_a_write(self):
        p.save(dict(self.plan, phase="dispatching"))
        with self.assertRaises(ValueError):
            p.tick()
        self.api.assert_not_called()

    def test_release_floor_prevents_rebuilding_on_a_fresh_host(self):
        self.api.side_effect = [dict(workflow_runs=[self.row]),
                                dict(total_count=1, variables=[dict(name=p.FLOOR, value="7002")])]
        p.tick()
        p.tick()
        self.build.assert_not_called()

    def test_failed_deployment_never_advances_floor(self):
        p.save(dict(self.plan, phase="pending", run=9))
        self.api.return_value = dict(self.row, event="workflow_dispatch",
                                     path=".github/workflows/deploy.yml", conclusion="failure")
        with self.assertRaises(ValueError):
            p.tick()
        self.assertEqual(self.state()["phase"], "failed")
        self.run_cmd.assert_not_called()

    def test_busy_worker_retries_without_a_draft(self):
        self.api.side_effect = [dict(workflow_runs=[self.row]), self.variables]
        self.build.side_effect = p.subprocess.CalledProcessError(75, "queue")
        with self.assertRaises(p.subprocess.CalledProcessError):
            p.tick()
        self.assertFalse((p.STATE / "state.json").exists())

    def test_changed_main_during_upload_blocks_dispatch(self):
        p.save(dict(self.plan, phase="ready", draft=8))
        draft = dict(draft=True, target_commitish=self.sha, tag_name="browser-intake-7001", assets=[])
        self.api.side_effect = [self.branch, self.variables, draft,
                                dict(protected=True, commit=dict(sha="c" * 40))]
        with self.assertRaises(ValueError):
            p.tick()
        self.assertEqual(self.state()["phase"], "ready")
        self.assertEqual(self.api.call_count, 4)
