"""Measure the native playable route, using an ephemeral save and no video recorder."""
import json
from hashlib import sha256
import math
import os
from pathlib import Path
import platform
import re
import subprocess
import time


def metrics(output):
    windows, total = [], None
    for line in output.splitlines():
        name, *fields = line.split(" ")
        if name not in ("lab_frame", "lab_frame_total"):
            continue
        samples = {}
        for field in fields:
            key, value = field.split("=", 1)
            number = float(value)
            samples[key] = int(number) if number.is_integer() else number if math.isfinite(number) else None
        if name == "lab_frame_total":
            total = samples
        else:
            windows.append(samples)
    if not total or not windows or not total.get("n"):
        raise ValueError("No warm frame samples. Rebuild the optimized client and check the GPU log.")
    return windows, total


def hardware():
    facts = {"os": platform.platform(), "arch": platform.machine()}
    if platform.system() == "Darwin":
        # Select only model and chip. Do not save serial numbers or host identifiers.
        raw = subprocess.check_output(["system_profiler", "SPHardwareDataType", "-json"], timeout=20)
        item = json.loads(raw)["SPHardwareDataType"][0]
        facts.update({key: item.get(key) for key in ("machine_name", "machine_model", "chip_type")})
    return facts


def peak_child_bytes():
    """Maximum RSS of any child already reaped by this process."""
    if platform.system() not in ("Darwin", "Linux"):
        return None
    import resource
    value = resource.getrusage(resource.RUSAGE_CHILDREN).ru_maxrss
    return value if platform.system() == "Darwin" else value * 1024


def fingerprint(path):
    digest = sha256()
    with path.open("rb") as stream:
        while data := stream.read(1024 * 1024):
            digest.update(data)
    return digest.hexdigest()


def evidence(output):
    """Keep normalized renderer facts. Raw host and device logs stay private."""
    adapter = re.search(r'AdapterInfo \{ name: "([^"]+)".*?backend: (\w+)', output)
    end = re.search(r"^frames=\d+ .*?tick=(\d+) won=(true|false)", output, re.M)
    first = re.search(r"^lab_first_render after_join_ms=([\d.]+)", output, re.M)
    quality = re.search(r"^lab_quality (.*)$", output, re.M)
    slow = (dict(tick=int(tick), x=float(x), z=float(z), ms=float(ms))
            for tick, x, z, ms in re.findall(
                r"^slow tick=(\d+) x=(-?[\d.]+) z=(-?[\d.]+) ms=([\d.]+)", output, re.M))
    crossings = []
    for line in output.splitlines():
        if line.startswith("stream tick="):
            row = dict(field.split("=", 1) for field in line.split()[1:])
            center = [int(axis) for axis in row.pop("center").split(",")]
            ready_ms = float(row.pop("ready_ms"))
            crossings.append(dict(center=center, ready_ms=ready_ms, **{k: int(v) for k, v in row.items()}))
    return {
        "adapter": adapter[1] if adapter else None,
        "backend": adapter[2] if adapter else None,
        "quality": dict(field.split("=", 1) for field in quality[1].split()) if quality else None,
        "last_tick": int(end[1]) if end else None,
        "won": end[2] == "true" if end else None,
        "first_render_after_join_ms": float(first[1]) if first else None,
        "worst_hitch": max(slow, key=lambda sample: sample["ms"], default=None),
        "crossings": crossings,
        "shader_error": bool(re.search(r"(?im)^.*(?:ERROR.*shader|shader.*ERROR|wgpu validation error)", output)),
    }


def slowest(windows, total, seconds):
    complete = [w["fps"] for w in windows if w["end_s"] - w["start_s"] >= 4.99]
    # The client excludes the initial two seconds before starting the timeline.
    if not complete or total["end_s"] < seconds - 2.5:
        raise SystemExit("No complete five-second window or the walk ended early.")
    if total.get("rolling_fps") is not None:
        complete.append(total["rolling_fps"])
    return min(complete)


def benchmark(args, root, room_for_check):
    if args.seconds < 10 or args.require_60 and args.seconds < 60:
        raise SystemExit("Allow at least 10 seconds for a proxy or 60 seconds with --require-60.")
    folder = args.game.resolve() if args.game else root
    binaries = folder / "bin" if args.game else root / "target/release"
    if not (binaries / ("client.exe" if os.name == "nt" else "client")).is_file():
        raise SystemExit("Run cargo build --release --locked -p client -p server --features client/remote first.")
    route = "walk-fruit-film" if args.solo else "walk-fruit-crew-film"
    review = root / ".local/review"
    review.mkdir(parents=True, exist_ok=True)
    prefix = review / f"harbor-{time.time_ns()}"
    report = {"hardware": hardware(), "seed": 7, "route": route, "seconds": args.seconds,
              "ci_proxy": bool(os.getenv("CI")), "requested_offscreen": not args.onscreen,
              "requested_retina": args.retina, "warmup_seconds": 2}
    assets = folder / "client/assets"
    files = [*assets.glob("*.wgsl"), *assets.glob("packs/**/model.glb"),
             *assets.glob("packs/**/asset.json"), folder / "client/look.json"]
    report["asset_sha256"] = {p.relative_to(folder).as_posix(): fingerprint(p)
                              for p in sorted(files) if p.is_file()}
    if args.game and (folder / "channel.json").is_file():
        envelope = json.loads((folder / "channel.json").read_bytes())
        manifest = json.loads(envelope["manifest"])
        report.update({k: manifest[k] for k in ("revision", "content", "id")})
    elif not args.game and (root / ".git").exists():
        report["revision"] = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=root, text=True).strip()
        report["dirty"] = bool(subprocess.check_output(["git", "status", "--porcelain"], cwd=root))
    else:
        report["revision"] = os.getenv("GITHUB_SHA", "untracked")
    for program in ("client", "server"):
        binary = binaries / (program + (".exe" if os.name == "nt" else ""))
        report[program + "_sha256"] = fingerprint(binary)
    log = prefix.with_suffix(".log")
    ready = prefix.with_suffix(".ready")
    started = time.perf_counter()
    with room_for_check(folder, binaries) as (client, address, env), log.open("wb") as out:
        report["room_ready_ms"] = round((time.perf_counter() - started) * 1000, 3)
        env.update(LAB_SECONDS=str(args.seconds), LAB_FRAME_COST="1", LAB_READY_FILE=str(ready),
                   LAB_OFFSCREEN="0" if args.onscreen else "1")
        if args.retina:
            env["LAB_RETINA"] = "1"
        # Only the client is reaped here. The server is still running. A
        # previous child can obscure a lower peak, which we leave unknown.
        prior = peak_child_bytes()
        # Reuse the launcher's twenty acknowledged frames. The write time
        # and launch time share the local filesystem's wall clock.
        launch_ns = time.time_ns()
        try:
            run = subprocess.run([client, address, route], cwd=folder, env=env, stdout=out,
                                 stderr=subprocess.STDOUT, timeout=args.seconds + 90)
            ready_ns = ready.stat().st_mtime_ns if ready.is_file() else 0
            report["client_ready_ms"] = (ready_ns - launch_ns) / 1e6 if ready_ns > launch_ns else None
        finally:
            ready.unlink(missing_ok=True)
        peak = peak_child_bytes()
        report["client_peak_rss_bytes"] = peak if prior is not None and peak > prior else None
    print(f"Native renderer log at {log}")
    if run.returncode:
        raise SystemExit(f"Client exited with status {run.returncode}. Check GPU and display support.")
    output = log.read_text(encoding="utf-8", errors="replace")
    report.update(evidence(output))
    windows, total = metrics(output)
    if total["players"] != (1 if args.solo else 4) or total["offscreen"] != (0 if args.onscreen else 1):
        raise SystemExit("The measured player count or display mode differs from the requested route.")
    worst = slowest(windows, total, args.seconds)
    report.update(windows=windows, total=total, lowest_window_fps=worst)
    path = prefix.with_suffix(".json")
    path.write_text(json.dumps(report, indent=2, allow_nan=False) + "\n")
    result = (f"{total['width']}×{total['height']} · {total['players']} players · {total['fps']} FPS · "
              f"slowest 5 s {worst} FPS · p50/p95/p99 {total['p50']}/{total['p95']}/{total['p99']} ms · "
              f"{total['missed']}/{total['n']} frames over 16.67 ms")
    print(result)
    for label, key in (("Camera GPU", "camera_gpu"), ("Opaque GPU", "gpu"),
                       ("Offscreen CPU queue wait", "queue_wait")):
        if key == "queue_wait" and args.onscreen:
            continue
        count = total.get(key + "_n")
        value = total.get(key + "_p95")
        print(f"{label} p95 {value} ms from {count} samples" if count and value is not None
              else f"{label} timing unavailable")
    print(f"Full measurements at {path}")
    if report["shader_error"]:
        raise SystemExit("The renderer reported a shader error. Inspect the log before comparing frames.")
    if args.seconds >= 306 and not report["won"]:
        raise SystemExit("The full walk did not secure the treasure aboard. Inspect the route log.")
    if total["resized"] or not total["width"] or not total["height"]:
        raise SystemExit("Invalid frame comparison. Keep a single resolution for the full walk.")
    expected = (2560, 1440) if args.retina else (1280, 720)
    if not args.onscreen and (total["width"], total["height"]) != expected:
        raise SystemExit("The offscreen target size does not match the requested native resolution.")
    if summary := os.getenv("GITHUB_STEP_SUMMARY"):
        with Path(summary).open("a", encoding="utf-8") as file:
            file.write(f"Offscreen CI proxy only. M5 Air measurements required.\n\n{result}\n")
    if args.require_60 and min(worst, total["fps"]) < 60:
        raise SystemExit("At least one warmed window fell below the 60 FPS floor.")


def compare(before, after):
    """Reject mixed workloads even when their averages look similar."""
    reports = (before, after)
    fields = ("hardware", "adapter", "backend", "quality", "seed", "route", "seconds", "warmup_seconds")
    for key in fields:
        if before.get(key) is None or before[key] != after.get(key):
            raise ValueError(f"Missing or different {key}. Repeat with matching instrumented builds.")
    for key in ("width", "height", "players", "offscreen"):
        if before["total"][key] != after["total"][key]:
            raise ValueError(f"Different {key}. Keep player count, resolution and presentation fixed.")
    for report in reports:
        if report["total"]["resized"] or report.get("shader_error"):
            raise ValueError("A resize or shader failure invalidated this trial.")
        if report["seconds"] >= 306 and not report.get("won"):
            raise ValueError("Both full routes must secure the treasure aboard.")
    total = before["total"]
    mode = "offscreen proxy" if total["offscreen"] else "onscreen"
    lines = [f"{before['adapter']} · {mode} · {total['width']}×{total['height']} · {before['route']}",
             f"{'Measurement':30} {'Before':>11} {'After':>11}"]

    def row(label, values):
        cells = ["unavailable" if x is None else f"{x:.3f}" for x in values]
        lines.append(f"{label:30} {cells[0]:>11} {cells[1]:>11}")

    row("Mean FPS", [r["total"]["fps"] for r in reports])
    row("Slowest five seconds, FPS", [r["lowest_window_fps"] for r in reports])
    row("Slowest five seconds start, s", [r["total"].get("rolling_start_s") for r in reports])
    row("Over 16.67 ms, %", [100 * r["total"]["missed"] / r["total"]["n"] for r in reports])
    row("Longest frame, ms", [r["total"].get("max") for r in reports])
    for label, key in (("Frame", ""), ("Main CPU", "cpu_"), ("Camera GPU", "camera_gpu_"),
                       ("Opaque GPU", "gpu_"), ("CPU queue wait", "queue_wait_")):
        if key == "queue_wait_" and not total["offscreen"]:
            continue
        for p in ("p50", "p95", "p99"):
            row(f"{label} {p}, ms", [r["total"].get(key + p) for r in reports])
    row("Peak client RSS, MiB", [r["client_peak_rss_bytes"] / 2**20 if r.get("client_peak_rss_bytes") else None
                                 for r in reports])
    row("Client ready, ms", [r.get("client_ready_ms") for r in reports])
    return "\n".join(lines)


if __name__ == "__main__":
    import argparse

    parser = argparse.ArgumentParser(description="Compare two matching native benchmark reports.")
    parser.add_argument("before", type=Path)
    parser.add_argument("after", type=Path)
    args = parser.parse_args()
    try:
        print(compare(json.loads(args.before.read_bytes()), json.loads(args.after.read_bytes())))
    except (OSError, KeyError, ValueError) as error:
        parser.error(str(error))
