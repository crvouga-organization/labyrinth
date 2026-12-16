"""Bounded summaries of private Headless Editor jobs and their observed log lines."""

import hashlib
import io
import json
import os
from pathlib import Path
import re
import stat
import sys
import time
import xml.etree.ElementTree as ET

if __name__ == "__main__":  # Standalone verification under python -I.
    sys.path.insert(0, str(Path(__file__).resolve().parent))
import packages
import policy
from policy import Blocked


TESTS = {
    "edit": ("EditMode", "Labyrinth.Tests", (
        "Labyrinth.Tests.AuthorityTests.AdmitOnlyFreshInput",
        "Labyrinth.Tests.Journey.JourneyTests.BothSurveyedLandfallsReturnThroughTheirOpeningsAndPayOnce",
        "Labyrinth.Tests.Journey.JourneyTests.CrewKeepTheirFootingOnTheMarketSlopeAcrossReload",
    )),
    "play": ("StandaloneLinux64", "Labyrinth.PlayTests", (
        "Labyrinth.PlayTests.VoyageTests.BoardFromDeck",
        "Labyrinth.PlayTests.VoyageTests.DeckTurnKeepsDistrictBounds",
        "Labyrinth.PlayTests.VoyageTests.DesktopResourcesSurvivePlayerBuild",
        "Labyrinth.PlayTests.VoyageTests.InstalledTrialStartsOnDeck",
    )),
}
PHASES = ("preflight", "checkout", "staging", "image", "prepare", "run", "identity", "tests", "build", "complete")
EVENT = re.compile(r"(?:(?P<launches>Launching)|(?P<processes>Starting\s+process)|"
                   r"(?P<downloads>Downloading))(?=[\s:]|$)", re.IGNORECASE)
REGISTRY = {entry for name, version in packages.REGISTRY.items() for entry in (
    f"com.unity.{name}@{version}",
    f"https://packages.unity.com/com.unity.{name}/-/com.unity.{name}-{version}.tgz",
)}
RESULTS = ("Passed", "Failed", "Skipped", "Inconclusive")
MAX_INPUT = 512 * 1024 * 1024
MAX_XML = 2 * 1024 * 1024
MAX_LINE = 256 * 1024
MAX_COUNT = 65535
MAX_SUMMARY = 32 * 1024


def require(condition):
    if not condition:
        raise Blocked("Invalid or incomplete Headless Editor evidence")


def open_regular(path, limit):
    # A container can write its /evidence mount. Never follow its links, read
    # a pipe or let an output grow without bound during collection.
    require(not path.parent.is_symlink())
    stream = os.fdopen(os.open(path, os.O_RDONLY | os.O_NONBLOCK | os.O_NOFOLLOW), "rb")
    info = os.fstat(stream.fileno())
    if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or info.st_size > limit:
        stream.close()
        raise Blocked("Invalid Headless Editor evidence file")
    return stream


def read_bytes(path, limit):
    with open_regular(path, limit) as source:
        raw = source.read(limit + 1)
        require(len(raw) <= limit)
        return raw


def digest(path):
    value = hashlib.sha256()
    with open_regular(path, MAX_INPUT) as source:
        for chunk in iter(lambda: source.read(1024 * 1024), b""):
            require(source.tell() <= MAX_INPUT)
            value.update(chunk)
    return value.hexdigest()


def observe(path):
    counts = dict.fromkeys(EVENT.groupindex, 0)
    state = "missing"
    if path is not None:
        try:
            with open_regular(path, MAX_INPUT) as source, io.TextIOWrapper(
                    source, encoding="utf-8-sig", errors="replace") as lines:
                state = "unreadable"
                for line in iter(lambda: lines.readline(MAX_LINE + 1), ""):
                    require(source.tell() <= MAX_INPUT)
                    if state == "unreadable":
                        state = "unobserved"
                    event = EVENT.match(line.lstrip())
                    if event:
                        require(len(line) <= MAX_LINE)
                        category = event.lastgroup
                        counts[category] = min(MAX_COUNT, counts[category] + 1)
                        command = event.string[event.end():].strip().removeprefix(":").strip()
                        try:
                            if category == "downloads":
                                policy.check_surface((command,))
                                require(command in REGISTRY)
                            else:
                                command = re.sub(r"^(?:external\s+)?process\s*:\s*", "", command, flags=re.I)
                                policy.check_observed_process(command)
                                if state != "rejected":
                                    state = "checked"
                        except Blocked:
                            state = "rejected"
                    # Skip an unrelated long line in chunks. Never interpret
                    # text in the middle of a line as a new process entry.
                    while len(line) > MAX_LINE and not line.endswith("\n"):
                        line = lines.readline(MAX_LINE + 1)
                        require(source.tell() <= MAX_INPUT)
        except FileNotFoundError:
            state = "missing"
        except (OSError, ValueError):
            state = "unreadable"
    return dict(counts, policy=state)


def xml_root(raw):
    text = raw.decode("utf-8-sig")
    require("\0" not in text and "<!DOCTYPE" not in text and "<!ENTITY" not in text)
    return ET.fromstring(text)


def duration(node):
    value = node.get("duration")
    if value is None:
        return {}
    require(re.fullmatch(r"[0-9]{1,5}(?:\.[0-9]{1,16})?(?:[Ee][+-]?[0-9]{1,2})?", value))
    seconds = float(value)
    require(0 <= seconds <= 86400)
    return {"duration": f"{seconds:.6f}"}


def tests(root, job):
    """Project the NUnit document onto reviewed names, finite durations and counts."""
    require(root.tag == "test-run" and root.get("result") in RESULTS)
    names = set()
    ids = set()
    cases = []
    required = TESTS[job][2]
    passed = root.get("result") == "Passed"
    for node in root.iter():
        if node is not root:
            require(node.tag != "test-run")
        if node.tag not in ("test-run", "test-suite"):
            require(all(child.tag not in ("test-case", "test-suite") for child in node))
        if node.tag in ("failure", "reason"):
            passed = False
        if node.tag in ("test-run", "test-suite", "test-case"):
            if (node.get("result", "Passed") != "Passed" or node.get("label")
                    or node.get("runstate", "Runnable") != "Runnable"
                    or any(node.get(k, "0") != "0" for k in ("failed", "skipped", "inconclusive", "warnings"))):
                passed = False
        if node.tag != "test-case":
            continue
        name = node.get("fullname", "")
        require(name and name == name.strip() and len(name) <= 512 and name not in names and len(names) < 128)
        names.add(name)
        if "id" in node.attrib:
            case_id = node.get("id")
            require(case_id and case_id not in ids)
            ids.add(case_id)
        result = node.get("result")
        require(result in RESULTS)
        safe_name = name if name in required else f"AdditionalCase{len(names)}"
        cases.append(dict(fullname=safe_name, result=result, **duration(node)))
    require(cases and root.get("total") == str(len(cases)))
    counts = {kind.lower(): str(sum(case["result"] == kind for case in cases)) for kind in RESULTS}
    for key, count in counts.items():
        require(root.get(key, None if key == "passed" else "0") == count)
    passed = passed and set(required) <= names and counts["passed"] == str(len(cases))
    return ("Passed" if passed else "Failed"), cases, duration(root)


def read_tests(path, job):
    try:
        return tests(xml_root(read_bytes(path, MAX_XML)), job)
    except (ET.ParseError, OSError, ValueError) as exc:
        raise Blocked("Missing or malformed required Unity test evidence") from exc


def require_tests(path, job):
    result, cases, _ = read_tests(path, job)
    if result != "Passed":
        raise Blocked("Missing, skipped or unsuccessful Unity tests")
    return len(cases)


def xml_summary(binding, original, source, report=None):
    result, cases, elapsed = report or ("Failed", (), {})
    root = ET.Element("test-run", **binding, source=source, originalSha256=original,
                      required=",".join(TESTS[binding["job"]][2]),
                      result=result, total=str(len(cases)), **elapsed)
    for kind in RESULTS:
        root.set(kind.lower(), str(sum(case["result"] == kind for case in cases)))
    for case in cases:
        ET.SubElement(root, "test-case", **case)
    return ET.tostring(root, encoding="utf-8", xml_declaration=True) + b"\n"


def job_info(job, env):
    require(job in TESTS or job in policy.TARGETS)
    binding = dict(revision=env.get("GITHUB_SHA", ""), job=job,
                   target="linux" if job in TESTS else job,
                   runId=env.get("GITHUB_RUN_ID", ""), runAttempt=env.get("GITHUB_RUN_ATTEMPT", ""))
    require(re.fullmatch("[a-f0-9]{40}", binding["revision"]))
    require(all(re.fullmatch("[1-9][0-9]{0,19}", binding[field]) for field in ("runId", "runAttempt")))
    base = Path(env.get("RUNNER_TEMP", ""))
    require(base.is_absolute() and base.resolve(strict=True) == base and base.is_dir())
    return binding, base / f"labyrinth-evidence-{binding['runId']}-{binding['runAttempt']}-{job}"


def invocations(job):
    return ("prepare", "run") if job == "play" else ("run",)


def files(job):
    names = {"job.json", "image.log", "image-id"}
    for step in invocations(job):
        names.update(f"{step}/{name}" for name in ("container.log", "editor.json", "editor.log"))
    if job in TESTS:
        names.add("run/results.xml")
        if job == "play":
            names.add("prepare/identity.json")
    else:
        names.update(("run/identity.json", "run/build.json"))
    return names


def toolchain(stage, target, steps):
    """Check the host's image ID and every available in-container receipt."""
    raw = read_bytes(stage / "image-id", 80)
    match = re.fullmatch(rb"sha256:([a-f0-9]{64})\n?", raw)
    require(match and steps)
    first = None
    for step in steps:
        data = read_bytes(stage / step / "editor.json", 8192)
        receipt = json.loads(data)
        hashes = policy.check_receipt(receipt, target)
        require(data == policy.receipt_bytes(receipt) and (first is None or first == data))
        first = data
    return dict(imageSha256=match[1].decode(), editorSha256=receipt["editor_sha256"], archives=hashes)


def container_digest(path):
    """Use only the temporary ID written by this Docker invocation."""
    try:
        raw = read_bytes(path, 65)
        require(re.fullmatch(rb"[a-f0-9]{64}\n?", raw))
        return hashlib.sha256(raw.rstrip(b"\n")).hexdigest()
    except (OSError, ValueError):
        return None
    finally:
        path.unlink(missing_ok=True)


def completed(attempts, job):
    return (set(attempts) == set(invocations(job))
            and all(a["exitCode"] == 0 and a["containerSha256"] for a in attempts.values())
            and len({a["containerSha256"] for a in attempts.values()}) == len(attempts))


def encode(record):
    return (json.dumps(record, sort_keys=True, separators=(",", ":")) + "\n").encode()


class Capture:
    """Only the host writes the fresh, unmounted directory used for retention."""

    def __init__(self, job, env):
        self.binding, self.output = job_info(job, env)
        self.job = job
        self.started = int(time.time())
        self.stage = None
        self.phase = "preflight"
        self.invocations = {}

    def __enter__(self):
        self.output.mkdir(mode=0o700)
        return self

    def __exit__(self, error, *_):
        require(self.phase in PHASES[:-1])
        originals = {}
        if self.stage:
            for name in files(self.job):
                try:
                    originals[name] = digest(self.stage / name)
                except (OSError, ValueError):
                    pass  # Unavailable or unsafe originals cannot support success.
        observations = {step: observe(self.stage / step / "editor.log" if self.stage else None)
                        for step in invocations(self.job)}
        chain = None
        steps = [step for step in invocations(self.job) if f"{step}/editor.json" in originals]
        if steps:
            try:
                chain = toolchain(self.stage, self.binding["target"], steps)
            except (OSError, ValueError, RecursionError):
                pass  # A bad receipt may still have a private digest for diagnosis.
        ok = (error is None and set(originals) == files(self.job)
              and chain is not None and completed(self.invocations, self.job)
              and all(item["policy"] == "checked" for item in observations.values()))
        record = dict(self.binding, schema=1, coverage="partial", leaseReturn="unverified",
                      startedUnix=self.started, endedUnix=int(time.time()),
                      originals=originals, observations=observations,
                      invocations=self.invocations, toolchain=chain)
        if self.job in TESTS:
            original = originals.get("run/results.xml", "")
            source, report = "missing", None
            if original:
                try:
                    report = read_tests(self.stage / "run/results.xml", self.job)
                    source = "parsed"
                except Blocked:
                    source = "invalid"
            ok = ok and report is not None and report[0] == "Passed"
            xml = xml_summary(self.binding, original, source, report)
            (self.output / "results.xml").write_bytes(xml)
            record["resultsSha256"] = hashlib.sha256(xml).hexdigest()
        record.update(status="passed" if ok else "failed", phase="complete" if ok else self.phase)
        (self.output / "outcome.json").write_bytes(encode(record))
        if error is None:
            require(ok)


def verify_native(record, passed):
    """Rebuild receipt digests, including the distinct Play preparation."""
    job, chain, originals = record["job"], record["toolchain"], record["originals"]
    if chain is not None:
        require(isinstance(chain, dict) and set(chain) == {"imageSha256", "editorSha256", "archives"})
        require(isinstance(chain["imageSha256"], str) and re.fullmatch("[a-f0-9]{64}", chain["imageSha256"]))
        iid = ("sha256:" + chain["imageSha256"]).encode()
        require(originals.get("image-id") in (hashlib.sha256(iid + end).hexdigest() for end in (b"", b"\n")))
        expected = policy.editor_receipt(record["target"], chain["editorSha256"], chain["archives"])
        digest = hashlib.sha256(policy.receipt_bytes(expected)).hexdigest()
        receipts = {value for key, value in originals.items() if key.endswith("/editor.json")}
        require(receipts == {digest})
    require(not passed or chain is not None)
    attempts = record["invocations"]
    require(isinstance(attempts, dict) and set(attempts) == set(invocations(job)[:len(attempts)]))
    previous = record["startedUnix"] * 1000
    for step in invocations(job):
        if step not in attempts:
            require(not any(key.startswith(step + "/") for key in originals))
            continue
        item = attempts[step]
        require(isinstance(item, dict) and set(item) == {"startedUnixMs", "endedUnixMs", "exitCode", "containerSha256"})
        begin, end = item["startedUnixMs"], item["endedUnixMs"]
        require(type(begin) is int and type(end) is int and previous <= begin <= end < (record["endedUnix"] + 1) * 1000)
        previous = end
        code, marker = item["exitCode"], item["containerSha256"]
        require(code is None or (type(code) is int and -64 <= code <= 255))
        require(marker is None or (isinstance(marker, str) and re.fullmatch("[a-f0-9]{64}", marker)))
    require(not passed or completed(attempts, job))


def verify(job, env):
    """Allowlist and reconstruct every retained byte before workflow upload."""
    binding, output = job_info(job, env)
    expected = {"outcome.json", "results.xml"} if job in TESTS else {"outcome.json"}
    require(not output.is_symlink())
    with os.scandir(output) as entries:
        require(all(entry.name in expected for entry in entries))
    raw = read_bytes(output / "outcome.json", 16 * 1024)
    record = json.loads(raw)
    require(isinstance(record, dict) and raw == encode(record))
    fixed = dict(binding, schema=1, coverage="partial", leaseReturn="unverified")
    allowed = {"startedUnix", "endedUnix", "phase", "status", "originals", "observations", "invocations", "toolchain"}
    require(set(record) == fixed.keys() | allowed | ({"resultsSha256"} if job in TESTS else set()))
    require(all(type(record[key]) is type(value) and record[key] == value for key, value in fixed.items()))
    require(all(type(record[key]) is int for key in ("startedUnix", "endedUnix")))
    require(0 < record["startedUnix"] <= record["endedUnix"] < 10**11)
    require(record["phase"] in PHASES)
    passed = record["phase"] == "complete"
    require(record["status"] == ("passed" if passed else "failed"))
    originals = record["originals"]
    require(isinstance(originals, dict) and set(originals) <= files(job))
    require(all(isinstance(v, str) and re.fullmatch("[a-f0-9]{64}", v) for v in originals.values()))
    require(not passed or set(originals) == files(job))
    verify_native(record, passed)
    observations = record["observations"]
    require(isinstance(observations, dict) and set(observations) == set(invocations(job)))
    for step, summary in observations.items():
        require(isinstance(summary, dict) and set(summary) == EVENT.groupindex.keys() | {"policy"})
        require(all(type(summary[k]) is int and 0 <= summary[k] <= MAX_COUNT for k in EVENT.groupindex))
        require(summary["policy"] in ("checked", "rejected", "missing", "unreadable", "unobserved"))
        require(not passed or summary["policy"] == "checked")
        if summary["policy"] in ("checked", "unobserved"):
            require(f"{step}/editor.log" in originals)
            require(bool(summary["launches"] or summary["processes"]) == (summary["policy"] == "checked"))
    if job in TESTS:
        xml = read_bytes(output / "results.xml", MAX_SUMMARY)
        require(hashlib.sha256(xml).hexdigest() == record["resultsSha256"])
        root = xml_root(xml)
        source = root.get("source")
        original = originals.get("run/results.xml", "")
        require(source in (("parsed", "invalid") if original else ("missing",)))
        report = tests(root, job) if source == "parsed" else None
        require(not passed or (report is not None and report[0] == "Passed"))
        require(xml == xml_summary(binding, original, source, report))
    return record


if __name__ == "__main__":
    try:
        require(len(sys.argv) == 3 and sys.argv[1] == "verify")
        verify(sys.argv[2], os.environ)
    except (Blocked, ET.ParseError, OSError, ValueError, TypeError, KeyError, RecursionError):
        sys.exit("BLOCKED Missing or invalid sanitized job evidence")
    print("Verified sanitized Headless Editor evidence")
