"""Reserve on protected main, compile on the trusted native host, then reopen in Actions."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools/headless"))
import delivery
import native
import turns
sys.path.insert(0, str(ROOT / "tools/release"))
import publisher
from player.build import Checkout, content_digest, local, read_json, require
from player.package import file_digest

REPO = "crvouga-organization/labyrinth"
SEQUENCE = "Browser reservation "
# The publisher allows two hours for the wait and the build together.
WAIT = 2700
FILES = {"product.tar.gz": "ARCHIVE", "receipt.json": "RECEIPT"}


def protected(source):
    delivery.source(source)
    env = os.environ
    require(env["GITHUB_ACTIONS"] == "true" and env["GITHUB_REPOSITORY"] == REPO and
            env["GITHUB_REF"] == "refs/heads/main" and env["GITHUB_REF_PROTECTED"] == "true" and
            env["GITHUB_WORKFLOW_REF"] == delivery.identity.DEPLOY, "Expected protected main")


def reserve(source, record):
    protected(source)
    for job in delivery.TARGETS:
        delivery.policy.module(job, release=True)
    require(record["revision"] == source.revision and record["format"] == 1 and
            record["content"] == content_digest(record["contentInputs"], source.trees),
            "Different release bake")
    os.environ["BUILD"] = str(int(os.environ["GITHUB_RUN_ID"]) * 1000 + int(os.environ["GITHUB_RUN_ATTEMPT"]))
    return delivery.identity.inputs(source.revision, record["content"], True)


def api(path, output=None):
    command = ["gh", "api", "--hostname", "github.com", "repos/" + REPO + "/" + path]
    if output is not None:
        command += ["-H", "Accept: application/octet-stream"]
    response = subprocess.run(command, stdin=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                              stdout=output or subprocess.PIPE, timeout=240, check=True)
    if output is None:
        return json.loads(response.stdout)


def number(value):
    require(isinstance(value, str) and re.fullmatch(r"[1-9][0-9]{0,17}", value), "Expected positive ID")
    return int(value)


def reservation(source, requested):
    run_id = number(requested)
    branch = api("branches/main")
    require(not source.dirty and branch["protected"] is True and branch["commit"]["sha"] == source.revision,
            "Expected the current protected main commit")
    path = f"actions/runs/{run_id}"
    run = api(path)
    require(run["id"] == run_id and run["head_sha"] == source.revision and run["head_branch"] == "main" and
            run["path"] == ".github/workflows/deploy.yml" and run["event"] in ("push", "workflow_dispatch") and
            run["head_repository"]["full_name"] == REPO and run["repository"]["full_name"] == REPO and
            run["status"] == "completed" and run["conclusion"] == "success" and
            1 <= run["run_attempt"] < 1000, "Missing successful main release preparation")
    build = run_id * 1000 + run["run_attempt"]
    prefix = f"{SEQUENCE}{build} "
    jobs = api(path + "/jobs?filter=latest&per_page=100")
    receipts = [row["name"][len(prefix):] for row in jobs["jobs"]
                if row["name"].startswith(prefix) and row["conclusion"] == "success" and
                row["head_sha"] == source.revision]
    require(len(receipts) == 1 and re.fullmatch(r"[0-9a-f]{64}", receipts[0]) and build < 2**63,
            "Missing protected browser content receipt")
    return dict(id=build, revision=source.revision, content=receipts[0])


def inventory(directory):
    pins = {}
    for target in delivery.TARGETS:
        for name, key in FILES.items():
            pins[target.upper() + "_" + key + "_SHA256"] = file_digest(local(directory / target / name))
    return pins, hashlib.sha256(json.dumps(pins, sort_keys=True, separators=(",", ":")).encode("ascii")).hexdigest()


def build(initial, run_id):
    native.host()
    plan = reservation(initial, run_id)

    def current():
        require(reservation(initial, run_id) == plan, "Release preparation changed")

    def still_current():
        """Drop a release that main has replaced. An unanswered question can wait for the last check."""
        try:
            current()
        except subprocess.SubprocessError:
            print("Could not ask whether main moved. Building on.", file=sys.stderr, flush=True)

    # Nothing is staged while this release waits. Its place in line is lost only when it gives up.
    with turns.hold("unity", f"release {plan['id']}", WAIT):
        result = compile_pair(initial, plan, local(ROOT / ".local/browser-release" / str(plan["id"])), still_current)
    current()
    return result


def compile_pair(initial, plan, base, still_current=lambda: None):
    native.host()
    still_current()
    base.mkdir(mode=0o700, parents=True)
    print(f"Compiling {plan['id']} at {initial.revision}", file=sys.stderr, flush=True)
    source = native.export(initial, base / "Source")
    runner = native.run
    previous = runner.doctor.PROJECT
    runner.doctor.PROJECT = source.root
    try:
        runner.doctor.project_lock(source.root)
        native.installation(runner, Path.home())
        work = source.root / ".local/headless"
        work.mkdir(mode=0o700, parents=True)
        record = native.bake(source, work, runner)
        require(record["content"] == plan["content"], "Local and reserved content differ")
        handoff = base / "handoff"
        handoff.mkdir()
        for target in delivery.TARGETS:
            still_current()
            print("Building " + target, file=sys.stderr, flush=True)
            native.compile_target(source, target, work, record, runner, reservation=plan)
            delivery.package(source, target, base, reservation=plan)
            (base / "candidate").rename(handoff / target)
        native.pristine(source)
        require(native.check_bake(source, work, runner) == record, "Changed bake")
        return dict(plan, handoff=inventory(handoff)[1])
    finally:
        runner.doctor.PROJECT = previous


def ci_plan(source, *, builder=True):
    protected(source)
    env = os.environ
    if builder:
        require(env["RUNNER_ENVIRONMENT"] == "self-hosted" and env["RUNNER_ARCH"] == "X64",
                "Expected the protected homelab build")
    else:
        require(env["GITHUB_EVENT_NAME"] == "push", "Expected a push reservation")
    build = delivery.identity.release_id(source.revision)
    require(build % 1000 == number(env["GITHUB_RUN_ATTEMPT"]) and
            re.fullmatch(r"[0-9a-f]{64}", env["EXPECTED_CONTENT"]),
            "Invalid prepared homelab release")
    return dict(id=build, revision=source.revision, content=env["EXPECTED_CONTENT"])


def compile_isolated(plan, directory):
    try:
        result = compile_pair(Checkout.inspect(ROOT), json.loads(plan), Path(directory))
    except native.SignInRequired:
        raise SystemExit(publisher.SIGN_IN) from None
    print(json.dumps(result))


def ci_build(source, directory, plan):
    # Only the protected workflow admits a build. Its editor subprocess
    # inherits the local Unity session and SDK path, without Actions inputs.
    env = native.environment()
    command = [sys.executable, "-IB", "-c",
               "import sys; sys.path.insert(0, sys.argv[1]); "
               "import browser_release as release; "
               "release.compile_isolated(sys.argv[2], sys.argv[3])",
               str(ROOT / "tools/headless"), json.dumps(plan), str(directory)]
    try:
        output = subprocess.check_output(command, env=env, text=True)
    except subprocess.CalledProcessError as error:
        if error.returncode == publisher.SIGN_IN:
            raise native.SignInRequired(native.SIGN_IN_MESSAGE) from None
        raise
    return json.loads(output.splitlines()[-1])


def ci_restore(source, directory, plan):
    handoff = directory / "handoff"
    pins, digest = inventory(handoff)
    require(digest == os.environ["HANDOFF"], "Different homelab handoff")
    local(ROOT / ".local").mkdir(mode=0o700, exist_ok=True)
    delivery.restore_browser(source, handoff, reservation=plan, digests=pins)
    return plan


def ci_upload(source, directory, plan):
    require(os.environ["GITHUB_EVENT_NAME"] == "push", "Only push builds enter private intake")
    publisher.check_head(source.revision)
    handoff = directory / "handoff"
    require(inventory(handoff)[1] == os.environ["HANDOFF"], "Changed build before upload")
    state = plan.copy()
    publisher.upload(state, handoff, lambda _: None)
    return dict(draft=number(str(state["draft"])))


def download(plan, draft_id, destination, expected):
    require(re.fullmatch(r"[a-f0-9]{64}", expected), "Invalid independent package digest")
    info = api(f"releases/{number(draft_id)}")
    require(info["draft"] is True and info["target_commitish"] == plan["revision"] and
            info["author"]["login"] == ("github-actions[bot]" if os.environ["GITHUB_EVENT_NAME"] == "push"
                                          else os.environ["GITHUB_ACTOR"]) and
            info["tag_name"] == "browser-intake-" + str(plan["id"]), "Wrong handoff draft")
    assets = {row["name"]: row for row in info["assets"]}
    require(len(assets) == len(info["assets"]) == 4, "Expected just the two packages and receipts")
    destination.mkdir(mode=0o700)
    for target in delivery.TARGETS:
        (destination / target).mkdir()
        for file in FILES:
            entry = assets[target + "-" + file]
            limit = 1 << 20 if file.endswith(".json") else 768 << 20
            require(entry["state"] == "uploaded" and 0 < entry["size"] <= limit, "Incomplete handoff")
            path = destination / target / file
            with path.open("xb") as stream:
                api(f"releases/assets/{number(str(entry['id']))}", stream)
            require(entry["size"] == path.stat().st_size, "Truncated handoff")
    digests, actual = inventory(destination)
    require(actual == expected, "Different release handoff")
    return digests


def restore(source, directory):
    protected(source)
    env = os.environ
    if env["GITHUB_EVENT_NAME"] == "push":
        # The current run cannot be completed yet. Its successful reservation
        # and build jobs supply the plan and digest directly through needs.
        plan = ci_plan(source, builder=False)
        publisher.check_head(source.revision)
    else:
        require(env["GITHUB_EVENT_NAME"] == "workflow_dispatch", "Expected an explicit publication request")
        plan = reservation(source, env["RESERVATION"])
    require(plan["id"] > int(env["LABYRINTH_PREVIOUS_RELEASE_ID"]), "Stale build")
    destination = directory / "handoff"
    pins = download(plan, env["DRAFT"], destination, env["HANDOFF"])
    local(ROOT / ".local").mkdir(mode=0o700, exist_ok=True)
    packages = delivery.restore_browser(source, destination, reservation=plan, digests=pins)
    return dict(plan, **packages)


def main(argv):
    parser = argparse.ArgumentParser(allow_abbrev=False)
    commands = parser.add_subparsers(required=True, dest="step")
    commands.add_parser("reserve")
    commands.add_parser("restore")
    commands.add_parser("build-ci")
    commands.add_parser("restore-ci")
    commands.add_parser("upload-ci")
    commands.add_parser("build").add_argument("--run", required=True)
    args = parser.parse_args(argv)
    os.umask(0o077)
    source = Checkout.inspect(ROOT)
    if args.step == "build":
        return build(source, args.run)
    temp = local(Path(os.environ["RUNNER_TEMP"]))
    if args.step == "reserve":
        result = reserve(source, read_json(temp / "content/receipt.json"))
    elif args.step == "restore":
        result = restore(source, temp)
    else:
        plan = ci_plan(source)
        operation = {"build-ci": ci_build, "restore-ci": ci_restore, "upload-ci": ci_upload}[args.step]
        result = operation(source, temp / f"browser-{plan['id']}", plan)
    with Path(os.environ["GITHUB_OUTPUT"]).open("a", encoding="ascii") as output:
        for key, value in result.items():
            print(f"{key}={value}", file=output)
    return result


if __name__ == "__main__":
    try:
        print(json.dumps(main(sys.argv[1:]), sort_keys=True))
    except native.SignInRequired as error:
        print(f"Browser release stopped. {error}", file=sys.stderr)
        raise SystemExit(77) from None  # The publisher retries this one.
    except turns.Busy as error:
        print(f"Browser release put off. {error}", file=sys.stderr)
        raise SystemExit(turns.BUSY) from None  # Not a failed attempt. The publisher asks again.
    except (OSError, KeyError, ValueError, delivery.policy.Blocked) as error:
        raise SystemExit(f"Browser release stopped. {error}") from None
    except subprocess.SubprocessError:
        raise SystemExit("Failed to verify GitHub metadata, retrieve products or run a build step.") from None
