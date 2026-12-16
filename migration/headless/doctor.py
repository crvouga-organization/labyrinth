"""Report prerequisites without installing software, accepting terms or leasing a seat."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import platform
import re
import shutil
import ssl
import subprocess
import sys
import tempfile
from urllib.parse import urlsplit
from urllib.request import HTTPRedirectHandler, ProxyHandler, build_opener

import image
import packages
import policy
from policy import Blocked


ROOT = Path(__file__).resolve().parents[2]
PROJECT = ROOT / "Unity"
CONFIG = Path("/etc/unity/services-config.json")
TERMS = Path("/etc/unity/terms") / policy.VERSION
sys.path.insert(0, str(ROOT / "migration"))
from project import check_packages


def project_lock(project):
    version = (project / "ProjectSettings/ProjectVersion.txt").read_text().splitlines()
    if version != [f"m_EditorVersion: {policy.VERSION}",
                   f"m_EditorVersionWithRevision: {policy.VERSION} ({policy.REVISION})"]:
        raise Blocked("Unity ProjectVersion differs from the Headless Editor pin")
    manifest = json.loads((project / "Packages/manifest.json").read_text())
    if (not manifest["dependencies"] or manifest.get("scopedRegistries")
            or manifest.get("registry", "https://packages.unity.com") != "https://packages.unity.com"
            or manifest.get("enableLockFile", True) is not True):
        raise Blocked("Expected locked packages from the Unity registry")
    check_packages()
    lock = json.loads((project / "Packages/packages-lock.json").read_text())["dependencies"]
    packages.check_pins(lock)
    return lock


def probe(command, timeout=10, env=None):
    return subprocess.run(command, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                          stdin=subprocess.DEVNULL, check=True, text=True, timeout=timeout, env=env).stdout.strip()


def limits():
    cores = len(os.sched_getaffinity(0)) if hasattr(os, "sched_getaffinity") else os.cpu_count() or 0
    memory = 0
    if Path("/proc/meminfo").is_file():
        memory = int(Path("/proc/meminfo").read_text().split()[1]) * 1024
    # A runner may itself be constrained, even when the parent host is large.
    root = Path("/sys/fs/cgroup")
    if Path("/proc/self/cgroup").is_file():
        for line in Path("/proc/self/cgroup").read_text().splitlines():
            if not line.startswith("0::/") or ".." in line:
                continue
            group = root / line[4:]
            while group.is_relative_to(root):
                for name in ("memory.max", "cpu.max"):
                    file = group / name
                    if file.is_file():
                        parts = file.read_text().split()
                        if parts[0] != "max":
                            if name == "cpu.max":
                                cores = min(cores, int(parts[0]) // int(parts[1]))
                            else:
                                memory = min(memory, int(parts[0]))
                group = group.parent
    return cores, memory


def host_checks(target):
    os_id = platform.freedesktop_os_release().get("ID") if Path("/etc/os-release").exists() else None
    cores, memory = limits()
    free = shutil.disk_usage(ROOT).free
    minimum = sum(a.size + a.unpacked for a in (policy.HEADLESS, policy.module(target)))
    try:
        engine = probe(["docker", "version", "--format", "{{.Server.Version}}"])
    except (OSError, subprocess.SubprocessError):
        engine = ""
    major = re.match(r"^(\d+)\.", engine)
    return [
        (platform.system() == "Linux" and os_id == "ubuntu" and platform.machine() == "x86_64",
         "Ubuntu x86-64"),
        (cores >= 8, f"effective CPUs {cores} (8 required)"),
        (memory >= 16_000_000_000, f"effective RAM {memory / 1e9:.1f} GB (16 GB required)"),
        (free >= minimum, f"workspace disk free {free / 1e9:.1f} GB (installers and extraction alone {minimum/1e9:.1f} GB)"),
        (bool(major and int(major[1]) >= 23), f"Docker Engine major {major[1] if major else 'unknown'} (23+ required)"),
        (shutil.which("notation") is not None, "Notation available for the Unity base image signature"),
    ]


def actions():
    return (os.getenv("GITHUB_ACTIONS") == "true"
            and os.getenv("GITHUB_REPOSITORY") == "crvouga-organization/labyrinth"
            and os.getenv("RUNNER_OS") == "Linux" and os.getenv("RUNNER_ARCH") == "X64")


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, *args, **kwargs):
        raise Blocked("Floating server redirected its health check")


def license_health(path):
    # Only the documented public health endpoint. No administrator calls or
    # lease requests. Neither the configuration nor the response enters a log.
    try:
        config = json.loads(path.read_text())
        url = urlsplit(config["licensingServiceBaseUrl"])
        if (url.scheme not in ("http", "https") or not url.hostname or url.username is not None
                or url.query or url.fragment or not isinstance(config.get("toolset"), str)
                or not config["toolset"].strip()):
            raise Blocked("Invalid floating license configuration")
        opener = build_opener(ProxyHandler({}), NoRedirect)
        with opener.open(url.geturl().rstrip("/") + "/v1/status", timeout=8) as response:
            if response.status != 200 or json.loads(response.read(65536))["serverStatus"] != "Healthy":
                raise Blocked("Floating license server is unhealthy")
    except (OSError, TypeError, KeyError, ValueError, AttributeError) as exc:
        raise Blocked("Floating license health could not be confirmed") from exc


def verify_base():
    # Keep the runner's ambient credentials and trust policy out of this check.
    # In particular, an unrelated wildcard 'skip' policy must never pass.
    fingerprint = "552f7bdcf1a7af9e6ce672017f4f12abf77240c78e761ac203d1d9d20ac89988"
    root = Path("/usr/share/ca-certificates/mozilla/DigiCert_Trusted_Root_G4.crt")
    cert = (ssl.PEM_cert_to_DER_cert(root.read_text()) if root.is_file() else
            next((c for c in ssl.create_default_context().get_ca_certs(binary_form=True)
                  if hashlib.sha256(c).hexdigest() == fingerprint), None))
    if not cert or hashlib.sha256(cert).hexdigest() != fingerprint:
        raise Blocked("DigiCert Trusted Root G4 missing from system trust store")
    try:
        with tempfile.TemporaryDirectory() as tmp:
            config = Path(tmp) / "notation"
            store = config / "truststore/x509/ca/unity"
            store.mkdir(parents=True)
            (store / "DigiCert_Trusted_Root_G4.crt").write_text(ssl.DER_cert_to_PEM_cert(cert))
            (config / "trustpolicy.json").write_text(json.dumps({
                "version": "1.0", "trustPolicies": [{
                    "name": "unity", "registryScopes": ["docker.io/unity/editor-base"],
                    "signatureVerification": {"level": "strict"},
                    "trustStores": ["ca:unity"], "trustedIdentities": ["*"],
                }]}))
            env = dict(HOME=tmp, XDG_CONFIG_HOME=tmp, DOCKER_CONFIG=tmp + "/docker", PATH=os.environ["PATH"])
            probe(["notation", "verify", policy.BASE], 60, env)
            report = json.loads(probe(["notation", "inspect", "--output", "json", policy.BASE], 60, env))
    except (OSError, subprocess.SubprocessError, ValueError) as exc:
        raise Blocked("Unity base signature verification failed") from exc
    policy.check_signatures(report)


def preflight(target, release=False, *, ci=False, offline=False, metadata=False, signature=False, audit_packages=False):
    selected = policy.module(target, release)
    policy.negative_control(target)
    policy.check_surface(image.recipe(target).splitlines())
    lock = project_lock(PROJECT)
    print(f"PASS    Unity {policy.VERSION} ({policy.REVISION}), {selected.name}, offline package pins and GUI rejection")
    print("LIMIT   Mac CoreCLR supports validation only. Native Burst and M5 performance remain unverified.")
    if audit_packages:
        packages.compare_public_metadata(lock)
        return
    if metadata:
        image.release(target)
        print("PASS    Unity release metadata matches the pinned download identities")
    if signature:
        verify_base()
        print(f"PASS    Unity Technologies SF signature for {policy.BASE}")
    if offline or metadata or signature:
        return
    print("Local build host")
    checks = host_checks(target)
    for passed, description in checks:
        print("PASS   " if passed else "BLOCKED", description)
    print("GitHub Actions runner")
    checks = [
        (actions(), "Labyrinth Linux x64 GitHub Actions environment"),
        (CONFIG.is_file(), "floating license configuration present"),
        (TERMS.is_dir() and any(TERMS.iterdir()), "existing operator-provided Unity terms data present"),
    ] + checks
    for passed, description in checks[:3]:
        print("PASS   " if passed else "BLOCKED", description)
    if not ci:
        print("PENDING Health and signature verification run only with --ci on the authorized runner.")
    if not all(passed for passed, _ in checks):
        raise Blocked("Headless build prerequisites unavailable")
    if ci:
        license_health(CONFIG)
        verify_base()
        image.release(target)
        print("PASS    Floating service health, official base signature and release metadata")
        print("PENDING A real lease and its return must be verified during the build.")


def report(fn):
    try:
        fn()
    except Blocked as exc:
        print("BLOCKED", exc, file=sys.stderr)
        return 1
    except (OSError, ValueError, AttributeError, KeyError, TypeError, subprocess.SubprocessError):
        print("BLOCKED Required input or tool unavailable or malformed", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--policy", action="store_true", help="check locks and negative controls offline")
    mode.add_argument("--metadata", action="store_true", help="compare Unity release metadata only")
    mode.add_argument("--packages", action="store_true", help="compare public package docs and registry metadata")
    mode.add_argument("--signature", action="store_true", help="verify the base signature without pulling image layers")
    mode.add_argument("--ci", action="store_true", help="require a configured runner and verify licensing service health")
    parser.add_argument("--target", choices=policy.TARGETS, default="server")
    parser.add_argument("--release", action="store_true")
    args = parser.parse_args()
    sys.exit(report(lambda: preflight(args.target, args.release, ci=args.ci, offline=args.policy,
                                      metadata=args.metadata, signature=args.signature, audit_packages=args.packages)))
