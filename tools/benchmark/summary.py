"""No packet contents, private profiles, room paths or return tickets leave the run."""

from itertools import pairwise
from bisect import bisect_left
import json
import math
from pathlib import Path


def distribution(values):
    values = sorted(values)
    if not values:
        return None
    return {name: round(values[math.ceil(len(values) * p) - 1], 3)
            for name, p in (("p50", .50), ("p95", .95), ("p99", .99), ("max", 1))}


def observations(root, options):
    clients = []
    frames = []
    contacts = []
    calls = {}
    rtts = []
    schedule = Path(root) / "schedule.json"
    samples_cpu = json.loads(schedule.read_bytes()) if schedule.exists() else []
    sample_times = [sample[0] for sample in samples_cpu]
    def counter(t):
        return samples_cpu[min(bisect_left(sample_times, t), len(samples_cpu) - 1)]
    for folder in sorted(Path(root).glob("seat-*")):
        if not (folder / "ready").is_file():
            continue
        info = json.loads((folder / "ready").read_bytes())
        report = dict(seat=info["seat"], joinedMs=round(info["joinMs"], 2))
        clients.append(report)
        if (folder / "done").is_file():
            report.update(json.loads((folder / "done").read_bytes()))
        trace = folder / "frames.ndjson"
        if not trace.exists():
            continue
        rows = [json.loads(line) for line in trace.read_text().splitlines(keepends=True) if line.endswith("\n")]
        n = options["frames"]
        report["acknowledged"] = len(rows[:n])
        samples = rows[options["warmup"]:n]
        if len(samples) < 2:
            continue
        frames.append(samples)
        t = samples[-1]["received"] - samples[0]["received"]
        elapsed = t / 1000
        ticks = samples[-1]["tick"] - samples[0]["tick"]
        intervals = [r["received"] - p["received"] for p, r in pairwise(samples)]
        latencies = [r["received"] - r["sent"] for r in samples]
        rtts.extend(latencies)
        contacts.append({voice for r in samples for voice in r["voices"]})
        calls[report["seat"]] = {r["call"] for r in samples if r["call"]}
        def window(chunk):
            return dict(rttMs=distribution(r["received"] - r["sent"] for r in chunk),
                        laterInputs=distribution(r["pending"] for r in chunk))
        report["warmupWindow"] = window(rows[:options["warmup"]])
        if len(rows) > n + 90:
            # Compare each connection to its own last measured input. When
            # saturated these times can be several seconds apart across seats.
            last = samples[-1]["sent"]
            after = [r for r in rows[n:] if r["sent"] >= last + 500]
            report["queueProbe"] = dict(before=window(samples[-60:]), after=window(after[:60]),
                                        pauseTargetMs=500 if report["seat"] == 0 else 0,
                                        sendGapMs=round(rows[n]["sent"] - last, 3))
        if samples_cpu:
            gaps = []
            for first, last in pairwise(samples):
                gap = last["received"] - first["received"]
                skipped = last["tick"] - first["tick"] - 1
                if gap < 50 and not skipped:
                    continue
                a, b = counter(first["received"]), counter(last["received"])
                gaps.append(dict(atMs=round(first["received"], 2), intervalMs=round(gap, 2),
                                 fromTick=first["tick"], toTick=last["tick"],
                                 skipped=skipped, serverCpuMs=round((b[1] - a[1]) / 1000, 3),
                                 throttlePeriods=b[2] - a[2], throttleMs=round((b[3] - a[3]) / 1000, 3),
                                 mainCpuMs=round((b[4] - a[4]) / 1e6, 3),
                                 mainRunQueueMs=round((b[5] - a[5]) / 1e6, 3)))
            report["worstIntervals"] = sorted(gaps, key=lambda item: -item["intervalMs"])[:5]
        report.update(
            firstTick=samples[0]["tick"], lastTick=samples[-1]["tick"], tickHz=round(ticks / elapsed, 3),
            acknowledgedHz=round((len(samples) - 1) / elapsed, 3),
            tickDeficit=max(0, round(elapsed * 30) - ticks),
            unobservedTicks=sum(max(0, b["tick"] - a["tick"] - 1) for a, b in pairwise(samples)),
            rttMs=distribution(latencies), intervalMs=distribution(intervals),
            firstWindow=window(samples[:60]), lastWindow=window(samples[-60:]),
            sentLateMs=distribution(r["sent"] - (r["index"] - 1) * 1000 / 30 for r in samples),
            overTwoIntervals=sum(delay > 2000 / 30 for delay in intervals),
            onlineSamples=sum(r["online"] == 4 for r in samples),
            movingSamples=sum(r["moving"] for r in samples),
            allMovingSamples=sum(r["allMoving"] for r in samples),
            metres=round(sum(math.hypot(a["x"] - b["x"], a["z"] - b["z"]) for a, b in pairwise(samples)), 3),
            payloadKiBps=round((samples[-1]["payload"] - samples[0]["payload"]) / 1024 / elapsed, 3))
    summary = {"clients": sorted(clients, key=lambda client: client["seat"]), "rttMs": distribution(rtts)}
    if len(samples_cpu) > 1:
        begin, end = options["warmup"] * 1000 / 30, options["frames"] * 1000 / 30
        first, last = counter(begin), counter(end)
        summary["scheduler"] = dict(sampleIntervalMs=distribution(b - a for a, b in pairwise(sample_times)),
                                    mainCpuMs=round((last[4] - first[4]) / 1e6, 3),
                                    mainRunQueueMs=round((last[5] - first[5]) / 1e6, 3),
                                    mainDispatches=last[6] - first[6])
    if len(frames) == 4:
        start = max(rows[0]["tick"] for rows in frames)
        end = min(rows[-1]["tick"] for rows in frames)
        present = {r["tick"] for rows in frames for r in rows if start <= r["tick"] <= end}
        shared = set.intersection(*contacts)
        summary.update(commonRange=[start, end], unobservedOnAllSeats=max(0, end - start + 1 - len(present)),
                       confirmedCallsBySeat=[len(calls[i]) for i in range(4)],
                       sharedCallsBySeat=[len(calls[i] & shared) for i in range(4)])
    return summary


def assess(result, options):
    """Size for an active, interactive room. Direct simulation spans remain unobserved."""
    checks = {}
    result["diskBudgetBytes"] = options["disk"]
    checks["disk"] = result["packageDiskBytes"] + result["roomPeakBytes"] <= options["disk"]
    result["startupBudgetMs"] = 12000 if options["seed"] is None else 120000
    checks["startup"] = result["launchMs"] <= result["startupBudgetMs"] and "initialGeneration" in result
    checks["health"] = result["exitCode"] == 0 and result["oomKills"] == 0
    if "playFrom" in result and "playTo" in result:
        start, end = result["playFrom"], result["playTo"]
        result["active"] = {key: end[key] - start[key] for key in
                            ("cpuUsec", "cpuPeriods", "throttlePeriods", "throttledUsec")}
        result["active"]["meanCores"] = round(result["active"]["cpuUsec"] / ((end["ms"] - start["ms"]) * 1000), 4)
    if result["status"] == "completed":
        clients = result["clients"]
        samples = options["frames"] - options["warmup"]
        checks["fourSeats"] = [c["seat"] for c in clients] == [0, 1, 2, 3]
        checks["delivered"] = all(c["acknowledged"] == options["frames"] and c["onlineSamples"] == samples
                                   for c in clients)
        checks["movedTogether"] = all(c["metres"] > 0 and c["allMovingSamples"] >= samples * .9 for c in clients)
        checks["sharedCalls"] = (all(result["sharedCallsBySeat"]) and
                                 result["confirmedCallsBySeat"] == result["sharedCallsBySeat"])
        checks["rate"] = all(c["tickHz"] >= 29.7 and c["acknowledgedHz"] >= 29.7 for c in clients)
        checks["rejoin"] = (all(c["sawDeparture"] for c in clients[:3]) and clients[3]["returnMs"] is not None
                            and result.get("finalGeneration", 0) > result["initialGeneration"])
        result["plannedDepartures"] = 1
        result["confirmedReturns"] = int(checks["rejoin"])
        result["unexpectedDisconnects"] = 0  # Any interrupted stream fails its independent client process.
    result["checks"] = checks
    result["passed"] = result["status"] == "completed" and all(checks.values())
