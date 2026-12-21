"""One trusted Linux host, one protected branch, one publication per reservation."""
import fcntl
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import time

REPO = "crvouga-organization/labyrinth"
REMOTE = f"https://github.com/{REPO}.git"
FLOOR = "LABYRINTH_PREVIOUS_RELEASE_ID"
STATE = Path.home() / ".local/state/labyrinth-publisher"
SIGN_IN = 77  # browser_release.py: the host's Unity sign-in was refused.
RETRY = 1800


def run(*args, data=None, cwd=None, timeout=300):
    return subprocess.run(args, cwd=cwd, input=data, stdout=subprocess.PIPE, text=True,
                          timeout=timeout, check=True).stdout.strip()


def api(path, data=None):
    args = [] if data is None else ["--method", "POST", "--input", "-"]
    return json.loads(run("gh", "api", f"repos/{REPO}/{path}", *args,
                          data=None if data is None else json.dumps(data)))


def check_head(sha):
    branch = api("branches/main")
    if branch["protected"] is not True or branch["commit"]["sha"] != sha:
        raise ValueError("Protected main changed")


def report(sha, outcome, description, run_id=None):
    """Put the release result on the commit. A missed report never stops a release."""
    data = dict(state=outcome, context="release/browser", description=description[:140])
    if run_id:
        data["target_url"] = f"https://github.com/{REPO}/actions/runs/{run_id}"
    try:
        api(f"statuses/{sha}", data)
    except (OSError, ValueError, subprocess.SubprocessError):
        print(f"Could not report {outcome} for {sha}", file=sys.stderr)


def floor():
    variables = api("actions/variables?per_page=100")
    if variables["total_count"] != len(variables["variables"]):
        raise ValueError("Incomplete release floor lookup")
    return int(next((v["value"] for v in variables["variables"] if v["name"] == FLOOR), "0"))


def save(state):
    temp = STATE / "next.json"
    temp.write_text(json.dumps(state))
    temp.replace(STATE / "state.json")


def build(sha, reservation, root):
    if root.exists():
        shutil.rmtree(root)
    run("git", "-c", "core.hooksPath=/dev/null", "clone", "--depth=1", "--single-branch",
        "--branch=main", "--no-tags", REMOTE, root)
    if run("git", "rev-parse", "HEAD", cwd=root) != sha:
        raise ValueError("Checkout changed")
    check_head(sha)
    queue = shutil.which("homelab-heavy")
    output = run(*([queue] if queue else []), sys.executable, "-IB",
                 "tools/headless/browser_release.py", "build", "--run", str(reservation),
                 cwd=root, timeout=7200)
    return json.loads(output.splitlines()[-1])


def publish(state, root):
    sha, number = state["revision"], state["id"]
    check_head(sha)
    if floor() >= number:
        raise ValueError("Already published or superseded")
    tag = f"browser-intake-{number}"
    if not state.get("draft"):
        state["phase"] = "creating"
        save(state)
        draft = api("releases", dict(tag_name=tag, name=tag, target_commitish=sha, draft=True))
        state["phase"] = "ready"
        state["draft"] = int(draft["id"])
        save(state)
    draft = api(f"releases/{state['draft']}")
    if not (draft["draft"] is True and draft["target_commitish"] == sha and draft["tag_name"] == tag):
        raise ValueError("Unexpected intake")
    assets = {item["name"]: item for item in draft["assets"]}
    for target in ("server", "web"):
        for name in ("product.tar.gz", "receipt.json"):
            path = root / ".local/browser-release" / str(number) / "handoff" / target / name
            key = f"{target}-{name}"
            if key in assets:
                if assets[key]["state"] != "uploaded" or assets[key]["size"] != path.stat().st_size:
                    raise ValueError("Incomplete upload")
                continue
            run("gh", "api", "--silent", "--method", "POST",
                f"https://uploads.github.com/repos/{REPO}/releases/{state['draft']}/assets?name={key}",
                "-H", "Content-Type: application/octet-stream", "--input", path, timeout=600)
    check_head(sha)
    state["phase"] = "dispatching"
    save(state)  # An ambiguous response must never dispatch a second production run.
    result = api("actions/workflows/deploy.yml/dispatches", dict(
        ref="main", return_run_details=True, inputs=dict(delivery="publish-web",
        reservation=str(number // 1000), draft=str(state["draft"]), handoff=state["handoff"])))
    state.update(phase="pending", run=int(result["workflow_run_id"]))
    save(state)
    report(sha, "pending", "Publishing to production", state["run"])
    print(f"Dispatched {state['run']} for {number}")


def finish(state):
    job = api(f"actions/runs/{state['run']}")
    if job["status"] != "completed":
        return
    if (job["head_sha"] != state["revision"] or job["event"] != "workflow_dispatch" or
            job["path"] != ".github/workflows/deploy.yml" or job["conclusion"] != "success"):
        state["phase"] = "failed"
        save(state)
        report(state["revision"], "failure", "Publication failed", state["run"])
        raise ValueError("Publication failed, inspect the Actions run")
    jobs = api(f"actions/runs/{state['run']}/jobs?filter=latest&per_page=100")
    if not any(j["name"] == "publish-web" and j["conclusion"] == "success" for j in jobs["jobs"]):
        raise ValueError("Missing successful publication job")
    if floor() < state["id"]:
        run("gh", "variable", "set", FLOOR, "--repo", REPO, "--body", str(state["id"]))
    state["phase"] = "published"
    save(state)
    report(state["revision"], "success", f"Published build {state['id']}", state["run"])
    print(f"Published {state['id']}")


def tick():
    path = STATE / "state.json"
    state = json.loads(path.read_text()) if path.exists() else {}
    root = STATE / "checkout"
    if state.get("phase") == "pending":
        finish(state)
        return
    if state.get("phase") in {"creating", "dispatching"}:
        raise ValueError("Unconfirmed GitHub write, reconcile before continuing")
    sha = run("git", "ls-remote", "--exit-code", REMOTE, "refs/heads/main").split()[0]
    if not re.fullmatch("[0-9a-f]{40}", sha):
        raise ValueError("Invalid main revision")
    blocked = state.get("phase") == "blocked"
    if blocked and state["revision"] == sha and time.time() < state["retry"]:
        return
    if state.get("revision") == sha and not blocked:
        if state["phase"] == "ready":
            publish(state, root)
        elif state["phase"] == "published" and root.exists():
            shutil.rmtree(root)
        return
    runs = api(f"actions/workflows/deploy.yml/runs?branch=main&event=push&head_sha={sha}&per_page=1")
    if not runs["workflow_runs"]:
        return
    row = runs["workflow_runs"][0]
    if row["status"] != "completed" or row["conclusion"] != "success" or row["head_sha"] != sha:
        return
    number = row["id"] * 1000 + row["run_attempt"]
    if number <= floor():
        save(dict(phase="published", revision=sha, id=number))
        return
    report(sha, "pending", "Building on the release host")
    try:
        plan = build(sha, row["id"], root)
    except subprocess.CalledProcessError as error:
        if error.returncode == 75:  # Temporary failure waiting for host capacity.
            raise
        if error.returncode == SIGN_IN:
            save(dict(phase="blocked", revision=sha, id=number, retry=time.time() + RETRY))
            report(sha, "failure", "Unity sign-in needed on the release host. Retries every 30 minutes.")
        else:
            save(dict(phase="failed", revision=sha, id=number))
            report(sha, "failure", "Build failed on the release host. See its publisher journal.")
        raise
    if plan["revision"] != sha or plan["id"] != number or not re.fullmatch("[0-9a-f]{64}", plan["handoff"]):
        raise ValueError("Mismatched native receipt")
    state = dict(plan, phase="ready")
    save(state)
    publish(state, root)


if __name__ == "__main__":
    os.umask(0o077)
    STATE.mkdir(parents=True, exist_ok=True)
    with (STATE / "lock").open("a") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        tick()
