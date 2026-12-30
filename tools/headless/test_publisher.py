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
        self.handoff = Path(directory.name)
        for target in ("server", "web"):
            (self.handoff / target).mkdir()
            for name in ("product.tar.gz", "receipt.json"):
                (self.handoff / target / name).write_text("{}")
        self.run_cmd = self.enterContext(patch.object(p, "run", return_value=""))
        self.api = self.enterContext(patch.object(p, "api"))
        self.draft = dict(draft=True, target_commitish=self.sha, tag_name="browser-intake-7001", assets=[])

    def calls(self, method):
        return [c.args for c in self.run_cmd.call_args_list if method in c.args]

    def test_upload_sends_the_four_frozen_files_to_a_new_draft(self):
        self.api.side_effect = [dict(id=8), self.draft]
        state = dict(revision=self.sha, id=7001)
        p.upload(state, self.handoff, lambda _: None)
        self.assertEqual(state["draft"], 8)
        self.assertEqual(len(self.calls("POST")), 4)

    def test_interrupted_upload_is_replaced(self):
        self.draft["assets"] = [dict(id=3, name="web-receipt.json", state="starter", size=0)]
        self.api.return_value = self.draft
        p.upload(dict(revision=self.sha, id=7001, draft=8), self.handoff, lambda _: None)
        self.assertEqual([c[-1] for c in self.calls("DELETE")], [f"repos/{p.REPO}/releases/assets/3"])
        self.assertEqual(len(self.calls("POST")), 4)

    def test_published_draft_takes_no_files(self):
        self.api.return_value = dict(self.draft, draft=False)
        with self.assertRaises(ValueError):
            p.upload(dict(revision=self.sha, id=7001, draft=8), self.handoff, lambda _: None)
        self.run_cmd.assert_not_called()

    def test_a_release_survives_later_merges_but_not_leaving_main(self):
        def check(status, base=self.sha, protected=True):
            self.api.side_effect = [dict(protected=protected),
                                    dict(status=status, merge_base_commit=dict(sha=base))]
            p.check_main(self.sha)

        check("identical")
        check("ahead")
        for case in (("diverged", "c" * 40), ("behind", "c" * 40), ("ahead", "c" * 40), ("ahead", self.sha, False)):
            with self.subTest(case=case), self.assertRaises(ValueError):
                check(*case)
        with self.assertRaises(ValueError):
            p.check_main("main")

    def test_ci_requires_live_room_directory_and_expected_package(self):
        live = self.enterContext(patch.object(p, "live"))
        live.side_effect = [ValueError("unavailable"), None, "e" * 64, "d" * 64]
        with patch.object(p.time, "sleep") as sleep:
            p.verify_live("d" * 64)
            self.assertEqual(sleep.call_count, 3)
        live.side_effect = [None]
        with patch.object(p, "CONFIRM", 0), self.assertRaisesRegex(ValueError, "live site"):
            p.verify_live("d" * 64)


if __name__ == "__main__":
    unittest.main()
