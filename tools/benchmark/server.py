"""One isolated, measured Linux validation server in a delegated user service."""

import json
import os
from pathlib import Path
import signal
import subprocess
import sys
import time

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from player.build import local, require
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


def restore(room, prepared):
    # Each tier starts with a private copy of exactly the same tick-zero save.
    source = local(room.parents[1] / "prepared/room.save")
    require(40 < source.stat().st_size <= 1024 * 1024, "Invalid starting room size")
    target = room / "data/room.save"
    with target.open("xb") as output:
        output.write(source.read_bytes())
    require(file_digest(target) == prepared["saveSha256"] and generation(room) == 1, "Wrong starting room")


def joined_chart(joined, expected):
    require(sorted(item["seat"] for item in joined) == list(range(4)), "Duplicated seats")
    fields = ("seed", "chartSha256", "chartBytes")
    chart = {field: joined[0][field] for field in fields}
    require(all(item[k] == chart[k] for item in joined for k in fields)
            and (expected is None or all(expected[k] == chart[k] for k in fields)), "Mismatched room chart")
    return chart


def guests(options, result, address, cgroup, server, room):
    clients = []
    folders = [Path.cwd() / ("seat-" + str(i)) for i in range(4)]
    started = ticks()
    schedule = Path("/proc") / str(server.pid) / "schedstat"
    checkpoint = room / "data/room.save"
    samples = []
    previous = None
    partial = None
    result["checkpointChanges"] = []
    bundled = options["seed"] is None
    expected = result["indexSha256"] if bundled else result["chartSha256"]
    try:
        for folder in folders:
            folder.mkdir()
            env = environment(folder, offscreen=True, silent=True)
            env.update(DOTNET_PROCESSOR_COUNT="2", DOTNET_EnableDiagnostics="0")
            with (folder / "client.log").open("xb") as log:
                clients.append(subprocess.Popen([
                    options["dotnet"], options["crew"], address, "bundled" if bundled else options["seed"],
                    options["content"], expected, str(options["frames"]), str(options["warmup"])],
                    cwd=folder, env=env, stdin=subprocess.DEVNULL, stdout=log, stderr=subprocess.STDOUT))
        began = None
        deadline = started + 35000
        result["status"] = "join-timeout"
        next_disk = 0
        while ticks() < deadline:
            if server.poll() is not None:
                result["status"] = "server-lost"
                break
            if any(p.poll() not in (None, 0) for p in clients):
                result["status"] = "client-failure"
                break
            if began is None and all((f / "ready").is_file() for f in folders):
                joined = [json.loads((f / "ready").read_bytes()) for f in folders]
                result.update(joined_chart(joined, options.get("restored") if bundled else result))
                result["joinMs"] = [round(item["joinMs"], 2) for item in sorted(joined, key=lambda j: j["seat"])]
                result["allJoinedMs"] = round(ticks() - started, 2)
                result["status"] = "exchange-timeout"
                progress(phase="joined", joinMs=result["joinMs"], **stats(cgroup))
                began = time.monotonic_ns() + 250_000_000
                Path("pending").write_text(str(began))
                Path("pending").replace("begin")
                deadline = began / 1e6 + options["frames"] * 1000 / 30 + 22000
            now = ticks()
            if began is not None:
                at = round(now - began / 1e6, 3)
                cpu = counters(cgroup / "cpu.stat")
                try:
                    run_ns, wait_ns, switches = map(int, schedule.read_text().split())
                except FileNotFoundError:
                    result["status"] = "server-lost"
                    break
                samples.append([at, cpu["usage_usec"], cpu["nr_throttled"],
                                cpu["throttled_usec"], run_ns, wait_ns, switches])
                # FileRoomStore flushes a temporary file before atomically
                # replacing the checkpoint. Sample only our synthetic room.
                with os.scandir(checkpoint.parent) as entries:
                    writing = any(e.name.startswith("room.save.") and e.name.endswith(".partial")
                                  for e in entries)
                if writing and partial is None:
                    partial = at
                inode = checkpoint.stat().st_ino
                if previous is not None and inode != previous:
                    result["checkpointChanges"].append(dict(atMs=at, partialFirstSeenMs=partial))
                    partial = None
                previous = inode
            if began and now >= (began / 1e6 + options["warmup"] * 1000 / 30) and "playFrom" not in result:
                result["playFrom"] = dict(ms=round(now - began / 1e6, 2), **stats(cgroup))
            if began and now >= (began / 1e6 + options["frames"] * 1000 / 30) and "playTo" not in result:
                result["playTo"] = dict(ms=round(now - began / 1e6, 2), **stats(cgroup))
            if now >= next_disk:
                result["roomPeakBytes"] = max(result["roomPeakBytes"], disk(room))
                next_disk = now + 250
            if all(p.poll() == 0 for p in clients):
                result["status"] = "completed"
                break
            time.sleep(.004)
        result["clientExit"] = [p.poll() for p in clients]
        Path("schedule.json").write_text(json.dumps(samples))
    finally:
        for client in clients:
            if client.poll() is None:
                client.kill()
            client.wait(timeout=3)


def run(options):
    root = Path.cwd()
    product = root / "Server"
    room = root / "room"
    (room / "output").mkdir(parents=True)
    (room / "data").mkdir()
    endpoint = room / "output/endpoint"
    args = server_args(room, options["seed"], desktop=True)
    if options["workers"] is not None:
        args = ["-job-worker-count", str(options["workers"]), *args]
    env = environment(room, offscreen=True, silent=True)
    require(package_digest(product) == options["package"], "Server staging digest mismatch")
    if "restored" in options:
        require(options["seed"] is None, "Cannot restore a bundled room in generated mode")
        restore(room, options["restored"])
    cgroup, controls = limit(options["quota"], options["memory"])
    result = dict(tier=options["tier"], seed=options["seed"], controls=controls,
                  packageSha256=options["package"], packageDiskBytes=disk(product),
                  roomPeakBytes=0, status="starting")
    if "restored" in options:
        result["restoreBundled"] = options["restored"]["seed"]
    count = 2 if options["quota"] == "max" else options["processors"]
    affinity = sorted(os.sched_getaffinity(0))[:count] if count else []
    if affinity:
        require(len(affinity) == count, "Insufficient allowed logical processors for the server")
        result["controlLogicalCPUs" if options["tier"] == "control" else "serverLogicalCPUs"] = affinity
    result["jobWorkers"] = options["workers"]
    def constrain():
        # Single-threaded observer. Move only the fork before exec.
        (cgroup / "cgroup.procs").write_text("0")
        if affinity:
            os.sched_setaffinity(0, affinity)

    begin = ticks()
    with (room / "console.log").open("xb") as log:
        server = subprocess.Popen([product / "LabyrinthServer", *args], cwd=room,
                                  stdin=subprocess.DEVNULL, stdout=log, stderr=subprocess.STDOUT,
                                  env=env, preexec_fn=constrain)
    try:
        require(str(server.pid) in (cgroup / "cgroup.procs").read_text().split(), "Server placement failed")
        if affinity:
            require(set(affinity) == os.sched_getaffinity(server.pid), "Server affinity was not applied")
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
            if "restored" in options:
                require(result["initialGeneration"] == 1, "Room advanced before admission")
            chart = room / "data/room.chart"
            if options["seed"] is None:
                require(not chart.exists(), "A bundled room published a generated chart")
                result["indexSha256"] = file_digest(product / "LabyrinthServer_Data/StreamingAssets/Labyrinth/islands.index")
            else:
                result["chartSha256"] = file_digest(chart)
                result["chartBytes"] = chart.stat().st_size
            progress(phase="ready", **result)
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
        require(all((cgroup / key).read_text().strip() == value for key, value in controls.items()),
                "Server limits changed during the run")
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
