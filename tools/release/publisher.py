"""GitHub intake and live-site checks for the browser release workflow."""
import json
import os
import re
import subprocess
import sys
import time

REPO = "crvouga-organization/labyrinth"
SIGN_IN = 77  # browser_release.py: the runner's Unity sign-in was refused.
SITE = "https://labyrinth.chrisvouga.dev/play/"
CONFIRM = 900


def run(*args, data=None, cwd=None, timeout=300):
    return subprocess.run(args, cwd=cwd, input=data, stdout=subprocess.PIPE, text=True,
                          timeout=timeout, check=True).stdout.strip()


def api(path, data=None):
    args = [] if data is None else ["--method", "POST", "--input", "-"]
    return json.loads(run("gh", "api", f"repos/{REPO}/{path}", *args,
                          data=None if data is None else json.dumps(data)))


def check_main(sha):
    """A push finishes its own release after later merges. The release floor keeps the order."""
    if not re.fullmatch("[a-f0-9]{40}", sha) or api("branches/main")["protected"] is not True:
        raise ValueError("Expected protected main")
    history = api(f"compare/{sha}...main")
    if history["status"] not in ("ahead", "identical") or history["merge_base_commit"]["sha"] != sha:
        raise ValueError("The release is no longer on main")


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


if __name__ == "__main__":
    if sys.argv[1:] == ["check-main"]:
        check_main(os.environ["GITHUB_SHA"])
    elif sys.argv[1:] == ["verify-live"]:
        verify_live(os.environ["PACKAGE"])
    else:
        raise SystemExit("usage: publisher.py check-main | verify-live")
