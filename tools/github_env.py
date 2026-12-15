"""Reconcile Labyrinth's two GitHub environments without exporting secret values.

https://docs.github.com/en/rest/deployments/environments
https://docs.github.com/en/rest/deployments/branch-policies
https://docs.github.com/en/rest/actions/secrets
"""
import json
import subprocess

REPO = "crvouga-organization/labyrinth"
APPLE = ("APPLE_CERTIFICATE_BASE64", "APPLE_CERTIFICATE_PASSWORD", "APPLE_NOTARY_KEY_BASE64",
         "APPLE_NOTARY_KEY_ID", "APPLE_NOTARY_ISSUER_ID")
ENVIRONMENTS = {
    "labyrinth-production": ("CLOUDFLARE_ACCOUNT_ID", "CLOUDFLARE_API_TOKEN",
                             "LABYRINTH_D1_ID", "LABYRINTH_ROOM"),
    "labyrinth-vault": ("VAULT_PASSWORD",),
}
POLICY = {"protected_branches": False, "custom_branch_policies": True}
MAIN = {"name": "main", "type": "branch"}


def _gh(*args, data=""):
    # Even errors and debug output can contain private response data.
    try:
        result = subprocess.run(["gh", *args], input=data.encode(), capture_output=True, timeout=30)
    except (OSError, subprocess.TimeoutExpired):
        raise RuntimeError("GitHub CLI unavailable or timed out. Check gh auth status.") from None
    if result.returncode:
        raise RuntimeError(f"GitHub {args[0]} failed. Check environment and secret permissions.")
    return result.stdout


def _api(path="", method="GET", body=None):
    args = ["api", "--hostname", "github.com", "--method", method, f"repos/{REPO}/environments{path}"]
    if body is not None:
        _gh(*args, "--input", "-", data=json.dumps(body))
        return
    return json.loads(_gh(*args))


def _list(path, key):
    result = _api(path + "?per_page=100")
    rows = result[key]
    if not isinstance(rows, list) or result["total_count"] != len(rows):
        raise RuntimeError(f"Incomplete GitHub {key} list. Refusing to change environments.")
    return rows


def _inspect():
    """Only create missing restrictions. Never replace existing reviewers or widen access."""
    try:
        existing = {row["name"].lower(): row for row in _list("", "environments")}
        state = {}
        for env in ENVIRONMENTS:
            if env not in existing:
                state[env] = (False, False, set())
                continue
            current = existing[env]
            if current["name"] != env or current["deployment_branch_policy"] != POLICY:
                raise RuntimeError(f"Conflicting deployment policy for {env}. Expected custom branches.")
            rules = _list(f"/{env}/deployment-branch-policies", "branch_policies")
            if rules and (len(rules) != 1 or any(rules[0][k] != v for k, v in MAIN.items())):
                raise RuntimeError(f"Unsafe rules for {env}. Only branch main is allowed.")
            names = {r["name"].upper() for r in _list(f"/{env}/secrets", "secrets")}
            state[env] = (True, bool(rules), names)
        return state
    except (KeyError, TypeError, AttributeError, ValueError):
        raise RuntimeError("Malformed GitHub environment metadata. No further changes.") from None


def reconcile(values: dict[str, str], *, apply: bool = False, sync: bool = False) -> bool:
    """Return whether changes were needed. GitHub exposes secret names only."""
    if any(key in values for key in APPLE) and not all(isinstance(values.get(k), str) and values[k] for k in APPLE):
        raise RuntimeError("Incomplete Apple signing credentials in the project Vault record.")
    state = _inspect()
    pending = []
    missing = []
    for env, (exists, protected, names) in state.items():
        if not exists:
            print(f"GitHub create environment {env}")
        if not protected:
            print(f"GitHub restrict {env} to branch main")
        keys = ENVIRONMENTS[env]
        if env == "labyrinth-production" and (APPLE[0] in values or names.intersection(APPLE)):
            keys += APPLE
        for name in keys:
            if name in names and not (sync and name in values):
                continue
            pending.append((env, name))
            if not values.get(name):
                missing.append(name)
            print(f"GitHub set {env}/{name}" + (" (value required)" if name in missing else ""))

    changed = bool(pending) or any(not protected for _, protected, _ in state.values())
    if not apply or not changed:
        return changed
    if missing:
        raise RuntimeError("Missing secret inputs for " + ", ".join(missing))
    for env, (exists, protected, _) in state.items():
        if not exists:
            _api(f"/{env}", "PUT", {"deployment_branch_policy": POLICY})
        if not protected:
            _api(f"/{env}/deployment-branch-policies", "POST", MAIN)

    verified = _inspect()
    if any(not protected for _, protected, _ in verified.values()):
        raise RuntimeError("Branch main protection could not be verified. No secrets sent.")
    for env, name in pending:
        if sync or name not in verified[env][2]:
            _gh("secret", "set", name, "--repo", f"github.com/{REPO}", "--env", env, data=values[name])
    return True
