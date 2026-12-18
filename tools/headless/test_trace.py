"""Private fake jobs exercise the complete retained format without an Editor."""

import contextlib
import hashlib
import io
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest import mock
import xml.etree.ElementTree as ET

import doctor
import policy
from policy import Blocked
import run
from headless import trace


CANARY = "canary-private-9325"
TOOL = str(policy.EDITOR.parent / "Data/Tools/UnityShaderCompiler")
LOG = (f'Launching "{TOOL}" --value {CANARY}\n Starting process: {TOOL} --value {CANARY}\r'
       f"Downloading com.unity.searcher@4.9.5\nprivate {CANARY}\n")


def receipt(target, editor="2"):
    return policy.editor_receipt(target, editor * 64, {
        policy.HEADLESS.name: "3" * 64, policy.module(target).name: "4" * 64})


def nunit(job):
    cases = (*run.TESTS[job][2], CANARY)
    rows = "".join(f'<test-case fullname="{case}" name="{CANARY}" result="Passed" duration="1.25e-3">'
                   f'<output>{CANARY}</output></test-case>' for case in cases)
    return (f'<test-run result="Passed" total="{len(cases)}" passed="{len(cases)}" duration="1.75">'
            f'<test-suite result="Passed" fullname="{CANARY}">{rows}</test-suite></test-run>')


class EvidenceTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        base = Path(temporary.name).resolve()
        self.stage = base / "private"
        self.stage.mkdir()
        self.env = dict(GITHUB_SHA="ab" * 20, GITHUB_RUN_ID="105", GITHUB_RUN_ATTEMPT="2",
                        RUNNER_TEMP=str(base), GITHUB_REPOSITORY="crvouga-organization/labyrinth",
                        GITHUB_ACTIONS="true", RUNNER_OS="Linux", RUNNER_ARCH="X64")

    def populate(self, audit):
        audit.stage = self.stage
        audit.phase = "tests" if audit.job in run.TESTS else "build"
        for step in trace.invocations(audit.job):
            audit.invocations[step] = dict(startedUnixMs=audit.started * 1000, endedUnixMs=audit.started * 1000,
                                           exitCode=0, containerSha256=hashlib.sha256(step.encode()).hexdigest())
        for name in trace.files(audit.job):
            path = self.stage / name
            path.parent.mkdir(exist_ok=True)
            data = LOG if name.endswith("editor.log") else CANARY
            if name == "image-id":
                path.write_text("sha256:" + "1" * 64)
            elif name.endswith("editor.json"):
                path.write_bytes(policy.receipt_bytes(receipt(audit.binding["target"])))
            else:
                path.write_text(nunit(audit.job) if name.endswith(".xml") else data)

    def safe(self, job):
        directory = Path(self.env["RUNNER_TEMP"]) / f"labyrinth-evidence-105-2-{job}"
        self.assertEqual({"outcome.json", "results.xml"} if job in run.TESTS else {"outcome.json"},
                         {file.name for file in directory.iterdir()})
        for file in directory.iterdir():
            self.assertNotIn(CANARY.encode(), file.read_bytes())
            self.assertLess(file.stat().st_size, trace.MAX_SUMMARY)
        return directory, trace.verify(job, self.env)

    def test_passed_evidence_binds_exact_job_and_digests_only(self):
        for job in (*run.PRODUCTS, *run.TESTS):
            with self.subTest(job=job), trace.Capture(job, self.env) as audit:
                self.populate(audit)
            output, record = self.safe(job)
            self.assertEqual("passed", record["status"])
            self.assertEqual("complete", record["phase"])
            self.assertEqual("partial", record["coverage"])
            self.assertEqual("unverified", record["leaseReturn"])
            self.assertEqual(job, record["job"])
            self.assertEqual("linux" if job in run.TESTS else job, record["target"])
            self.assertEqual({"imageSha256": "1" * 64, "editorSha256": "2" * 64, "archives": {
                policy.HEADLESS.name: "3" * 64, policy.module(record["target"]).name: "4" * 64}},
                record["toolchain"])
            self.assertEqual(set(record["observations"]), set(record["invocations"]))
            self.assertEqual({"prepare", "run"} if job == "play" else {"run"}, set(record["observations"]))
            for summary in record["observations"].values():
                self.assertEqual(dict(launches=1, processes=1, downloads=1, policy="checked"), summary)
            for name, digest in record["originals"].items():
                self.assertEqual(hashlib.sha256((self.stage / name).read_bytes()).hexdigest(), digest)
            if job in run.TESTS:
                root = ET.parse(output / "results.xml").getroot()
                self.assertEqual("Passed", root.get("result"))
                for key in ("job", "target", "revision", "runId", "runAttempt"):
                    self.assertEqual(record[key], root.get(key))
                self.assertEqual(record["originals"]["run/results.xml"], root.get("originalSha256"))
                self.assertEqual(run.TESTS[job][2], tuple(root.get("required").split(",")))
                self.assertEqual(len(run.TESTS[job][2]) + 1, run.verify_tests(output / "results.xml", job))
                self.assertEqual("1.750000", root.get("duration"))
                self.assertEqual("0.001250", root[0].get("duration"))
                self.assertEqual("AdditionalCase" + root.get("total"), root[-1].get("fullname"))
            with self.assertRaises(FileExistsError), trace.Capture(job, self.env):
                self.fail("a stale directory was reused")

    def test_real_entry_point_fails_privately_even_before_checkout(self):
        stream = io.StringIO()
        with (mock.patch.dict(os.environ, self.env, clear=True),
              mock.patch.object(doctor, "preflight", side_effect=RuntimeError(CANARY)),
              mock.patch.object(run.subprocess, "run") as invoke,
              contextlib.redirect_stderr(stream), contextlib.redirect_stdout(stream)):
            self.assertEqual(1, doctor.report(lambda: run.execute("play")))
            invoke.assert_not_called()
        self.assertNotIn(CANARY, stream.getvalue())
        output, record = self.safe("play")
        self.assertEqual(("failed", "preflight", {}), (record["status"], record["phase"], record["originals"]))
        root = ET.parse(output / "results.xml").getroot()
        self.assertEqual(("Failed", "missing", "0"), (root.get("result"), root.get("source"), root.get("total")))
        self.assertEqual("missing", record["observations"]["run"]["policy"])
        self.assertIsNone(record["toolchain"])
        self.assertEqual({}, record["invocations"])

    def test_edit_job_uses_only_private_outputs_for_tool_logs(self):
        for folder in run.identity.TREES:
            (self.stage / folder).mkdir()
        (self.stage / "Packages/packages-lock.json").write_text("{}")

        def fake_container(argv, **options):
            self.assertEqual("docker", argv[0])
            self.assertEqual(subprocess.STDOUT, options["stderr"])
            stream = options["stdout"]
            stream.write(CANARY.encode())
            if argv[1] == "build":
                Path(argv[argv.index("--iidfile") + 1]).write_text("sha256:" + "1" * 64)
            else:
                self.assertEqual("run", argv[1])
                private = Path(stream.name).parent
                cid = Path(argv[argv.index("--cidfile") + 1])
                self.assertEqual(private.parent, cid.parent)
                cid.write_text("5" * 64 + "\n")
                (private / "editor.log").write_text(LOG)
                (private / "editor.json").write_bytes(policy.receipt_bytes(receipt("linux")))
                (private / "results.xml").write_text(nunit("edit"))
            return subprocess.CompletedProcess(argv, 0)

        output = io.StringIO()
        with (mock.patch.dict(os.environ, self.env, clear=True),
              mock.patch.multiple(doctor, ROOT=self.stage, PROJECT=self.stage),
              mock.patch.object(doctor, "preflight"), mock.patch.object(run, "clean"),
              mock.patch.object(doctor, "probe", return_value=self.env["GITHUB_SHA"]),
              mock.patch.object(run.identity, "stage_catalogue", return_value={"islands.index": "2" * 64}),
              mock.patch.object(run.identity, "stage_ingredients", return_value={"ingredients.index": "3" * 64}),
              mock.patch.object(run.subprocess, "run", side_effect=fake_container) as invoke,
              contextlib.redirect_stdout(output), contextlib.redirect_stderr(output)):
            run.execute("edit")
            self.assertEqual(2, invoke.call_count)
        self.assertNotIn(CANARY, output.getvalue())
        retained, record = self.safe("edit")
        self.assertEqual("passed", record["status"])
        self.assertNotIn(b"5" * 64, (retained / "outcome.json").read_bytes())
        self.assertEqual(0, record["invocations"]["run"]["exitCode"])
        self.assertEqual(hashlib.sha256(b"5" * 64).hexdigest(), record["invocations"]["run"]["containerSha256"])
        self.assertFalse(any(self.stage.rglob("*.cid")))
        for filename in ("image.log", "run/container.log"):
            self.assertEqual(hashlib.sha256(CANARY.encode()).hexdigest(), record["originals"][filename])

    def test_plan_produces_no_retained_or_private_output(self):
        with (mock.patch.dict(os.environ, self.env, clear=True), mock.patch.object(run.subprocess, "run") as invoke,
              contextlib.redirect_stdout(io.StringIO())):
            run.execute("edit", plan=True)
            invoke.assert_not_called()
        self.assertEqual([self.stage], list(self.stage.parent.iterdir()))

    def test_all_counts_cases_status_and_duration_must_agree(self):
        path = self.stage / "report.xml"
        raw = nunit("edit")
        first = run.TESTS["edit"][2][0]
        total = len(run.TESTS["edit"][2]) + 1  # Also includes the unrelated canary.
        for bad in (
                raw.replace(f'fullname="{CANARY}" name=', f'fullname="{first}" name='),
                raw.replace(f'passed="{total}"', 'passed="0"'),
                raw.replace(f'total="{total}"', 'total="0"'),
                raw.replace(first, ""),
                raw.replace(first, "Unrelated"),
                raw.replace("<test-case ", '<test-case id="42" '),
                raw.replace("<test-case ", '<test-case label="Ignored" '),
                raw.replace("<output>", "<failure/><output>"),
                raw.replace("<test-suite ", "<output><test-suite ").replace("</test-suite>", "</test-suite></output>"),
                raw.replace("<test-suite ", '<test-suite skipped="1" '),
                raw.replace("<test-suite ", '<test-suite runstate="NotRunnable" '),
                raw.replace('<test-suite result="Passed"', '<test-suite result="Failed"'),
                raw.replace('result="Passed" duration=', 'result="Skipped" duration='),
                raw.replace('result="Passed" duration=', 'result="Failed" duration='),
                '<test-run result="Passed" total="0" passed="0"/>',
                '<!DOCTYPE test-run [<!ENTITY canary "x">]>' + raw,
                raw + "x" * trace.MAX_XML,
                *(raw.replace("1.25e-3", bad) for bad in ("-1", "1e99", "NaN", "inf", CANARY)),
                *(raw.replace("1.75", bad) for bad in ("-1.0", "86401", "+inf", CANARY))):
            path.write_text(bad)
            with self.assertRaises(Blocked):
                run.verify_tests(path, "edit")

    def test_malformed_reports_and_failing_cases_remain_reviewable(self):
        with self.assertRaises(Blocked), trace.Capture("edit", self.env) as audit:
            self.populate(audit)
            (self.stage / "run/results.xml").write_text("<" + CANARY)
        output, record = self.safe("edit")
        self.assertEqual("failed", record["status"])
        self.assertIn("run/results.xml", record["originals"])
        root = ET.parse(output / "results.xml").getroot()
        self.assertEqual(("invalid", "0"), (root.get("source"), root.get("passed")))
        with self.assertRaises(Blocked), trace.Capture("play", self.env) as audit:
            self.populate(audit)
            path = self.stage / "run/results.xml"
            required = len(run.TESTS["play"][2])
            failed = nunit("play").replace(f'passed="{required + 1}"', f'passed="{required}" skipped="1"')
            failed = failed.replace('result="Passed" duration=', 'result="Skipped" duration=', 1)
            path.write_text(failed)
            run.verify_tests(path, "play")
        output, record = self.safe("play")
        root = ET.parse(output / "results.xml").getroot()
        self.assertEqual("failed", record["status"])
        self.assertEqual(("Failed", "parsed", str(required), "1"),
                         tuple(root.get(k) for k in ("result", "source", "passed", "skipped")))

    def test_policy_still_checks_late_lines_and_records_failures(self):
        with mock.patch.object(trace, "MAX_COUNT", 3), self.assertRaises(Blocked), trace.Capture("server", self.env) as audit:
            self.populate(audit)
            path = self.stage / "run/editor.log"
            path.write_text(f"Launching {TOOL}\n" * trace.MAX_COUNT + "Launching Unity%20Hub " + CANARY)
        _, record = self.safe("server")
        self.assertEqual("failed", record["status"])
        self.assertEqual("rejected", record["observations"]["run"]["policy"])
        self.assertEqual(3, record["observations"]["run"]["launches"])
        path.write_text("Starting process " + "x" * trace.MAX_LINE)
        self.assertEqual("unreadable", trace.observe(path)["policy"])
        path.write_text("x" * (trace.MAX_LINE + 1) + "Launching Unity Hub\nDownloading com.unity.searcher@4.9.5\n")
        self.assertEqual(dict(launches=0, processes=0, downloads=1, policy="unobserved"), trace.observe(path))

    def test_only_reviewed_invocations_in_the_pinned_distribution(self):
        path = self.stage / "editor.log"
        data = policy.EDITOR.parent / "Data"
        for event in (f"Launching {policy.EDITOR} -batchmode -nographics",
                      f'\tStarting process: "{data}/Tools/dotnet" "{data}/Tools/csc.dll"',
                      f"Launching external process: {TOOL} --input example",
                      f"   STARTING   PROCESS {TOOL}"):
            path.write_text(event)
            self.assertEqual("checked", trace.observe(path)["policy"])
        for event in ("  Launching Unity Hub", "\ufeff\tLaunching Unity%20Hub",
                      "Launching /usr/bin/unapproved-compiler build", "Starting process /usr/bin/unknown",
                      "Launching /tmp/UnityShaderCompiler", "Starting process: ./unreviewed",
                      f"Launching {data}/Tools/dotnet /tmp/unknown.dll", f"Launching {data}/bin/../bin/clang",
                      f"Launching {TOOL} && /usr/bin/unreviewed", f"Launching {policy.EDITOR} -batchmode",
                      "Launching process: ", "Starting process: \"open quote", "Downloading https://example.invalid/tool"):
            with self.subTest(event=event):
                path.write_text(event + "\n" + LOG)
                self.assertEqual("rejected", trace.observe(path)["policy"])

    def test_named_data_store_launch_is_bound_to_the_reviewed_editor(self):
        # Observed on 6000.7.0f1, with only the root replaced by the container pin.
        event = "Launching Unity Data Store - /opt/unity/editors/6000.7.0f1/Editor/Data/Tools/Unity.DataStore "
        path = self.stage / "editor.log"
        path.write_text(event + "\n")
        self.assertEqual(dict(launches=1, processes=0, downloads=0, policy="checked"), trace.observe(path))
        for other in (event.replace("6000.7.0f1", "6000.7.0f2"), event.replace("/Data/Tools/", "/Data/bin/"),
                      event.replace("/opt/", "/tmp/"), event + "--unexpected", event.replace("Data Store", "Helper")):
            path.write_text(other + "\n")
            self.assertEqual("rejected", trace.observe(path)["policy"])

    def test_no_process_events_are_distinct_from_verified_events(self):
        for job, line in (("edit", "Compilation completed."), ("server", "Downloading com.unity.searcher@4.9.5")):
            with self.assertRaises(Blocked), trace.Capture(job, self.env) as audit:
                self.populate(audit)
                (self.stage / "run/editor.log").write_text(line)
            _, record = self.safe(job)
            self.assertEqual(("failed", "unobserved"), (record["status"], record["observations"]["run"]["policy"]))

    def test_host_requires_canonical_editor_and_archive_receipts(self):
        (self.stage / "image-id").write_text("sha256:" + "1" * 64 + "\n")
        (self.stage / "run").mkdir()
        path = self.stage / "run/editor.json"
        record = receipt("server")
        valid = policy.receipt_bytes(record)
        path.write_bytes(valid)
        self.assertEqual("2" * 64, trace.toolchain(self.stage, "server", ["run"])["editorSha256"])
        for bad in (CANARY.encode(), b"{}", valid + b"\n", valid.replace(b"--headless", b"--different"),
                    valid.replace(b"2" * 64, b"x" * 64), valid.replace(b"3" * 64, b"e" * 63),
                    valid.replace(b"linux-server", b"linux-other"), policy.receipt_bytes(receipt("linux")),
                    policy.receipt_bytes(dict(record, extra=CANARY)),
                    valid.replace(b'{"archives"', b'{"base":"unreviewed","archives"')):
            path.write_bytes(bad)
            with self.assertRaises(ValueError):
                trace.toolchain(self.stage, "server", ["run"])

    def test_play_rejects_different_valid_images_between_processes(self):
        with self.assertRaises(Blocked), trace.Capture("play", self.env) as audit:
            self.populate(audit)
            (self.stage / "prepare/editor.json").write_bytes(policy.receipt_bytes(receipt("linux", "6")))
        _, record = self.safe("play")
        self.assertIsNone(record["toolchain"])
        self.assertEqual("failed", record["status"])
        self.assertNotEqual(record["originals"]["prepare/editor.json"], record["originals"]["run/editor.json"])

    def test_docker_failure_and_client_exception_have_distinct_attempts(self):
        def fail(argv, **options):
            if job == "linux":
                raise OSError(CANARY)
            Path(argv[argv.index("--cidfile") + 1]).write_text("6" * 64)
            return subprocess.CompletedProcess(argv, 19)

        for job in ("linux", "server"):
            stage = self.stage / job
            stage.mkdir()
            with (mock.patch.object(run, "clean"), mock.patch.object(run, "imported_sources", return_value={}),
                  mock.patch.object(run.subprocess, "run", side_effect=fail),
                  self.assertRaises((Blocked, OSError)), trace.Capture(job, self.env) as audit):
                audit.stage, audit.phase = stage, "run"
                run.invoke("sha256:" + "1" * 64, stage / "run", run.arguments(job)[1], audit)
            _, record = self.safe(job)
            self.assertEqual("failed", record["status"])
            self.assertEqual("unverified", record["leaseReturn"])
            attempt = record["invocations"]["run"]
            self.assertEqual(None if job == "linux" else 19, attempt["exitCode"])
            expected = None if job == "linux" else hashlib.sha256(b"6" * 64).hexdigest()
            self.assertEqual(expected, attempt["containerSha256"])
            self.assertFalse((stage / "run.cid").exists())

    def test_verifier_binds_toolchain_and_docker_attempts_to_originals(self):
        with trace.Capture("play", self.env) as audit:
            self.populate(audit)
        output, record = self.safe("play")
        chain, attempts = record["toolchain"], record["invocations"]
        run_attempt = attempts["run"]
        for changed in (dict(toolchain=None), dict(toolchain=dict(chain, editorSha256="6" * 64)),
                        dict(toolchain=dict(chain, imageSha256="7" * 64)), dict(toolchain=dict(chain, extra=CANARY)),
                        dict(invocations={}), dict(invocations={"run": run_attempt}),
                        *(dict(invocations=dict(attempts, run=dict(run_attempt, **fields))) for fields in (
                            dict(startedUnixMs=0), dict(endedUnixMs="1"), dict(exitCode=1), dict(exitCode=False),
                            dict(containerSha256=CANARY), dict(containerSha256=attempts["prepare"]["containerSha256"]),
                            dict(extra=CANARY))),
                        dict(observations=dict(record["observations"], run=dict(
                            record["observations"]["run"], launches=0, processes=0)))):
            (output / "outcome.json").write_bytes(trace.encode(dict(record, **changed)))
            with self.assertRaises(Blocked):
                trace.verify("play", self.env)

    def test_fail_even_with_valid_xml_if_another_gate_failed(self):
        with self.assertRaises(RuntimeError), trace.Capture("play", self.env) as audit:
            self.populate(audit)
            audit.phase = "identity"
            raise RuntimeError(CANARY)
        output, record = self.safe("play")
        self.assertEqual("Passed", ET.parse(output / "results.xml").getroot().get("result"))
        self.assertEqual(("failed", "identity"), (record["status"], record["phase"]))

    def test_never_follow_private_or_retained_links(self):
        with self.assertRaises(Blocked), trace.Capture("edit", self.env) as audit:
            self.populate(audit)
            xml = self.stage / "run/results.xml"
            xml.unlink()
            xml.symlink_to(self.stage / "job.json")
            other = self.stage / "run/editor.log"
            other.unlink()
            os.mkfifo(other)
        output, record = self.safe("edit")
        self.assertNotIn("run/results.xml", record["originals"])
        self.assertEqual("unreadable", record["observations"]["run"]["policy"])
        linked = output / "results.xml"
        linked.unlink()
        linked.symlink_to(self.stage / "job.json")
        with self.assertRaises((Blocked, OSError)):
            trace.verify("edit", self.env)

    def test_no_unreviewed_data_survives_rehash_or_rename(self):
        with trace.Capture("play", self.env) as audit:
            self.populate(audit)
        output, record = self.safe("play")
        with self.assertRaises(Blocked):
            trace.verify("play", dict(self.env, GITHUB_SHA="2" * 40))
        for key, value in (("GITHUB_RUN_ID", "../x"), ("GITHUB_RUN_ATTEMPT", "00"), ("GITHUB_SHA", "F" * 40)):
            with self.assertRaises(Blocked):
                trace.job_info("play", dict(self.env, **{key: value}))
        with self.assertRaises(Blocked):
            trace.job_info("../play", self.env)
        file = output / "outcome.json"
        extra = output / "editor.log"
        extra.write_text(CANARY)
        with self.assertRaises(Blocked):
            trace.verify("play", self.env)
        extra.unlink()
        for changed in (dict(job="edit"), dict(log=CANARY), dict(target="server"), dict(schema=True),
                        dict(runAttempt="3"), dict(status="failed"), dict(phase="run"), dict(coverage="complete"),
                        dict(leaseReturn="confirmed"), dict(originals={}), dict(observations={}),
                        dict(originals=dict(record["originals"], **{CANARY: "2"*64})),
                        dict(startedUnix=-1), dict(endedUnix=1)):
            file.write_bytes(trace.encode(dict(record, **changed)))
            with self.assertRaises(Blocked):
                trace.verify("play", self.env)
        file.write_bytes(trace.encode(record).replace(b'{"coverage"', b'{"coverage":"partial","coverage"'))
        with self.assertRaises(Blocked):
            trace.verify("play", self.env)
        xml = output / "results.xml"
        original = xml.read_bytes()
        for changed in (original.replace(b'<test-case ', b'<test-case extra="private" '),
                        original.replace(b'</test-run>', b'<output>private</output></test-run>'),
                        original.replace(f"AdditionalCase{len(run.TESTS['play'][2]) + 1}".encode(), CANARY.encode()),
                        original.replace(b'runId="105"', b'runId="106"')):
            xml.write_bytes(changed)
            file.write_bytes(trace.encode(dict(record, resultsSha256=hashlib.sha256(changed).hexdigest())))
            with self.assertRaises(Blocked):
                trace.verify("play", self.env)

    def test_workflow_cli_checks_failed_records_but_never_prints_their_text(self):
        with self.assertRaises(RuntimeError), trace.Capture("linux", self.env):
            raise RuntimeError(CANARY)
        output, _ = self.safe("linux")
        command = [sys.executable, "-IB", trace.__file__, "verify", "linux"]
        result = subprocess.run(command, capture_output=True, env=self.env, timeout=5)
        self.assertEqual(0, result.returncode)
        (output / "outcome.json").write_text(CANARY)
        result = subprocess.run(command, capture_output=True, env=self.env, timeout=5)
        self.assertNotEqual(0, result.returncode)
        self.assertNotIn(CANARY.encode(), result.stderr + result.stdout)
