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
TRIES = 2  # Checks, build and publication each get one more attempt before a person looks.
SITE = "https://labyrinth.chrisvouga.dev/play/"
CONFIRM = 900


def run(*args, data=None, cwd=None, timeout=300):
    return subprocess.run(args, cwd=cwd, input=data, stdout=subprocess.PIPE, text=True,
                          timeout=timeout, check=True).stdout.strip()


def api(path, data=None):
    args = [] if data is None else ["--method", "POST", "--input", "-"]
    return json.loads(run("gh", "api", f"repos/{REPO}/{path}", *args,
                          data=None if data is None else json.dumps(data)))


def head():
    sha = run("git", "ls-remote", "--exit-code", REMOTE, "refs/heads/main").split()[0]
    if not re.fullmatch("[0-9a-f]{40}", sha):
        raise ValueError("Invalid main revision")
    return sha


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


def rerun(run_id, action):
    """Ask once. The caller has already recorded the request."""
    try:
        run("gh", "api", "--silent", "--method", "POST", f"repos/{REPO}/actions/runs/{run_id}/{action}")
    except subprocess.CalledProcessError:
        return False
    return True


def supersede(state, sha):
    save(dict(phase="superseded", revision=state["revision"], id=state["id"]))
    report(state["revision"], "error", f"Not released. Main moved on to {sha[:8]}.")
    print(f"Superseded {state['id']}")


def save(state):
    temp = STATE / "next.json"
    temp.write_text(json.dumps(state))
    temp.replace(STATE / "state.json")


def build(sha, reservation, root):
    if root.exists():
        shutil.rmtree(root)
    run("git", "-c", "core.hooksPath=/dev/null", "clone", "--depth=1", "--single-branch",
        "--branch=main", "--no-tags", REMOTE, root, timeout=900)  # A busy disk is slow, not broken.
    if run("git", "rev-parse", "HEAD", cwd=root) != sha:
        raise ValueError("Checkout changed")
    check_head(sha)
    # It waits for its own turn on this computer, and exits with 75 if none came.
    output = run(sys.executable, "-IB", "tools/headless/browser_release.py", "build", "--run", str(reservation),
                 cwd=root, timeout=7200)
    plan = json.loads(output.splitlines()[-1])
    receipt = root / ".local/browser-release" / str(plan["id"]) / "handoff/web/receipt.json"
    return dict(plan, package=json.loads(receipt.read_text())["packageSha256"])


def upload(state, handoff, checkpoint):
    """Only the four frozen files go to a private draft. CI starts with a fresh attempt."""
    sha, number = state["revision"], state["id"]
    tag = f"browser-intake-{number}"
    if not state.get("draft"):
        state["phase"] = "creating"
        checkpoint(state)
        draft = api("releases", dict(tag_name=tag, name=tag, target_commitish=sha, draft=True))
        state["phase"] = "ready"
        state["draft"] = int(draft["id"])
        checkpoint(state)
    draft = api(f"releases/{state['draft']}")
    if not (draft["draft"] is True and draft["target_commitish"] == sha and draft["tag_name"] == tag):
        raise ValueError("Unexpected intake")
    assets = {item["name"]: item for item in draft["assets"]}
    for target in ("server", "web"):
        for name in ("product.tar.gz", "receipt.json"):
            path = handoff / target / name
            key = f"{target}-{name}"
            if key in assets:
                if assets[key]["state"] == "uploaded" and assets[key]["size"] == path.stat().st_size:
                    continue
                run("gh", "api", "--silent", "--method", "DELETE",
                    f"repos/{REPO}/releases/assets/{assets[key]['id']}")  # An interrupted upload.
            run("gh", "api", "--silent", "--method", "POST",
                f"https://uploads.github.com/repos/{REPO}/releases/{state['draft']}/assets?name={key}",
                "-H", "Content-Type: application/octet-stream", "--input", path, timeout=600)


def publish(state, root):
    sha, number = state["revision"], state["id"]
    check_head(sha)
    if floor() >= number:
        raise ValueError("Already published or superseded")
    tag = f"browser-intake-{number}"
    # The last request got no answer. Look for its result before asking again.
    if state["phase"] == "creating":
        found = [row for row in api("releases?per_page=100") if row["draft"] and row["tag_name"] == tag]
        if found:
            state.update(phase="ready", draft=int(found[0]["id"]))
            save(state)
    elif state["phase"] == "dispatching":
        runs = api(f"actions/workflows/deploy.yml/runs?event=workflow_dispatch&head_sha={sha}&per_page=100")
        found = [row for row in runs["workflow_runs"] if row["display_title"] == title(state)]
        if found:
            dispatched(state, found[0]["id"])
            return
    upload(state, root / ".local/browser-release" / str(number) / "handoff", save)
    check_head(sha)
    state["phase"] = "dispatching"
    save(state)
    result = api("actions/workflows/deploy.yml/dispatches", dict(
        ref="main", return_run_details=True, inputs=dict(delivery="publish-web",
        reservation=str(number // 1000), draft=str(state["draft"]), handoff=state["handoff"])))
    dispatched(state, result["workflow_run_id"])


def title(state):
    """The run-name in deploy.yml, which identifies a dispatch whose response was lost."""
    return f"Publish reservation {state['id'] // 1000} from draft {state['draft']}"


def dispatched(state, run_id):
    state.update(phase="pending", run=int(run_id))
    save(state)
    report(state["revision"], "pending", "Testing in browsers, then deploying", state["run"])
    print(f"Dispatched {state['run']} for {state['id']}")


def finish(state):
    job = api(f"actions/runs/{state['run']}")
    if job["status"] != "completed":
        return
    ours = (job["head_sha"] == state["revision"] and job["event"] == "workflow_dispatch" and
            job["path"] == ".github/workflows/deploy.yml")
    if not ours or job["conclusion"] != "success":
        main = head()
        if main != state["revision"]:
            supersede(state, main)
            return
        if ours and job["run_attempt"] < TRIES and not state.get("rerun"):
            state["rerun"] = True
            save(state)
            if rerun(state["run"], "rerun-failed-jobs" if job["conclusion"] == "failure" else "rerun"):
                report(state["revision"], "pending", "Publication failed once. Trying again.", state["run"])
                print(f"Publication {state['run']} failed, trying again")
                return
        state["phase"] = "failed"
        save(state)
        report(state["revision"], "failure", "Publication failed. Open the run for the failed step.", state["run"])
        raise ValueError("Publication failed, inspect the Actions run")
    jobs = api(f"actions/runs/{state['run']}/jobs?filter=latest&per_page=100")
    if not any(j["name"] == "publish-web" and j["conclusion"] == "success" for j in jobs["jobs"]):
        raise ValueError("Missing successful publication job")
    if floor() < state["id"]:
        run("gh", "variable", "set", FLOOR, "--repo", REPO, "--body", str(state["id"]))
    state.update(phase="confirming", deadline=time.time() + CONFIRM)
    save(state)
    confirm(state)


def live():
    """The Web package players receive now, once the room directory also answers."""
    fetch = ("curl", "-fsS", "--max-time", "30")
    rooms = json.loads(run(*fetch, SITE + "api/rooms"))
    found = re.search('data-package="([0-9a-f]{64})"', run(*fetch, SITE))
    return found[1] if found and isinstance(rooms["rooms"], list) else None


def verify_live(package):
    if not re.fullmatch("[a-f0-9]{64}", package):
        raise ValueError("Invalid Web package digest")
    deadline = time.monotonic() + CONFIRM
    while True:
        try:
            if live() == package:
                return
        except (KeyError, OSError, TypeError, ValueError, subprocess.SubprocessError):
            pass
        if time.monotonic() >= deadline:
            raise ValueError("The live site does not serve the published build")
        time.sleep(30)


def confirm(state):
    try:
        serving = live()
    except (KeyError, OSError, TypeError, ValueError, subprocess.SubprocessError):
        serving = None
    if serving != state["package"]:
        if time.time() < state["deadline"]:
            return
        state["phase"] = "failed"
        save(state)
        report(state["revision"], "failure", f"Deployed build {state['id']}, but the live site does not serve it.",
               state["run"])
        raise ValueError("The live site does not serve the published build")
    state["phase"] = "published"
    save(state)
    current = STATE / "checkout/tools/release/publisher.py"
    stale = current.exists() and current.read_bytes() != Path(__file__).read_bytes()
    report(state["revision"], "success", f"Live build {state['id']}" +
           (". Reinstall the publisher, main has a newer one." if stale else ""), state["run"])
    print(f"Published {state['id']}" + (" with an outdated publisher" if stale else ""))


def boot_id():
    return Path("/proc/sys/kernel/random/boot_id").read_text().strip()


def tick():
    path = STATE / "state.json"
    state = json.loads(path.read_text()) if path.exists() else {}
    root = STATE / "checkout"
    phase = state.get("phase")
    if phase == "pending":
        finish(state)
        return
    if phase == "confirming":
        confirm(state)
        return
    sha = head()
    if state.get("revision") == sha:
        if phase in {"ready", "creating", "dispatching"}:
            publish(state, root)
            return
        if phase == "published" and root.exists():
            shutil.rmtree(root)
        if phase in {"published", "failed"} or phase == "blocked" and time.time() < state["retry"]:
            return
    elif phase in {"rechecking", "building", "ready", "creating", "dispatching"}:
        supersede(state, sha)
        state = {}
    runs = api(f"actions/workflows/deploy.yml/runs?branch=main&event=push&head_sha={sha}&per_page=1")
    if not runs["workflow_runs"]:
        return
    row = runs["workflow_runs"][0]
    if row["status"] != "completed" or row["head_sha"] != sha:
        return
    number = row["id"] * 1000 + row["run_attempt"]
    if row["conclusion"] != "success":
        recheck(state, sha, row, number)
        return
    if number <= floor():
        save(dict(phase="published", revision=sha, id=number))
        return
    tries = state.get("tries", 0) + 1 if state.get("id") == number else 1
    boot = boot_id()
    # Only an unfinished build on a previous boot gets its attempt back.
    # A timeout or a compiler error recorded before shutdown still counts.
    if (state.get("phase") == "building" and state.get("id") == number and
            state.get("buildingOn") and state["buildingOn"] != boot):
        tries -= 1
        print(f"Host restarted during build {number}. Repeating attempt {tries}.")
    compile_release(dict(phase="building", revision=sha, id=number, tries=tries), root, boot)


def recheck(state, sha, row, number):
    """A run that never passed reserves nothing. Someone can still rerun it by hand."""
    if state.get("id") == number:
        return
    if row["run_attempt"] < TRIES:
        save(dict(phase="rechecking", revision=sha, id=number))
        if rerun(row["id"], "rerun"):  # A whole new attempt keeps the build number consistent.
            report(sha, "pending", "Release checks failed once. Trying again.", row["id"])
            return
    save(dict(phase="unprepared", revision=sha, id=number))
    report(sha, "failure", "Release checks failed. Open the run for the failed step.", row["id"])


def compile_release(state, root, boot):
    sha, number, tries = state["revision"], state["id"], state["tries"]
    broken = "Build failed on the release host. See its publisher journal."
    if tries > TRIES:  # The host stopped during the last attempt.
        save(dict(state, phase="failed"))
        report(sha, "failure", broken)
        return
    save(dict(state, buildingOn=boot))
    report(sha, "pending", "Building on the release host once it has room")
    try:
        plan = build(sha, number // 1000, root)
        if (plan["revision"] != sha or plan["id"] != number or
                not all(re.fullmatch("[0-9a-f]{64}", plan[key]) for key in ("handoff", "package"))):
            raise ValueError("Mismatched native receipt")
    except (KeyError, OSError, ValueError, subprocess.SubprocessError) as error:
        code = getattr(error, "returncode", None)
        if code == 75:  # Temporary failure waiting for host capacity.
            save(dict(state, tries=tries - 1))
            raise
        if code == SIGN_IN:
            save(dict(state, phase="blocked", tries=tries - 1, retry=time.time() + RETRY))
            report(sha, "failure", "Unity sign-in needed. Run labyrinth-sign-in on the release host.")
            raise
        save(state)
        main = head()
        if main != sha:
            supersede(state, main)
            return
        if tries < TRIES:
            report(sha, "pending", "Build failed once on the release host. Trying again.")
        else:
            save(dict(state, phase="failed"))
            report(sha, "failure", broken)
        raise
    state = dict(plan, phase="ready")
    save(state)
    publish(state, root)


def sign_in():
    """Renew the Unity session in a browser, then build at once while Unity still accepts downloads."""
    unity = Path.home() / ".local/bin/unity"
    subprocess.run([unity, "auth", "logout"], check=False)
    subprocess.run([unity, "auth", "login"], check=True)
    path = STATE / "state.json"
    with (STATE / "lock").open("a") as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            print("Signed in. A release is already running.")
            return
        state = json.loads(path.read_text()) if path.exists() else {}
        if state.get("phase") != "blocked":
            print("Signed in. No release was waiting.")
            return
        save(dict(state, retry=0))
    run("systemctl", "--user", "start", "--no-block", "labyrinth-publisher.service")
    print("Signed in. The waiting release is starting now.")


if __name__ == "__main__":
    os.umask(0o077)
    if sys.argv[1:] == ["verify-live"]:
        verify_live(os.environ["PACKAGE"])
        raise SystemExit
    STATE.mkdir(parents=True, exist_ok=True)
    if sys.argv[1:] == ["sign-in"]:
        sign_in()
        raise SystemExit
    with (STATE / "lock").open("a") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        tick()
