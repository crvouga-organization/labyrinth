"""Local cold validation-server benchmark. No public endpoint or hosted credentials."""

import argparse
import io
import json
import os
from pathlib import Path
import platform
import re
import secrets
import shutil
import subprocess
import sys
import tarfile
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path[:0] = [str(HERE), str(HERE.parent)]
from player.build import (SERVER_MODULES, content_digest, content_files, native_host, git, local, read_json,
                          require, server_assemblies)
from player.launch import environment, valid_seed
from player.package import file_digest, package_digest
from player.server_payload import check_server_runtime
from summary import observations, assess


# CPU microseconds per 100 ms period, memory MiB, disk GB.
TIERS = {"lite": (6250, 256, 2), "basic": (25000, 1024, 4),
         "standard-1": (50000, 4096, 8), "standard-2": (100000, 6144, 12)}


def verified(args):
    require(native_host() == "linux" and "GITHUB_ACTIONS" not in os.environ,
            "Use a private Linux x64 checkout")
    identity, report = read_json(args.identity, 2048), read_json(args.report, 8192)
    require(set(identity) == {"id", "revision", "protocol", "content", "generator", "schema"},
            "Unexpected identity fields")
    require(not args.output.is_relative_to(args.server) and
            not any(args.output.is_relative_to(p.parent) for p in (args.report, args.identity)),
            "Keep reports separate from the source build")
    revision = identity["revision"]
    require(re.fullmatch("[a-f0-9]{40}", revision) and git(ROOT, "rev-parse", revision) == revision
            and type(identity["id"]) is int and identity["id"] == 0 and report["release"] is False
            and report["platform"] == "StandaloneLinux64" and report["subtarget"] == "Server"
            and report["backend"] == "IL2CPP" and report["hz"] == 30 and
            report["output"] == "Builds/Server/LabyrinthServer" and
            server_assemblies(report["assemblies"])
            and re.fullmatch("[a-f0-9]{32}", report["unityBuildId"]), "Expected a validation server")
    contract = json.loads(git(ROOT, "show", revision + ":platform/cloudflare/room-contract.json"))
    require(all(type(identity[k]) is int and identity[k] == v == report[k] for k, v in contract.items()),
            "Room contract mismatch")
    version = git(ROOT, "show", revision + ":ProjectSettings/ProjectVersion.txt").splitlines()[0]
    require(version == "m_EditorVersion: " + report["editor"], "Editor pin mismatch")
    require(re.fullmatch("[a-f0-9]{64}", args.package_sha256)
            and package_digest(args.server) == args.package_sha256, "Wrong packaged server digest")
    check_server_runtime(args.server)
    data = args.server / "LabyrinthServer_Data"
    assets = data / "StreamingAssets"
    trees = {key: git(ROOT, "rev-parse", revision + ":" + key) for key in ("Assets", "Packages", "ProjectSettings")}
    recipe = {"format": 1, "trees": trees, "islands.index": file_digest(assets / "Labyrinth/islands.index"),
              "reusable": file_digest(assets / "Ingredients/ingredients.index")}
    require(content_digest(recipe, trees) == identity["content"]
            and package_digest(args.server, expected_files=content_files(data, recipe)) == args.package_sha256,
            "Package content differs from selected commit")
    if args.seed is not None:
        require(not (assets / "Labyrinth" / (args.seed + ".island")).exists(), "Select a new, unbundled island")
    if args.restore_bundled is not None:
        require((assets / "Labyrinth" / (args.restore_bundled + ".island")).is_file(),
                "Requested island is absent from this build")
    require(os.access(args.server / "LabyrinthServer", os.X_OK), "Server executable unavailable")
    return identity, report


def compile_guests(root, revision):
    # Compile the real connection and view code at this product's source revision.
    # No packages, Unity installation, user profiles or application cache.
    source = root / "source"
    archive = subprocess.check_output(["git", "-C", ROOT, "archive", revision,
                                       *("Assets/Labyrinth/" + name for name in SERVER_MODULES),
                                       "tools/checks/Journey/SurveyContacts.cs", "tools/catalogue/islands.sha256"],
                                      env={"PATH": os.defpath}, timeout=20)
    with tarfile.open(fileobj=io.BytesIO(archive)) as files:
        require(all(member.isfile() or member.isdir() for member in files), "Unexpected source link")
        files.extractall(source, filter="data")
    sdks = subprocess.check_output(["dotnet", "--list-sdks"], text=True, timeout=10)
    paths = re.findall(r"^10\.\d+\.\d+ \[(.+)/sdk\]$", sdks, flags=re.M)
    require(paths, "The .NET 10 SDK is required")
    dotnet = Path(paths[-1]) / "dotnet"
    env = {"HOME": str(root), "TMPDIR": str(root), "PATH": os.defpath, "DOTNET_ROOT": str(dotnet.parent),
           "DOTNET_CLI_TELEMETRY_OPTOUT": "1", "DOTNET_NOLOGO": "1", "DOTNET_PROCESSOR_COUNT": "2",
           "DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE": "1"}
    subprocess.run([dotnet, "build", HERE / "Crew.csproj", "--disable-build-servers",
                    "--artifacts-path", root / "client", "-m:1", "-c", "Release",
                    "-p:Game=" + str(source / "Assets/Labyrinth")], env=env, timeout=90, check=True)
    return str(dotnet), str(root / "client/bin/Crew/release/Crew.dll")


def prepare(root, clients, server, island):
    start = root / "prepared"
    start.mkdir(mode=0o700)
    collection = server / "LabyrinthServer_Data/StreamingAssets/Labyrinth"
    env = environment(start, offscreen=True, silent=True)
    env.update(DOTNET_PROCESSOR_COUNT="2", DOTNET_EnableDiagnostics="0")
    data = subprocess.check_output([*clients, "--prepare-bundled", island, collection], cwd=start,
                                   env=env, stdin=subprocess.DEVNULL, timeout=30)
    receipt = json.loads(data)
    require(receipt["seed"] == island and receipt["indexSha256"] == file_digest(collection / "islands.index")
            and receipt["saveSha256"] == file_digest(start / "room.save"), "Wrong initial checkpoint")
    return receipt


def attempt(root, args, identity, clients, tier, restored=None):
    directory = root / tier
    directory.mkdir()
    shutil.copytree(args.server, directory / "Server", symlinks=True)
    quota, mib, gb = ("max", 4096, 8) if tier == "control" else TIERS[tier]
    warmup = 90
    config = dict(seed=args.seed, tier=tier, quota=quota, memory=mib << 20, disk=gb * 10**9,
                  dotnet=clients[0], crew=clients[1], content=identity["content"], package=args.package_sha256,
                  processors=args.processors, workers=args.job_workers,
                  warmup=warmup, frames=warmup + 30 * args.seconds)
    unit = f"labyrinth-bench-{secrets.token_hex(8)}.service"
    command = ["systemd-run", "--user", "--unit=" + unit, "--wait", "--pipe", "--collect", "--quiet",
               "-p", "Delegate=cpu memory", "-p", "DelegateSubgroup=observer",
               "-p", f"RuntimeMaxSec={235 + args.seconds}", "-p", "WorkingDirectory=" + str(directory),
               "--", "/usr/bin/env", "-i", "PATH=/usr/bin:/bin", "BENCH_UNIT=" + unit,
               "/usr/bin/python3", "-IB", HERE / "server.py"]
    origin = "the shipped collection" if args.seed is None else f"seed {args.seed}"
    if restored is not None:
        config["restored"] = restored
        origin = f"restored bundled island {args.restore_bundled}"
    print(f"Measuring {tier} for {origin}", flush=True)
    with subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True) as service:
        service.stdin.write(json.dumps(config))
        service.stdin.close()
        result = None
        try:
            for line in service.stdout:
                info = json.loads(line)
                if info["phase"] == "result":
                    result = info
                else:
                    print(line.strip(), flush=True)
            require(service.wait(timeout=10) == 0 and result, "Benchmark observer stopped")
        finally:
            if service.poll() is None:
                subprocess.run(["systemctl", "--user", "stop", unit], timeout=15, check=False)
    result.update(observations(directory, config))
    assess(result, config)
    return result


def measure(args):
    identity, report = verified(args)
    tiers = list(TIERS)
    first, last = tiers.index(args.first), tiers.index(args.last)
    require(first <= last, "The initial cap exceeds the final cap")
    args.output.mkdir(mode=0o700, parents=True, exist_ok=False)
    scratch = local(ROOT / ".local")
    scratch.mkdir(mode=0o700, exist_ok=True)
    context = dict(format=1, packageSha256=args.package_sha256, seed=args.seed, identity=identity,
                   buildSha256=file_digest(args.report), identitySha256=file_digest(args.identity),
                   unityBuildId=report["unityBuildId"], editor=report["editor"], system=platform.system(),
                   kernel=platform.release(), machine=platform.machine(), warmupSeconds=3,
                   measuredSeconds=args.seconds, clientCount=4, requestedHz=30,
                   backend=report["backend"], processors=args.processors, jobWorkers=args.job_workers,
                   benchmarkSha256={file.name: file_digest(file) for file in HERE.iterdir()
                                    if file.suffix in (".py", ".cs", ".csproj")})
    with tempfile.TemporaryDirectory(prefix="room-bench-", dir=scratch) as temp:
        root = Path(temp)
        clients = compile_guests(root, identity["revision"])
        restored = None
        if args.restore_bundled is not None:
            restored = prepare(root, clients, args.server, args.restore_bundled)
            context["restored"] = restored
        (args.output / "run.json").write_text(json.dumps(context, indent=2, sort_keys=True) + "\n")
        for tier in (["control"] if args.control else tiers[first:last + 1]):
            result = attempt(root, args, identity, clients, tier, restored)
            text = json.dumps(result, indent=2, sort_keys=True)
            (args.output / (tier + ".json")).write_text(text + "\n")
            print(text, flush=True)
            if result["passed"]:
                return 0
    return 1


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    for name in ("server", "identity", "report", "output"):
        parser.add_argument("--" + name, type=lambda name: local(Path(name).absolute()), required=True)
    parser.add_argument("--package-sha256", required=True)
    source = parser.add_mutually_exclusive_group()
    source.add_argument("--seed")
    source.add_argument("--bundled", action="store_true", help="Leave seed blank and let the authority draw a shipped island")
    source.add_argument("--restore-bundled", metavar="ID", help="Restore an empty room on this shipped island")
    parser.add_argument("--seconds", type=int, default=20)
    placement = parser.add_mutually_exclusive_group()
    placement.add_argument("--control", action="store_true", help="Only use the two-CPU control without a quota")
    placement.add_argument("--processors", type=int, choices=(1, 2),
                           help="Restrict just the server child to this many allowed CPUs, retaining its quota")
    parser.add_argument("--job-workers", type=int, choices=(1, 2),
                        help="Set the Unity job worker count on the measured server")
    parser.add_argument("--first", choices=TIERS, default="lite")
    parser.add_argument("--last", choices=TIERS, default="standard-2")
    args = parser.parse_args()
    if any(not valid_seed(x) for x in (args.seed, args.restore_bundled) if x is not None):
        parser.error("Use a canonical unsigned 64-bit island ID")
    if not 10 <= args.seconds <= 300:
        parser.error("Use a 10–300 second sample")
    if args.seed is None and not args.bundled and args.restore_bundled is None:
        args.seed = str(secrets.randbits(64))
    os.umask(0o077)
    return measure(args)


if __name__ == "__main__":
    sys.exit(main())
