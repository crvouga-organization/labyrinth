"""BuildKit recipe and in-image entry point. Nothing runs on import."""

import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tarfile
import tempfile
from urllib.request import urlopen

import policy
from policy import Blocked


RECEIPT = Path("/opt/lab/editor.json")


def recipe(target):
    policy.negative_control(target)
    # Keep the install command closed over one module. A Docker ARG could be
    # overridden by callers. The Web image adds only its pinned file digests.
    files = "image.py policy.py" + (" web-module.json" if target == "web" else "")
    return f"""FROM {policy.BASE}
ENV UNITY_NON_INTERACTIVE=1 PYTHONDONTWRITEBYTECODE=1
COPY {files} /opt/lab/
RUN ["python3", "/opt/lab/image.py", "install", "{target}"]
USER ubuntu
WORKDIR /workspace
ENTRYPOINT ["python3", "/opt/lab/image.py", "start", "{target}"]
"""


def release(target):
    policy.negative_control(target)
    with urlopen(policy.RELEASE, timeout=20) as response:
        if response.url != policy.RELEASE:
            raise Blocked("Unexpected release API redirect")
        policy.check_release(json.load(response), target)


def check_image():
    # The signed base carries OS prerequisites and the standalone CLI. Reject
    # desktop tools and other Editor executables before and after installation.
    for base in ("/usr", "/opt", "/home", "/root"):
        for directory, _, files in os.walk(base):
            for name in files:
                path = Path(directory, name)
                if os.access(path, os.X_OK):
                    policy.check_surface([str(path)])
                    if name == "Unity" and path != policy.EDITOR:
                        raise Blocked("Unexpected Unity executable in the image")


def digest(path):
    if not path.is_file() or path.is_symlink() or not os.access(path, os.X_OK):
        raise Blocked("Missing Headless Editor executable")
    sha = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            sha.update(block)
    return sha.hexdigest()


def check_binary(cache, size, binary):
    """Match what the CLI installed to the verified dedicated archive before launch."""
    archive = policy.one(p for p in cache.rglob("*") if p.is_file() and p.stat().st_size == size)
    installed = digest(binary)
    with tarfile.open(archive, "r|xz") as tar:
        for member in tar:
            if member.isfile() and Path(member.name).parts[-2:] == ("Editor", "Unity"):
                with tar.extractfile(member) as source:
                    if policy.checksum(source)[1] == installed:
                        return installed
                break
    raise Blocked("Installed Editor does not match the dedicated archive")


def install(target):
    if Path(__file__).resolve() != Path("/opt/lab/image.py"):
        raise Blocked("Only the pinned image recipe may install the Editor")
    check_image()
    release(target)
    command = policy.install_command(target)
    expected = (policy.HEADLESS, policy.module(target))
    policy.check_installer(command, [policy.DOWNLOAD + a.path for a in expected], target)
    with tempfile.TemporaryDirectory() as cache:
        env = dict(os.environ, UNITY_DOWNLOAD_CACHE=cache)
        for argv in (["unity", "install-path", "-s", "/opt/unity/editors"], command):
            subprocess.run(argv, check=True, env=env, stdin=subprocess.DEVNULL)
        archives = policy.check_cache(Path(cache), expected)
        installed = check_binary(Path(cache), policy.HEADLESS.size, policy.EDITOR)
    subprocess.run(["unity", "cache", "clean", "-y"], check=True)
    subprocess.run(["chown", "-R", "root:root", "/opt/unity/editors"], check=True)
    subprocess.run(["chmod", "-R", "a+rX,go-w", "/opt/unity/editors"], check=True)
    check_image()
    receipt = {
        "base": policy.BASE, "version": policy.VERSION, "revision": policy.REVISION,
        "target": target, "install": command, "archives": archives,
        "editor_sha256": installed,
    }
    policy.check_receipt(receipt, target)
    RECEIPT.write_bytes(policy.receipt_bytes(receipt))


def check_receipt(record, target):
    policy.check_receipt(record, target)
    if record["editor_sha256"] != digest(policy.EDITOR):
        raise Blocked("Installed Editor has changed")
    if target == "web":
        # The same three pins guard the local and protected WebGL module.
        root = policy.EDITOR.parent / "Data/PlaybackEngines/WebGLSupport"
        pins = json.loads(RECEIPT.with_name("web-module.json").read_bytes())
        if not isinstance(pins, dict) or len(pins) != 3:
            raise Blocked("Missing WebGL module pins")
        for name, expected in pins.items():
            path = root / name
            if not path.is_relative_to(root) or path.resolve() != path or not path.is_file():
                raise Blocked("Invalid WebGL module input")
            with path.open("rb") as stream:
                if policy.checksum(stream)[1] != expected:
                    raise Blocked("Installed WebGL module has changed")


def start(target, args):
    check_receipt(json.loads(RECEIPT.read_text()), target)
    command = [str(policy.EDITOR), *args]
    policy.check_editor_process(command)
    # Copy the operator's prior terms record into container-local storage. No
    # script in this project accepts terms or performs a named-user activation.
    shutil.copytree("/run/terms", os.environ["XDG_DATA_HOME"])
    shutil.copyfile(RECEIPT, "/evidence/editor.json")
    os.execv(policy.EDITOR, command)


if __name__ == "__main__":
    if sys.argv[1] == "install":
        install(sys.argv[2])
    elif sys.argv[1] == "start":
        start(sys.argv[2], sys.argv[3:])
    else:
        raise SystemExit(2)
