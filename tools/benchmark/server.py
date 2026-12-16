"""One isolated, measured Linux validation server in a delegated user service."""

import json
import os
from pathlib import Path
import signal
import subprocess
import sys
import time

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from player.build import require
from player.launch import environment, room_address, server_args
from player.package import file_digest, package_digest
from player.server_check import generation


def ticks():
    return time.monotonic_ns() / 1e6


def counters(path):
    return {k: int(v) for k, v in (line.split() for line in path.read_text().splitlines())}


def group():
    location = Path("/proc/self/cgroup").read_text().strip()
    require(location.startswith("0::/"), "Requires unified cgroup v2")
    return Path("/sys/fs/cgroup") / location[4:]


def limit(quota, memory):
    # Transient unit defaults can override CPUQuota or MemoryMax. The parent
    # belongs to this short-lived user service. Leave its own limits intact.
    observer = group()
    parent = observer.parent
    require(observer.name == "observer" and parent.name.endswith(".service")
            and parent.name == os.environ["BENCH_UNIT"], "Expected the dedicated benchmark service")
    (parent / "cgroup.subtree_control").write_text("+cpu +memory")
    server = parent / "server"
    server.mkdir()
    controls = {"cpu.max": f"{quota} 100000", "memory.max": str(memory),
                "memory.swap.max": "0", "memory.oom.group": "1"}
    for key, value in controls.items():
        (server / key).write_text(value)
        require((server / key).read_text().strip() == value, "Server limit was not applied")
    return server, controls


def disk(root):
    return sum(path.lstat().st_blocks * 512 for path in root.rglob("*"))


def stats(cgroup):
    cpu = counters(cgroup / "cpu.stat")
    memory = counters(cgroup / "memory.events")
    return dict(cpuUsec=cpu["usage_usec"], throttledUsec=cpu["throttled_usec"],
                throttlePeriods=cpu["nr_throttled"], cpuPeriods=cpu["nr_periods"],
                memoryPeakBytes=int((cgroup / "memory.peak").read_text()),
                oomKills=memory["oom_kill"], memoryMaxEvents=memory["max"])


def progress(**fields):
    print(json.dumps(fields, sort_keys=True), flush=True)


def run(options):
    root = Path.cwd()
    product = root / "Server"
    room = root / "room"
    (room / "output").mkdir(parents=True)
    (room / "data").mkdir()
    endpoint = room / "output/endpoint"
    args = server_args(room, options["seed"], desktop=True)
    env = environment(room, offscreen=True, silent=True)
    require(package_digest(product) == options["package"], "Server staging digest mismatch")
    cgroup, controls = limit(options["quota"], options["memory"])
    result = dict(tier=options["tier"], seed=options["seed"], controls=controls,
                  packageSha256=options["package"], packageDiskBytes=disk(product),
                  roomPeakBytes=0, status="starting")
    def constrain():
        # Single-threaded observer. Move only the fork before exec.
        (cgroup / "cgroup.procs").write_text("0")

    begin = ticks()
    with (room / "console.log").open("xb") as log:
        server = subprocess.Popen([product / "LabyrinthServer", *args], cwd=room,
                                  stdin=subprocess.DEVNULL, stdout=log, stderr=subprocess.STDOUT,
                                  env=env, preexec_fn=constrain)
    try:
        require(str(server.pid) in (cgroup / "cgroup.procs").read_text().split(), "Server placement failed")
        last = begin
        while server.poll() is None and not endpoint.exists() and ticks() - begin < 120000:
            now = ticks()
            if now - last > 10000:
                progress(phase="startup", elapsedMs=round(now-begin), **stats(cgroup))
                last = now
            time.sleep(.02)
        result["launchMs"] = round(ticks() - begin, 2)
        result["cold"] = stats(cgroup)
        result["roomPeakBytes"] = disk(room)
        if server.poll() is not None or not endpoint.exists():
            result["status"] = ("oom" if result["cold"]["oomKills"] else
                                "startup-timeout" if server.poll() is None else "early-exit")
        else:
            address = room_address(endpoint)
            result["initialGeneration"] = generation(room)
            result["chartSha256"] = file_digest(room / "data/room.chart")
            result["chartBytes"] = (room / "data/room.chart").stat().st_size
            progress(phase="ready", **result)
            if options.get("startupOnly"):
                result["status"] = "startup-only"
            else:
                guests(options, result, address, cgroup, server, room)
    finally:
        if server.poll() is None:
            (room / "output/stop").touch()
            try:
                server.wait(timeout=15)
            except subprocess.TimeoutExpired:
                server.terminate()
                try:
                    server.wait(timeout=3)
                except subprocess.TimeoutExpired:
                    server.kill()
                    server.wait(timeout=3)
        result.update(exitCode=server.returncode, totalMs=round(ticks() - begin, 2), **stats(cgroup))
        result["roomPeakBytes"] = max(result["roomPeakBytes"], disk(room))
        if result["oomKills"]:
            result["status"] = "oom"
        if "initialGeneration" in result and not server.returncode:
            result["finalGeneration"] = generation(room)
        require(package_digest(product) == options["package"], "Server modified the package")
    progress(phase="result", **result)


if __name__ == "__main__":
    os.umask(0o077)
    signal.signal(signal.SIGTERM, lambda *_: sys.exit(143))
    run(json.load(sys.stdin))
