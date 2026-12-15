"""Reconcile durable Labyrinth resources and GitHub deployment permissions.

No local state file. Vault KV v2 owns the production identity. The Worker,
room, container, hostname, SQL schema and static files ship from main.
"""
import argparse
import json
import os
from pathlib import Path
import re
import secrets
import subprocess
import sys
from urllib.error import HTTPError, URLError
from urllib.request import HTTPRedirectHandler, Request, build_opener

import github_env

ROOT = Path(__file__).resolve().parents[1]
CONFIG = json.loads((ROOT / "platform/cloudflare/wrangler.example.json").read_text())
DB = CONFIG["d1_databases"][0]["database_name"]
VAULT = "https://vault.chrisvouga.dev"
OPERATOR = "secret/personal/prd"
PROJECT = "secret/projects/labyrinth"


def vault(action, path, create=None):
    # The Vault CLI uses the operator's own session. No account login in CI.
    args = ["vault", "kv", action, "-format=json"]
    if create is not None:
        args += ["-cas=0", path, "-"]
    else:
        args += [path]
    result = subprocess.run(args, env={**os.environ, "VAULT_ADDR": VAULT},
                            input=json.dumps(create).encode() if create else b"",
                            capture_output=True, timeout=30)
    if result.returncode:
        if action == "get" and path == PROJECT and b"No value found at " in result.stderr:
            return None
        raise RuntimeError(f"Vault {action} failed at {path}. Check your session and KV v2 access.")
    if action == "get":
        return json.loads(result.stdout)["data"]["data"]


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, *_):
        return None


def cloud(operator, path, body=None):
    account = operator["CLOUDFLARE_ACCOUNT_ID"]
    if not re.fullmatch("[a-f0-9]{32}", account):
        raise RuntimeError("Invalid Cloudflare account ID")
    req = Request(f"https://api.cloudflare.com/client/v4/accounts/{account}/{path}",
                  data=json.dumps(body).encode() if body else None,
                  headers={"Authorization": "Bearer " + operator["CLOUDFLARE_API_TOKEN"],
                           "Content-Type": "application/json"})
    try:
        with build_opener(NoRedirect).open(req, timeout=15) as response:
            result = json.load(response)
    except HTTPError as error:
        raise RuntimeError(f"Cloudflare {req.get_method()} failed (HTTP {error.code}). Check account access.") from None
    except (URLError, TimeoutError):
        raise RuntimeError("Cloudflare unavailable. Rerun plan before applying.") from None
    if result.get("success") is not True:
        raise RuntimeError("Cloudflare did not confirm the request")
    return result["result"]


def check_database(operator, project):
    identity = project.get("LABYRINTH_D1_ID", "")
    if not re.fullmatch(r"[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}", identity):
        raise RuntimeError("Missing or invalid Vault D1 identity. Restore the original record.")
    if not re.fullmatch("[a-z0-9_-]{1,32}", project.get("LABYRINTH_ROOM", "")):
        raise RuntimeError("Missing or invalid room. Restore the original Vault record.")
    existing = cloud(operator, "d1/database/" + identity)
    if existing.get("uuid") != identity or existing.get("name") != DB:
        raise RuntimeError("D1 and Vault disagree. Refusing to replace a saved expedition.")


def resources(operator, apply):
    project = vault("get", PROJECT)
    if project is not None:
        check_database(operator, project)
        print(f"Verified Vault room and D1 {DB}")
        return project, False

    # Never infer a new room when production assets already exist. A lost
    # Vault entry is a recovery event, not permission to reset the save.
    existing = cloud(operator, "d1/database?name=" + DB)
    hosts = cloud(operator, "workers/domains?service=" + CONFIG["name"])
    if existing != [] or hosts != []:
        raise RuntimeError("Existing Cloudflare resources without a Vault identity. Restore the Vault record.")
    print(f"Create D1 {DB} and initialize {PROJECT}")
    if not apply:
        return {}, True
    database = cloud(operator, "d1/database", {"name": DB})
    project = {"LABYRINTH_D1_ID": database["uuid"], "LABYRINTH_ROOM": secrets.token_hex(16)}
    check_database(operator, project)
    vault("put", PROJECT, create=project)
    if vault("get", PROJECT) != project:
        raise RuntimeError("Cannot confirm the new Vault record. No GitHub changes made.")
    return project, True


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=["plan", "apply"], nargs="?", default="plan")
    parser.add_argument("--sync", action="store_true", help="also refresh existing production secrets from Vault")
    parser.add_argument("--recovery-stdin", action="store_true", help="seed the isolated recovery secret via stdin")
    args = parser.parse_args()
    apply = args.mode == "apply"
    operator = vault("get", OPERATOR)
    values = {key: operator[key] for key in ("CLOUDFLARE_ACCOUNT_ID", "CLOUDFLARE_API_TOKEN")}
    if args.recovery_stdin:
        if sys.stdin.isatty():
            parser.error("Supply recovery input through a private pipe")
        values["VAULT_PASSWORD"] = sys.stdin.read().rstrip("\n")
        if not values["VAULT_PASSWORD"]:
            parser.error("Empty recovery input")
    project, created = resources(values, apply)
    keys = ("LABYRINTH_D1_ID", "LABYRINTH_ROOM", *github_env.APPLE)
    values.update({k: project[k] for k in keys if k in project})
    changed = github_env.reconcile(values, apply=apply, sync=args.sync)
    if created or changed:
        print("Bootstrap applied" if apply else "Changes pending. Run python3 tools/infra.py apply.")
    else:
        print("No bootstrap changes. GitHub exposes secret names only. Use --sync for rotation.")


if __name__ == "__main__":
    try:
        main()
    except (RuntimeError, KeyError, OSError, ValueError, subprocess.TimeoutExpired) as e:
        raise SystemExit(str(e) if isinstance(e, RuntimeError) else "Infrastructure lookup failed. Check Vault, gh and Cloudflare access.") from None
