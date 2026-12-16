"""Build a private, matching Server and Web pair with an installed Linux Headless Editor."""

from dataclasses import replace
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from player import build
from player.build import Checkout, NATIVE_EDITOR, WEB_MODULE, local, read_json, require
from player.package import file_digest, package_digest


def host():
    require(not {"CI", "GITHUB_ACTIONS", "GITHUB_WORKFLOW_REF", "GITHUB_SHA", "BUILD",
                 "LABYRINTH_PREVIOUS_RELEASE_ID"}.intersection(os.environ), "Local validation only")
    require(build.desktop() == "linux" and os.geteuid() != 0, "Use an unprivileged Linux x64 user")


def environment():
    # The signed-in standalone CLI owns its session. No display, activation
    # flags, build overrides or release environment enter the process.
    keys = ("HOME", "PATH", "USER", "LOGNAME", "LANG", "LC_ALL", "XDG_RUNTIME_DIR",
            "XDG_DATA_HOME", "XDG_CONFIG_HOME", "XDG_CACHE_HOME", "DBUS_SESSION_BUS_ADDRESS")
    return {key: os.environ[key] for key in keys if key in os.environ}


def export(source, destination):
    require(not source.dirty and not os.path.lexists(destination), "Expected a clean source and fresh destination")
    env = dict(PATH=os.environ["PATH"], GIT_CONFIG_NOSYSTEM="1", GIT_CONFIG_GLOBAL=os.devnull,
               GIT_TERMINAL_PROMPT="0", GIT_NO_LAZY_FETCH="1")
    git = ["git", "-c", "core.hooksPath=/dev/null", "-c", "protocol.allow=never", "-c", "protocol.file.allow=always"]
    for args in (["clone", "--local", "--no-tags", "--quiet", "--no-checkout", source.root, destination],
                 ["-C", destination, "remote", "remove", "origin"],
                 ["-C", destination, "checkout", "--quiet", "--detach", source.revision]):
        subprocess.run(git + args, env=env, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                       stderr=subprocess.DEVNULL, check=True)
    frozen = Checkout.inspect(destination)
    require(frozen == replace(source, root=destination), "Private source differs from the checkout")
    return frozen


def installation(runner, home):
    policy = runner.policy
    require((policy.VERSION, policy.REVISION) == (NATIVE_EDITOR["version"], NATIVE_EDITOR["revision"]),
            "Unexpected Editor version")
    record = read_json(home / f".local/share/labyrinth/unity-personal/headless-{policy.VERSION}.json")
    cli = local(home / ".local/bin/unity")
    editor = local(home / "Unity/Hub/Editor" / policy.VERSION / "Editor/Unity")
    require(record["installation"] == policy.install_command("server") and
            record["editor_sha256"] == runner.image.digest(editor) == NATIVE_EDITOR["editorSha256"] and
            record["standalone_cli"]["sha256"] == runner.image.digest(cli) == NATIVE_EDITOR["cliSha256"],
            "Unverified local Headless Editor or standalone CLI")
    for archive in (policy.HEADLESS, policy.module("server")):
        require(record["archives"][archive.name] == dict(url=policy.DOWNLOAD + archive.path, size=archive.size,
                sha256=NATIVE_EDITOR["archives"][archive.name]), "Unverified installer receipt")
    module = editor.parent / "Data/PlaybackEngines/WebGLSupport"
    for name, digest in WEB_MODULE.items():
        require(file_digest(local(module / name)) == digest, "Unverified WebGL module")
    return cli, editor


def invoke(command, cwd, env, log):
    host()
    with log.open("xb") as output:
        subprocess.run(command, cwd=cwd, env=env, stdin=subprocess.DEVNULL, stdout=output,
                       stderr=subprocess.STDOUT, check=True)


def bake(source, work, runner):
    directory = work / "content"
    env = dict(environment(), DOTNET_CLI_HOME=str(work / "dotnet"), DOTNET_CLI_TELEMETRY_OPTOUT="1",
               DOTNET_NOLOGO="1", DOTNET_PROCESSOR_COUNT="2", DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER="1")
    invoke([sys.executable, "-BEs", source.root / "tools/headless/streaming.py", directory],
           source.root, env, work / "content.log")
    record = read_json(directory / "receipt.json")
    inputs = record["contentInputs"]
    require(record["format"] == 1 and record["revision"] == source.revision and
            record["content"] == build.content_digest(inputs, source.trees), "Different content bake")
    assets = directory / "StreamingAssets"
    pages = build.catalogue_files(assets / "Labyrinth", inputs["islands.index"])
    require({path.name: value for path, value in pages.items()} == record["Labyrinth"] and
            runner.identity.catalogue_files(assets / "Labyrinth") == record["Labyrinth"] and
            runner.identity.ingredient_files(assets / "Ingredients") == record["Ingredients"] and
            record["Ingredients"]["ingredients.index"] == inputs["reusable"], "Incomplete shared content")
    return record


def arguments(job, stage, cli, editor):
    target = {"server": ["Linux64", "-standaloneBuildSubtarget", "Server"], "web": ["WebGL"]}[job]
    # 'unity run' supplies batch mode, the project path and the quit request.
    return [cli, "run", stage / "Project", "--editor-path", editor, "--no-tail",
            "--log-file", stage / "editor.log", "--no-accelerator", "--no-log-proxy", "--json", "--",
            "-nographics", "-job-worker-count", "2", "-buildTarget", *target,
            "-executeMethod", "Labyrinth.Editor.Build." + job.title(), "-labNative"]


def compile_target(source, job, work, record, runner):
    require(Checkout.inspect(source.root) == source, "Build source changed")
    stage = work / job
    stage.mkdir()
    project, evidence = stage / "Project", stage / "run"
    runner.stage_project(project)
    evidence.mkdir()
    stream = project / "Assets/StreamingAssets"
    shutil.copytree(work / "content/StreamingAssets", stream, symlinks=True)
    recipe = record["contentInputs"]
    art, islands = recipe["reusable"], recipe["islands.index"]
    expected = runner.identity.inputs(source.revision, record["content"], False)
    inputs = dict(expected, ingredients=art, islands=islands)
    (stage / "build-input.json").write_text(json.dumps(inputs) + "\n")
    (stage / "content.json").write_text(json.dumps(recipe, sort_keys=True) + "\n")
    (evidence / "editor.json").write_text(json.dumps(NATIVE_EDITOR, sort_keys=True) + "\n")
    pins = installation(runner, Path.home())
    invoke(arguments(job, stage, *pins), stage, dict(environment(), EMCC_CORES="3", BEE_MAX_JOBS="3"),
           stage / "cli.log")
    require(installation(runner, Path.home()) == pins and Checkout.inspect(source.root) == source and
            read_json(stage / "build-input.json") == inputs and read_json(stage / "content.json") == recipe and
            read_json(evidence / "editor.json") == NATIVE_EDITOR and
            runner.identity.catalogue_files(stream / "Labyrinth") == record["Labyrinth"] and
            runner.identity.ingredient_files(stream / "Ingredients") == record["Ingredients"],
            "Editor or source changed while building")
    runner.check_import(project)
    identity = runner.identity.verify(project, evidence, expected, art, islands)
    receipt = dict(job=job, revision=source.revision, release=False, packagesSha256=source.packages,
                   contentInputs=recipe, identity=identity, nativeEditor=NATIVE_EDITOR,
                   build=runner.verify_report(evidence / "build.json", job, False),
                   executableSha256=runner.verify_build(project / "Builds", job))
    if job == "web":
        receipt["webModule"] = WEB_MODULE
    build.check_report(source, job, receipt, local_server=True, local_web=True)
    runner.check_catalogue(project / "Builds", job, record["Labyrinth"], record["Ingredients"])
    runner.install_build(stage, job, receipt)
    # Each target starts cold. Discard only this disposable project's import cache.
    shutil.rmtree(project / "Library")
    return receipt


def verify_pair(source, server, web):
    import server_image
    import web_player
    require(server["identity"] == web["identity"] and server["contentInputs"] == web["contentInputs"],
            "Server and Web identities differ")
    for job, receipt in (("server", server), ("web", web)):
        require(read_json(build.receipt_path(source.root, job)) == receipt, "Changed build receipt")
    server_image.check_receipt(server, source, loopback=True)
    build.burst_libraries(source.root / "Builds/Server", server)
    server_image.check_package(source.root / "Builds/Server", server)
    web_player.check_receipt(source, web, validation=True)
    product = source.root / "Builds/Web"
    files = web_player.streaming(product, web["contentInputs"])
    require(package_digest(product, expected_files=files) == web["packageSha256"] and
            not web["burstLibraries"] and Checkout.inspect(source.root) == source, "Changed Web package")
    return dict(source=str(source.root), identity=web["identity"], serverSha256=server["packageSha256"],
                webSha256=web["packageSha256"])


def pair():
    host()
    initial = Checkout.inspect(ROOT)
    require(not initial.dirty and Path.cwd() == ROOT, "Run from a clean project root")
    base = local(ROOT / ".local/pairs")
    base.mkdir(mode=0o700, parents=True, exist_ok=True)
    directory = Path(tempfile.mkdtemp(dir=base, prefix=initial.revision[:12] + "-"))
    print(f"Preparing private build in {directory.relative_to(ROOT)}", file=sys.stderr, flush=True)
    source = export(initial, directory / "Source")
    # The shared runner binds paths at import time. Bind it only to the fresh
    # local copy, so the caller's Library, Builds and validation receipts stay intact.
    sys.path[:0] = [str(source.root / "tools/headless"), str(source.root / "platform/cloudflare")]
    import run
    require(run.doctor.PROJECT == source.root and run.doctor.ROOT == source.root, "Unexpected runner root")
    run.doctor.project_lock(source.root)
    installation(run, Path.home())
    work = source.root / ".local/headless"
    work.mkdir(mode=0o700, parents=True)
    print("Baking shared content", file=sys.stderr, flush=True)
    record = bake(source, work, run)
    print("Building the Linux server", file=sys.stderr, flush=True)
    server = compile_target(source, "server", work, record, run)
    print("Building the Web player", file=sys.stderr, flush=True)
    web = compile_target(source, "web", work, record, run)
    result = verify_pair(source, server, web)
    pending = directory / "verified.tmp"
    pending.write_text(json.dumps(result, sort_keys=True) + "\n")
    pending.rename(directory / "verified.json")
    return result


if __name__ == "__main__":
    os.umask(0o077)
    if sys.argv[1:]:
        raise SystemExit("Usage: python3 -IB tools/headless/native.py")
    try:
        print(json.dumps(pair(), sort_keys=True))
    except (ValueError, OSError, KeyError, TypeError, subprocess.SubprocessError):
        raise SystemExit("Local pair stopped. Check the trusted Linux installation, clean revision and private build files.") from None
