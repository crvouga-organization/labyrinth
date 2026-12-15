"""Offline GitHub environment fixtures. No credentials or account needed."""
from contextlib import redirect_stdout
import io
import json
from subprocess import CompletedProcess
import unittest
from unittest.mock import patch

import github_env as gh


class Environments(unittest.TestCase):
    def setUp(self):
        self.state = {}
        self.writes = []
        self.values = {k: f"private-{k}" for names in gh.ENVIRONMENTS.values() for k in names}
        self.output = io.StringIO()
        self.enterContext(redirect_stdout(self.output))
        self.run_gh = self.enterContext(patch.object(gh.subprocess, "run", side_effect=self.cli))

    def cli(self, args, *, input, capture_output, timeout):
        self.assertTrue(capture_output)
        self.assertNotIn("private-", str(args))
        self.assertEqual(args[0], "gh")
        if args[1] == "secret":
            _, _, _, key, _, repo, _, name = args
            self.assertEqual(repo, f"github.com/{gh.REPO}")
            self.assertEqual(input, self.values[key].encode())
            self.assertIn(key, gh.ENVIRONMENTS[name] + (gh.APPLE if name == "labyrinth-production" else ()))
            self.writes.append(("secret", key))
            self.state[name]["secrets"].append({"name": key})
            return CompletedProcess(args, 0, b"")
        self.assertEqual(args[1:5], ["api", "--hostname", "github.com", "--method"])
        method, path = args[5:7]
        prefix = f"repos/{gh.REPO}/environments"
        self.assertTrue(path.startswith(prefix))
        name, _, route = path[len(prefix):].split("?")[0].lstrip("/").partition("/")
        if method == "GET":
            if not name:
                rows = [e["env"] for e in self.state.values()]
                kind = "environments"
            else:
                kind = {"deployment-branch-policies": "branch_policies", "secrets": "secrets"}[route]
                rows = self.state[name][kind]
            return CompletedProcess(args, 0, json.dumps({kind: rows, "total_count": len(rows)}).encode())
        self.writes.append((method, name))
        self.assertEqual(args[7:], ["--input", "-"])
        body = json.loads(input)
        if method == "PUT":
            self.assertNotIn(name, self.state)
            self.assertEqual(body, {"deployment_branch_policy": gh.POLICY})
            self.state[name] = {"env": {"name": name, **body}, "branch_policies": [], "secrets": []}
        else:
            self.assertEqual((method, route), ("POST", "deployment-branch-policies"))
            self.assertEqual(body, {"name": "main", "type": "branch"})
            self.state[name]["branch_policies"].append(body)
        return CompletedProcess(args, 0, b"")

    def test_plan_apply_and_repeat(self):
        self.assertTrue(gh.reconcile(self.values))
        self.assertFalse(self.writes)
        self.assertTrue(gh.reconcile(self.values, apply=True))
        self.assertEqual([op for op, _ in self.writes], ["PUT", "POST"] * 2 + ["secret"] * 5)
        self.writes.clear()
        self.assertFalse(gh.reconcile({}, apply=True))
        self.assertFalse(self.writes)
        self.assertNotIn("private-", self.output.getvalue())

    def test_rotation_leaves_unsupplied_recovery_password_and_reviewers_alone(self):
        gh.reconcile(self.values, apply=True)
        self.writes.clear()
        self.state["labyrinth-production"]["env"]["protection_rules"] = [{"type": "required_reviewers"}]
        self.values.pop("VAULT_PASSWORD")
        self.assertTrue(gh.reconcile(self.values, apply=True, sync=True))
        self.assertEqual(self.writes, [("secret", key) for key in self.values])

    def test_repair_only_missing_rule_and_secret(self):
        gh.reconcile(self.values, apply=True)
        self.writes.clear()
        self.state["labyrinth-production"]["branch_policies"].clear()
        self.state["labyrinth-production"]["secrets"].pop()
        gh.reconcile(self.values, apply=True)
        self.assertEqual(self.writes, [("POST", "labyrinth-production"), ("secret", "LABYRINTH_ROOM")])

    def test_apple_identity_is_optional_and_only_seeded_as_a_complete_set(self):
        self.values[gh.APPLE[0]] = "private-certificate"
        with self.assertRaisesRegex(RuntimeError, "Incomplete Apple"):
            gh.reconcile(self.values, apply=True)
        self.assertFalse(self.writes)
        self.values.update({key: "private-" + key for key in gh.APPLE})
        self.assertTrue(gh.reconcile(self.values, apply=True))
        self.assertTrue(set(gh.APPLE).issubset(s["name"] for s in self.state["labyrinth-production"]["secrets"]))
        self.writes.clear()
        self.assertFalse(gh.reconcile({}, apply=True))
        self.assertFalse(self.writes)
        self.assertNotIn("private-", self.output.getvalue())

    def test_missing_input_and_unexpected_tag_prevent_all_writes(self):
        with self.assertRaisesRegex(RuntimeError, "VAULT_PASSWORD"):
            gh.reconcile({}, apply=True)
        self.assertFalse(self.writes)
        gh.reconcile(self.values, apply=True)
        self.writes.clear()
        self.state["labyrinth-vault"]["branch_policies"].append({"type": "tag", "name": "main"})
        with self.assertRaisesRegex(RuntimeError, "Unsafe rules"):
            gh.reconcile(self.values, apply=True, sync=True)
        self.assertFalse(self.writes)

    def test_reverify_before_sending_even_one_secret(self):
        def ignore_rule(args, **kwargs):
            if "POST" in args:
                return CompletedProcess(args, 0, b"")
            return self.cli(args, **kwargs)
        self.run_gh.side_effect = ignore_rule
        with self.assertRaisesRegex(RuntimeError, "No secrets"):
            gh.reconcile(self.values, apply=True)
        self.assertTrue(all(op == "PUT" for op, _ in self.writes))

    def test_no_api_error_payload_or_partial_listing_disclosed(self):
        self.run_gh.side_effect = None
        for result in [CompletedProcess([], 1, b"private-output", b"private-error"),
                       CompletedProcess([], 0, b'{"total_count": 1, "environments": []}'),
                       CompletedProcess([], 0, b'private-invalid-json')]:
            self.run_gh.return_value = result
            with self.assertRaises(RuntimeError) as err:
                gh.reconcile(self.values, apply=True)
            self.assertNotIn("private-", str(err.exception) + self.output.getvalue())


if __name__ == "__main__":
    unittest.main()
