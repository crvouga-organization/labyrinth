"""Run private tests or build a matching Server and Web pair with the Linux Headless Editor."""

from contextlib import contextmanager
from dataclasses import replace
import fcntl
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import signal
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
sys.path[:0] = [str(ROOT / name) for name in ("tools/headless", "platform/cloudflare", "tools")]
import retention
import run
import scratch
import turns
from player import build
from player.build import Checkout, NATIVE_EDITOR, WEB_MODULE, local, read_json, require
from player.package import file_digest, package_digest


SIGN_IN_MESSAGE = ("Unity Package Manager rejected the runner sign-in (ERR_UPM_UNAUTHORIZED). "
                   "Refresh the standalone Unity sign-in on this worker.")


class SignInRequired(ValueError):
    """The host's Unity session was refused. The same commit builds after a new sign-in."""


def host():
    require(not {"CI", "GITHUB_ACTIONS", "GITHUB_WORKFLOW_REF", "GITHUB_SHA", "BUILD",
                 "LABYRINTH_PREVIOUS_RELEASE_ID"}.intersection(os.environ), "Local validation only")
    require(build.native_host() == "linux" and os.geteuid() != 0, "Use an unprivileged Linux x64 user")


def environment():
    # The signed-in standalone CLI owns its session. No display, activation
    # flags, build overrides or release environment enter the process.
    keys = ("HOME", "PATH", "USER", "LOGNAME", "LANG", "LC_ALL", "XDG_RUNTIME_DIR",
            "XDG_DATA_HOME", "XDG_CONFIG_HOME", "XDG_CACHE_HOME", "DBUS_SESSION_BUS_ADDRESS")
    env = {key: os.environ[key] for key in keys if key in os.environ}
    # Unity's default package cache is under ~/.cache, where host cleanup may
    # empty it. Every download then needs a fresh Unity session.
    env["UPM_CACHE_ROOT"] = str(Path(env["HOME"]) / ".local/share/labyrinth/upm-cache")
    return env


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


@contextmanager
def editor_preferences(env):
    # Different projects still write the same XML file on Editor shutdown.
    # Lock a stable sibling, since the Editor can replace the prefs inode.
    data = Path(env.get("XDG_DATA_HOME") or Path(env["HOME"]) / ".local/share")
    folder = data / "unity3d"
    folder.mkdir(mode=0o700, parents=True, exist_ok=True)
    with (folder / ".labyrinth-editor.lock").open("a") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)
        prefs = folder / "prefs"
        if prefs.is_file():
            try:
                ET.parse(prefs)
            except ET.ParseError:
                raise ValueError("Malformed Unity preferences in unity3d/prefs. Restore a valid backup "
                                 "with the Editor stopped before retrying.") from None
        yield


def invoke(command, cwd, env, log):
    # The supervisor stops everything the command started before it returns.
    # Ask it to finish on an interruption. Killing it would strand the Editor.
    host()
    supervisor = [sys.executable, "-IB", Path(__file__).with_name("supervise.py"), str(os.getpid())]
    with log.open("xb") as output:
        process = subprocess.Popen(supervisor + list(command), cwd=cwd, env=env, stdin=subprocess.DEVNULL,
                                   stdout=output, stderr=subprocess.STDOUT)
        try:
            code = process.wait()
        except BaseException:
            process.terminate()
            process.wait()
            raise
    if code:
        raise subprocess.CalledProcessError(code, command)


def bake(source, work, runner):
    directory = work / "content"
    env = dict(environment(), DOTNET_CLI_HOME=str(work / "dotnet"), DOTNET_CLI_TELEMETRY_OPTOUT="1",
               DOTNET_NOLOGO="1", DOTNET_PROCESSOR_COUNT="2", DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER="1",
               MSBUILDDISABLENODEREUSE="1", UseSharedCompilation="false")
    invoke([sys.executable, "-BEs", source.root / "tools/headless/streaming.py", directory],
           source.root, env, work / "content.log")
    return check_bake(source, work, runner)


def check_bake(source, work, runner):
    directory = local(work / "content")
    record = read_json(directory / "receipt.json")
    inputs = record["contentInputs"]
    require(record["format"] == 1 and record["revision"] == source.revision and
            record["content"] == build.content_digest(inputs, source.trees), "Different content bake")
    assets = local(directory / "StreamingAssets")
    require({p.name for p in directory.iterdir()} == {"receipt.json", "StreamingAssets"} and
            {p.name for p in assets.iterdir()} == {"Labyrinth", "Ingredients"} and
            {p.name for p in local(assets / "Ingredients").iterdir()} == record["Ingredients"].keys(),
            "Unexpected shared content")
    pages = build.catalogue_files(assets / "Labyrinth", inputs["islands.index"])
    require({path.name: value for path, value in pages.items()} == record["Labyrinth"] and
            runner.identity.catalogue_files(assets / "Labyrinth") == record["Labyrinth"] and
            runner.identity.ingredient_files(assets / "Ingredients") == record["Ingredients"] and
            record["Ingredients"]["ingredients.index"] == inputs["reusable"], "Incomplete shared content")
    return record


MODES = {"edit": "EditMode", "play": "PlayMode"}


def arguments(job, stage, cli, editor, *, project=None):
    project = project or stage / "Project"
    quiet = ["-nographics", "-job-worker-count", "2"]
    if job in MODES or job == "prepare":
        quiet.insert(1, "-noaudio")
    if job in MODES:
        return [cli, "test", project, "--mode", MODES[job], "--output", stage / "results.xml",
                "--editor-path", editor, "--no-accelerator", "--no-log-proxy", "--json", "--", *quiet,
                "-logFile", stage / f"{job}.log", "-assemblyNames", run.TESTS[job][1]]
    prepare = job == "prepare"
    target = {"server": ["Linux64", "-standaloneBuildSubtarget", "Server"], "web": ["WebGL"],
              "prepare": ["Linux64", "-standaloneBuildSubtarget", "Player"]}[job]
    method = "PreparePlay" if prepare else job.title()
    # 'unity run' supplies batch mode, the project path and the quit request.
    return [cli, "run", project, "--editor-path", editor, "--no-tail",
            "--log-file", stage / ("prepare.log" if prepare else "editor.log"),
            "--no-accelerator", "--no-log-proxy", "--json", "--", *quiet, "-buildTarget", *target,
            "-executeMethod", "Labyrinth.Editor.Build." + method, "-labNative"]


def test_result(path, job):
    # Bind the same bounded NUnit input to the shared case checks and the
    # exact Assembly suite requested from the local Editor.
    raw = run.trace.read_bytes(path, run.trace.MAX_XML)
    passed = run.verify_tests(path, job)
    require(run.trace.read_bytes(path, run.trace.MAX_XML) == raw, "Test report changed")
    root = run.trace.xml_root(raw)
    assembly = run.TESTS[job][1] + ".dll"
    suites = root.findall(".//test-suite[@type='Assembly']")
    require(len(suites) == 1 and suites[0].get("name") == assembly and
            suites[0].get("passed") == str(passed) and
            suites[0].get("total", str(passed)) == str(passed) and
            len(suites[0].findall(".//test-case")) == passed, "Unexpected Unity test assembly or case count")
    return dict(mode=MODES[job], assembly=assembly, passed=passed, resultsSha256=hashlib.sha256(raw).hexdigest())


def unchanged(source):
    require(Checkout.inspect(source.root) == source, "Build source changed")


def compile_target(source, job, work, record, runner, check=unchanged, *, reservation=None):
    check(source)
    release = reservation is not None
    expected = runner.identity.inputs(source.revision, record["content"], False)
    if release:
        require(job in ("server", "web") and type(reservation.get("id")) is int and
                1000 < reservation["id"] < 2**63 and reservation["id"] % 1000 and
                reservation == dict(expected, id=reservation["id"]), "Different browser build reservation")
        runner.policy.module(job, release=True)
        expected = reservation
    stage = work / job
    stage.mkdir()
    home = scratch.Home(stage, release)
    if home.memory:
        retention.say(f"Staging the {job} project in memory")
    failed = True
    try:
        result = compile_project(source, job, stage, home, work, record, runner, check, expected, release)
        failed = False
        return result
    finally:
        home.close(failed)


def compile_project(source, job, stage, home, work, record, runner, check, expected, release):
    project, evidence = home.project, stage / "run"
    runner.stage_project(project)
    evidence.mkdir()
    stream = project / "Assets/StreamingAssets"
    # On disk these are links to this run's own bake. The Editor only reads them, and the check
    # below hashes every file again after each launch.
    shutil.copytree(work / "content/StreamingAssets", stream, symlinks=True,
                    copy_function=shutil.copy2 if home.memory else os.link)
    recipe = record["contentInputs"]
    art, islands = recipe["reusable"], recipe["islands.index"]
    inputs = dict(expected, ingredients=art, islands=islands)
    (stage / "build-input.json").write_text(json.dumps(inputs) + "\n")
    (stage / "content.json").write_text(json.dumps(recipe, sort_keys=True) + "\n")
    (evidence / "editor.json").write_text(json.dumps(NATIVE_EDITOR, sort_keys=True) + "\n")
    pins = installation(runner, Path.home())
    for step in (("prepare", "play") if job == "play" else (job,)):
        if step in MODES:
            require(not os.path.lexists(stage / "results.xml"), "Previous Unity test report")
        log = "prepare-cli.log" if step == "prepare" else "cli.log"
        # Unity's player build backend launches its own C++ workers,
        # independently of the Editor's -job-worker-count.
        env = dict(environment(), EMCC_CORES="3", DOTNET_PROCESSOR_COUNT="2",
                   BEE_BUILD_THREADS="1" if step == "server" else "2")
        args = arguments(step, stage, *pins, project=project)
        if release:
            args += ["-labRelease", "-labBrowserRelease"]
            env.update(BEE_BUILD_THREADS="6", DOTNET_PROCESSOR_COUNT="6", EMCC_CORES="5")
        try:
            with editor_preferences(env):
                invoke(args, stage, env, stage / log)
        except subprocess.CalledProcessError:
            upm = project / "Logs/upm.log"
            if upm.is_file() and "ERR_UPM_UNAUTHORIZED" in upm.read_text(errors="replace"):
                raise SignInRequired(SIGN_IN_MESSAGE) from None
            raise
        check(source)
        require(installation(runner, Path.home()) == pins and
                read_json(stage / "build-input.json") == inputs and read_json(stage / "content.json") == recipe and
                read_json(evidence / "editor.json") == NATIVE_EDITOR and
                runner.identity.catalogue_files(stream / "Labyrinth") == record["Labyrinth"] and
                runner.identity.ingredient_files(stream / "Ingredients") == record["Ingredients"],
                "Editor or source changed while building")
        runner.check_import(project)
        if job != "edit":
            identity = runner.identity.verify(project, evidence, expected, art, islands)
    if job in MODES:
        result = test_result(stage / "results.xml", job)
        result.update(job=job, source=str(source.root), validation=expected, editor=source.editor,
                      packagesSha256=source.packages)
        if job == "play":
            result["preparedIdentity"] = identity
        if not home.memory:
            shutil.rmtree(project)
        return result
    # Drops the bundled islands from the Web player before anything is copied.
    runner.check_catalogue(project / "Builds", job, record["Labyrinth"], record["Ingredients"])
    if home.memory:
        if not release:
            for debug in project.glob("Builds/*/*_BackUpThisFolder_*"):
                shutil.rmtree(debug)
        home.settle()
        project = home.project
    receipt = dict(job=job, revision=source.revision, release=release, packagesSha256=source.packages,
                   contentInputs=recipe, identity=identity,
                   build=runner.verify_report(evidence / "build.json", job, release),
                   executableSha256=runner.verify_build(project / "Builds", job))
    if job == "web":
        receipt["webModule"] = WEB_MODULE
    if release:
        # Keep timing in the private build report, outside the reproducible handoff.
        receipt["build"].pop("seconds", None)
        receipt.update(browserEditor=NATIVE_EDITOR, reservation=expected["id"] // 1000)
        build.check_builder(source, receipt)
    else:
        receipt["nativeEditor"] = NATIVE_EDITOR
        build.check_report(source, job, receipt, local_server=True, local_web=True)
    runner.install_build(stage, job, receipt)
    # Each target starts cold, so nothing reads this disposable project again.
    # A release keeps the symbols of the server it ships.
    shutil.rmtree(project)
    if not release:
        shutil.rmtree(stage / "server-debug", ignore_errors=True)
    return receipt


def verify_server(source, server):
    import server_image
    require(server.get("nativeEditor") == NATIVE_EDITOR and
            read_json(build.receipt_path(source.root, "server")) == server, "Changed server receipt")
    build.check_report(source, "server", server, local_server=True)
    server_image.check_receipt(server, source, loopback=True)
    build.burst_libraries(source.root / "Builds/Server", server)
    server_image.check_package(source.root / "Builds/Server", server)


def verify_pair(source, server, web, check=unchanged):
    import web_player
    require(server["identity"] == web["identity"] and server["contentInputs"] == web["contentInputs"],
            "Server and Web identities differ")
    verify_server(source, server)
    require(web.get("nativeEditor") == NATIVE_EDITOR and web.get("webModule") == WEB_MODULE and
            read_json(build.receipt_path(source.root, "web")) == web, "Changed Web receipt")
    web_player.check_receipt(source, web, validation=True)
    product = source.root / "Builds/Web"
    files = web_player.streaming(product, web["contentInputs"])
    require(package_digest(product, expected_files=files) == web["packageSha256"] and
            not web["burstLibraries"], "Changed Web package")
    check(source)
    return dict(source=str(source.root), identity=web["identity"], serverSha256=server["packageSha256"],
                webSha256=web["packageSha256"])


def pristine(source):
    # Never ask Git, Python or a package manager to run in a supplied clone.
    # In particular, a clone's index, ignore rules and local hooks cannot
    # vouch for its contents. Compare even ignored Unity files to the caller.
    caller = Checkout.inspect(ROOT)
    require(not caller.dirty and source == replace(caller, root=source.root), "Different calling revision")
    tracked, directories = {}, set()
    for item in build.git(ROOT, "ls-tree", "-rz", "--full-tree", caller.revision).rstrip("\0").split("\0"):
        entry, name = item.split("\t", 1)
        mode, kind, oid = entry.split()
        require(kind == "blob" and mode in ("100644", "100755"), "Unexpected Git entry")
        path = source.root / name
        tracked[path] = (mode == "100755", oid)
        directories.update(path.parents)
    scratch = {source.root / name for name in (".git", ".local", "Builds", "Library",
               "tools/catalogue/bin", "tools/catalogue/obj", "tools/ingredients/bin", "tools/ingredients/obj")}
    pending = [source.root]
    while pending:
        for path in pending.pop().iterdir():
            require(not path.is_symlink(), "Linked private source")
            if path.is_dir():
                if path not in scratch:
                    require(path in directories, "Unexpected private directory")
                    pending.append(path)
                continue
            require(path in tracked and path.is_file(), "Unexpected private file")
            executable, expected = tracked.pop(path)
            info = path.stat()
            digest = hashlib.sha1(f"blob {info.st_size}\0".encode(), usedforsecurity=False)
            with path.open("rb") as stream:
                for block in iter(lambda: stream.read(1 << 20), b""):
                    digest.update(block)
            require(digest.hexdigest() == expected and bool(info.st_mode & 0o111) == executable,
                    "Private source differs from the commit")
    require(not tracked, "Missing private source")


def private_source(initial, path):
    root = ROOT / path
    require(root.name == "Source" and root.parent.parent == ROOT / ".local/pairs" and
            re.fullmatch(initial.revision[:12] + "-[a-z0-9_]{8}", root.parent.name),
            "Use the source path printed by --server-only")
    local(root)
    info = root.parent.stat()
    require(root.is_dir() and info.st_uid == os.getuid() and not info.st_mode & 0o077 and
            root.stat().st_uid == os.getuid(), "Expected a private local build directory")
    return replace(initial, root=root)


def checkpoint(source, record, server):
    root = source.root
    head = local(root / ".git/HEAD")
    require(head.is_file() and head.stat().st_size == 41 and head.read_bytes() == (source.revision + "\n").encode() and
            server["contentInputs"] == record["contentInputs"] and server["identity"]["content"] == record["content"],
            "Different source, bake or server")
    verify_server(source, server)
    files = (".git/config", ".git/index", ".local/headless/content/receipt.json",
             ".local/headless/server.json", ".local/headless/server/job.json")
    digests = {}
    for name in files:
        path = local(root / name)
        require(path.is_file(), "Missing private build evidence")
        digests[name] = file_digest(path)
    require(digests[".local/headless/server.json"] == digests[".local/headless/server/job.json"],
            "Changed server receipt")
    return dict(source=str(root), identity=server["identity"], serverSha256=server["packageSha256"],
                device=root.stat().st_dev, inode=root.stat().st_ino, files=digests)


def publish(path, result):
    pending = path.with_suffix(".tmp")
    require(not os.path.lexists(path), "A completed build already exists")
    with pending.open("x") as stream:
        stream.write(json.dumps(result, sort_keys=True) + "\n")
    pending.rename(path)
    return result


def reuse(initial, base):
    """An earlier pair of this commit, verified again byte for byte, or None."""
    for path in sorted(base.glob(initial.revision[:12] + "-*/verified.json"), reverse=True):
        handle = None
        try:
            source = private_source(initial, path.parent / "Source")
            handle = retention.lock(path.parent)
            if handle is None:
                continue
            pristine(source)
            server, web = [read_json(build.receipt_path(source.root, job)) for job in ("server", "web")]
            result = verify_pair(source, server, web, pristine)
            if result == read_json(path):
                return result
        except (ValueError, OSError, KeyError, TypeError, run.Blocked):
            continue
        finally:
            if handle is not None:
                os.close(handle)
    return None


def worktrees():
    """Every checkout of this repository on this computer, this one included."""
    listing = build.git(ROOT, "worktree", "list", "--porcelain")
    return [Path(line[9:]) for line in listing.splitlines() if line.startswith("worktree ")]


def adopt(initial, base):
    """A pair that another worktree built from this commit, or None.

    The source is exported afresh from this checkout. Only products, receipts
    and logs are copied, and they pass the same checks as a new pair.
    """
    for other in worktrees():
        pairs = other / ".local/pairs"
        if other == ROOT or not pairs.is_dir() or pairs.resolve() != pairs:
            continue
        for path in sorted(pairs.glob(initial.revision[:12] + "-*/verified.json"), reverse=True):
            theirs = mine = directory = None
            try:
                theirs = retention.lock(path.parent)
                if theirs is None:
                    continue
                with retention.guard(base):
                    directory = Path(tempfile.mkdtemp(dir=base, prefix=initial.revision[:12] + "-"))
                    mine = retention.lock(directory)
                source = export(initial, directory / "Source")
                for name in ("Builds", ".local/headless"):
                    shutil.copytree(local(path.parent / "Source" / name), source.root / name, symlinks=True,
                                    ignore=shutil.ignore_patterns("Project"))
                pristine(source)
                server, web = [read_json(build.receipt_path(source.root, job)) for job in ("server", "web")]
                result = verify_pair(source, server, web, pristine)
                if dict(result, source=None) == dict(read_json(path), source=None):
                    publish(directory / "verified.json", result)
                    directory = None
                    return result
            except (ValueError, OSError, KeyError, TypeError, subprocess.SubprocessError, run.Blocked):
                continue
            finally:
                if directory is not None:
                    shutil.rmtree(directory, ignore_errors=True)
                for handle in (mine, theirs):
                    if handle is not None:
                        os.close(handle)
    return None


def pair(*, server_only=False, finish_web=None, test=None, rebuild=False):
    host()
    initial = Checkout.inspect(ROOT)
    if server_only or test or rebuild or finish_web is not None:
        return produce(initial, server_only=server_only, finish_web=finish_web, test=test, rebuild=rebuild)
    # Worktrees at one commit need one build. The first makes it and the others copy it.
    with turns.single("pair-" + initial.revision):
        return produce(initial)


def produce(initial, *, server_only=False, finish_web=None, test=None, rebuild=False):
    require(not initial.dirty and Path.cwd() == ROOT, "Run from a clean project root")
    require((test is None or test in MODES) and sum((server_only, finish_web is not None, test is not None)) <= 1,
            "Choose one local validation job")
    base = local(ROOT / (".local/tests" if test else ".local/pairs"))
    base.mkdir(mode=0o700, parents=True, exist_ok=True)
    usage = retention.Usage()
    if finish_web is None:
        retention.sweep(ROOT, base)
        if not (server_only or test or rebuild) and (result := reuse(initial, base)):
            retention.say("This commit is already built and still verifies. Use --rebuild for a fresh pair.")
            return result
        if not (server_only or test or rebuild) and (result := adopt(initial, base)):
            retention.say("Copied and verified the pair another worktree built from this commit. "
                          "Use --rebuild for a fresh pair.")
            retention.sweep(ROOT, base)
            return result
    # Nothing is staged while this run waits, so a queue of builds costs no disk or memory.
    with turns.hold("unity", f"{ROOT.name}, {test or ('web' if finish_web else 'server' if server_only else 'pair')}"):
        return build_copy(initial, base, usage, server_only, finish_web, test)


def build_copy(initial, base, usage, server_only, finish_web, test):
    require(Checkout.inspect(ROOT) == initial, "The checkout moved while this run waited")
    if finish_web is None:
        with retention.guard(base):
            directory = Path(tempfile.mkdtemp(dir=base, prefix=initial.revision[:12] + "-"))
            handle = retention.lock(directory)
    else:
        directory = private_source(initial, finish_web).root.parent
        handle = retention.lock(directory)
        require(handle is not None, "Another run is using this private build")
    done = False
    try:
        result = assemble(initial, directory, usage, server_only, finish_web is not None, test)
        done = True
        return result
    finally:
        try:
            # A refused --finish-web leaves the waiting server as it was.
            retention.trim(directory)
            usage.begin(None)
            record_usage(directory, usage)
        except OSError:
            retention.say("Could not clean the private build")
        os.close(handle)
        if not done and retention.state(directory) == "failed":
            retention.say(f"Kept the logs of this failed run in {directory.relative_to(ROOT)}")
        retention.sweep(ROOT, base)


def record_usage(directory, usage):
    path = directory / "usage.json"
    record = read_json(path) if path.exists() else dict(written={})
    for stage, size in usage.stages.items():
        record["written"][stage] = record["written"].get(stage, 0) + size
    record["held"] = retention.held(directory)
    path.write_text(json.dumps(record, sort_keys=True) + "\n")
    retention.say(f"Wrote {sum(usage.stages.values()) / 1e9:.2f} GB, the private copy now holds "
                  f"{record['held'] / 1e9:.2f} GB")


def assemble(initial, directory, usage, server_only, finish_web, test):
    if finish_web:
        usage.begin("web")
        source = replace(initial, root=directory / "Source")
        pristine(source)
    else:
        print(f"Preparing private build in {directory.relative_to(ROOT)}", file=sys.stderr, flush=True)
        usage.begin("export")
        source = export(initial, directory / "Source")
    # All tools (including the Worker validators) come from the caller. Change
    # only the root used to stage and install the isolated Unity products.
    previous = run.doctor.PROJECT
    run.doctor.PROJECT = source.root
    try:
        run.doctor.project_lock(source.root)
        work = local(source.root / ".local/headless")
        marker = directory / "server-only.json"
        if finish_web:
            require(not any(os.path.lexists(p) for p in (directory / "verified.json", work / "web",
                    work / "web.json", source.root / "Builds/Web")), "Web build already attempted")
            saved = read_json(marker)
            record = check_bake(source, work, run)
            server = read_json(work / "server.json")
            require(saved == checkpoint(source, record, server), "Private build changed")
            check = pristine
        else:
            installation(run, Path.home())
            work.mkdir(mode=0o700, parents=True)
            print("Baking shared content", file=sys.stderr, flush=True)
            usage.begin("bake")
            record = bake(source, work, run)
            if test:
                print(f"Running {MODES[test]} tests offscreen", file=sys.stderr, flush=True)
                usage.begin(test)
                result = compile_target(source, test, work, record, run, pristine)
                return publish(directory / "tests.json", result)
            print("Building the Linux server", file=sys.stderr, flush=True)
            usage.begin("server")
            server = compile_target(source, "server", work, record, run)
            if server_only:
                pristine(source)
                require(record == check_bake(source, work, run), "Changed content bake")
                return publish(marker, checkpoint(source, record, server))
            check = unchanged
        installation(run, Path.home())
        print("Building the Web player", file=sys.stderr, flush=True)
        usage.begin("web")
        web = compile_target(source, "web", work, record, run, check)
        result = verify_pair(source, server, web, check)
        return publish(directory / "verified.json", result)
    finally:
        run.doctor.PROJECT = previous


def command(args):
    if not args:
        return pair()
    if args == ["--rebuild"]:
        return pair(rebuild=True)
    if args == ["--clean"]:
        host()
        for name in ("pairs", "tests"):
            retention.sweep(ROOT, ROOT / ".local" / name)
        return dict(cleaned=str(ROOT / ".local"))
    if args == ["--clean-all"]:
        # The rules each worktree applies to itself, for those whose last run was killed.
        host()
        roots = [root for root in worktrees() if root.is_dir()]
        for root in roots:
            for name in ("pairs", "tests"):
                retention.sweep(root, root / ".local" / name)
        return dict(cleaned=[str(root / ".local") for root in roots])
    if args == ["--server-only"]:
        return pair(server_only=True)
    if len(args) == 2 and args[0] == "--test" and args[1] in MODES:
        return pair(test=args[1])
    if len(args) == 2 and args[0] == "--finish-web":
        # No command lookup through the supplied copy, even if it was on PATH.
        previous = os.environ.get("PATH")
        os.environ["PATH"] = os.defpath
        try:
            return pair(finish_web=Path(args[1]))
        finally:
            if previous is None:
                del os.environ["PATH"]
            else:
                os.environ["PATH"] = previous
    raise SystemExit("Usage: python3 -IB tools/headless/native.py [--rebuild | --clean | --clean-all | --server-only | --finish-web SOURCE | --test edit|play]")


if __name__ == "__main__":
    os.umask(0o077)
    # Let a stopped run clean up like a failed one.
    signal.signal(signal.SIGTERM, lambda *_: sys.exit(143))
    try:
        print(json.dumps(command(sys.argv[1:]), sort_keys=True))
    except (ValueError, OSError, KeyError, TypeError, subprocess.SubprocessError):
        raise SystemExit("Local validation stopped. Check the trusted Linux installation, clean revision and private build files.") from None
