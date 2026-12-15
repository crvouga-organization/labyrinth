"""Measure the native playable route, using an ephemeral save and no video recorder."""
from bisect import bisect_left
import json
from hashlib import sha256
import math
import os
from pathlib import Path
import platform
import re
import subprocess
import time


def numeric(fields):
    samples = {}
    for field in fields:
        key, value = field.split("=", 1)
        number = float(value)
        samples[key] = int(number) if number.is_integer() else number if math.isfinite(number) else None
    return samples


def metrics(output):
    windows, total = [], None
    for line in output.splitlines():
        name, *fields = line.split(" ")
        if name not in ("lab_frame", "lab_frame_total"):
            continue
        if total is not None:
            raise ValueError("Multiple frame timelines in one log. Measure a single run.")
        if name == "lab_frame_total":
            total = numeric(fields)
        else:
            windows.append(numeric(fields))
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


def stalls(output):
    """Match the consumed clock endpoint to its enclosing render_system call.

    The tick in the main world can already be ahead of the rendered tick.
    Keep unmatched stalls rather than guessing from nearby ticks or poses.
    """
    draws, misses, pipelines = [], [], {}
    for line in output.splitlines():
        if line.startswith("lab_render ") and " graph_at_ms=" in line:
            draws.append(numeric(line.split()[1:]))
        elif line.startswith("lab_miss "):
            misses.append(numeric(line.split()[1:]))
        elif line.startswith("lab_pipeline "):
            # Asset paths in the private raw log can be machine-specific.
            row = numeric(re.findall(r"\b(?:frame|id|masked|uv|prepass)=\d+", line))
            if label := re.search(r' label="([\w .()-]+)"', line):
                row["label"] = label[1]
            row["shaders"] = sorted(set(re.findall(r"[\w.-]+\.wgsl\b", line)))
            pipelines.setdefault(row.pop("frame"), []).append(row)
    if not draws and not misses:
        return None
    times = [draw["after_join_ms"] for draw in draws]
    for draw in draws:
        if draw["frame"] in pipelines:
            draw["new_pipelines"] = pipelines[draw["frame"]]
    for miss in misses:
        stamp = miss["clock_ms"]
        index = bisect_left(times, stamp)
        draw = draws[index] if index < len(draws) else None
        if draw and draw.get("graph_at_ms") is not None and draw["graph_at_ms"] <= stamp:
            miss["render"] = draw
    return {
        "first_submission_ms": times[0] if times and draws[0]["frame"] == 1 else None,
        "first_resident_submission_ms": next(
            (d["after_join_ms"] for d in draws if d["resident"]), None),
        "misses": misses,
    }


def audio_mode(env, onscreen, mix):
    """Exercise the real listener and synthesizer without opening a device."""
    if onscreen:
        if mix:
            raise SystemExit("--mix is an offscreen measurement. Omit --onscreen.")
        return "device-requested"
    env["LAB_CAPTURE_ONLY"] = "1"
    env.pop("LAB_AUDIO_CLOCK", None)
    env.pop("LAB_AUDIO", None)
    if mix:
        env["LAB_AUDIO"] = os.devnull
        return "silent-mix"
    return "off"


def evidence(output):
    """Keep normalized renderer facts. Raw host and device logs stay private."""
    voyage = re.search(r"^voyage players=(\d+) secured=(true|false) aboard=(true|false)$", output, re.M)
    carry = re.search(r"^walk tick=(\d+) .*?\bwon=false\b.*?\bcarrying=true\b", output, re.M)
    win = re.search(r"^walk tick=(\d+) .*?\bwon=true\b", output, re.M)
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
        "first_carry_tick": int(carry[1]) if carry else None,
        "first_win_tick": int(win[1]) if win else None,
        "won": end[2] == "true" if end else None,
        "players": int(voyage[1]) if voyage else None,
        "secured": voyage[2] == "true" if voyage else None,
        "aboard": voyage[3] == "true" if voyage else None,
        "first_render_after_join_ms": float(first[1]) if first else None,
        "worst_hitch": max(slow, key=lambda sample: sample["ms"], default=None),
        "stalls": stalls(output),
        "mix_started": bool(re.search(r"^lab_mix rate=48000 channels=2 frames=[1-9]\d*$", output, re.M)),
        "mix_error": bool(re.search(r"audio capture (?:unavailable|stopped):", output)),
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


FULL_SECONDS = 510


def complete_voyage(report):
    return (
        report.get("won") is True
        and report.get("secured") is True
        and report.get("aboard") is True
        and report.get("players") == 4
        and report.get("route") == "walk-fruit-crew-film"
    )


def trial_error(report):
    """Use the same checks for a fresh run and a comparison of saved reports."""
    total = report["total"]
    if report.get("audio_mode") == "silent-mix":
        if not total["offscreen"] or not report.get("mix_started") or report.get("mix_error"):
            return "No verified silent mix. Check the first PCM block and capture errors in the log."
    if report.get("audio_mode") == "off" and report.get("mix_started"):
        return "Unexpected audio capture during a mixer-off measurement."
    if trace := report.get("stalls"):
        if sum(m["measured"] for m in trace["misses"]) != total["missed"]:
            return "Individual measured stalls disagree with the frame totals."
    if report.get("shader_error"):
        return "The renderer reported a shader error. Inspect the log before comparing frames."
    quality = report.get("quality") or {}
    occluded = quality.get("occlusion")
    if "occlusion_n" in total or occluded is not None:
        if occluded not in ("true", "false"):
            return "Missing GPU occlusion mode."
        for row in [total, *report.get("windows", [])]:
            if row.get("occlusion_n") != (row.get("n") if occluded == "true" else 0):
                return "GPU occlusion changed during measurement. Inspect shader readiness."
        if occluded == "true" and quality.get("prepass") != "true":
            return "GPU occlusion requires camera depth."
    requested = report.get("requested_depth")
    if requested is not None:
        if (quality.get("prepass"), occluded) != (
                "false" if requested == "off" else "true", "true" if requested == "cull" else "false"):
            return "The measured depth mode differs from the requested mode."
    if total["resized"] or not total["width"] or not total["height"]:
        return "Invalid frame comparison. Keep a single resolution for the full walk."
    if "requested_offscreen" in report and total["offscreen"] != report["requested_offscreen"]:
        return "The measured display mode differs from the requested route."
    if total["offscreen"] and "requested_retina" in report:
        expected = (2560, 1440) if report["requested_retina"] else (1280, 720)
        if (total["width"], total["height"]) != expected:
            return "The offscreen target size does not match the requested native resolution."
    if not report.get("full_requested"):
        # Archived timed walks used this duration before --full and the cargo log.
        if report["seconds"] >= 306 and not report.get("won"):
            return "The full walk did not secure the treasure aboard. Inspect the route log."
        return None

    if not complete_voyage(report) or total["players"] != 4:
        return "Full voyage unverified. Check the log for four players, a win and the secured Tideglass aboard."
    win = report.get("first_win_tick") or report.get("last_tick")
    if not win or not 0 < (report.get("first_carry_tick") or 0) < win:
        return "Missing the carrier's journey before the win. Check the walk log."
    if not all(report.get(key) for key in ("hardware", "adapter", "backend", "quality")):
        return "A full comparison requires hardware, adapter, backend and camera settings."
    windows = report.get("windows")
    if (report["seconds"] != FULL_SECONDS or report["warmup_seconds"] != 2 or not windows
            or total.get("rolling_fps") is None or (total.get("end_s") or 0) < FULL_SECONDS - 2.5):
        return "Incomplete frame timeline. Check the warmed duration and rolling FPS."
    end = frames = missed = 0
    positions = set()
    for w in windows:
        if (w.get("start_s") != end or (w.get("end_s") or 0) <= end or not w.get("n")
                or any(w.get(k) is None for k in ("missed", "fps", "x", "z"))):
            return "Missing or discontinuous frame window. Inspect the renderer log."
        end = w["end_s"]
        frames += w["n"]
        missed += w["missed"]
        positions.add((w["x"], w["z"]))
    if (end, frames, missed) != (total["end_s"], total["n"], total["missed"]):
        return "The frame windows disagree with the elapsed time, sample count or missed frames."
    if len(positions) < 2:
        return "The rendered player never moved during the full voyage."
    if report["lowest_window_fps"] != slowest(windows, total, report["seconds"]):
        return "The recorded slowest interval disagrees with the measured windows."
    return None


def benchmark(args, root, room_for_check):
    audio = {}
    mode = audio_mode(audio, args.onscreen, getattr(args, "mix", False))
    full = getattr(args, "full", False)
    if full:
        if args.solo:
            raise SystemExit("--full requires the four-player crew. Omit --solo.")
        args.seconds = FULL_SECONDS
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
    report = {"hardware": hardware(), "seed": 7, "route": route, "seconds": args.seconds, "audio_mode": mode,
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
        # The private authority harness already strips inherited LAB_* options.
        env.update(audio)
        if args.retina:
            env["LAB_RETINA"] = "1"
        if requested := getattr(args, "depth", None):
            report["requested_depth"] = requested
            env["LAB_DEPTH"] = {"off": "0", "prepass": "1", "cull": "2"}[requested]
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
    report["full_requested"] = full
    windows, total = metrics(output)
    if total["players"] != (1 if args.solo else 4) or total["offscreen"] != (0 if args.onscreen else 1):
        raise SystemExit("The measured player count or display mode differs from the requested route.")
    worst = slowest(windows, total, args.seconds)
    report.update(windows=windows, total=total, lowest_window_fps=worst)
    path = prefix.with_suffix(".json")
    error = trial_error(report)
    report["full_voyage"] = full and error is None
    path.write_text(json.dumps(report, indent=2, allow_nan=False) + "\n")
    mode = "offscreen proxy" if total["offscreen"] else "onscreen"
    scope = "timed sample"
    if full:
        scope = "unverified voyage" if error else "full voyage"
    result = (f"{mode} · audio {report['audio_mode']} · {scope} · {total['width']}×{total['height']} · {total['players']} players · {total['fps']} FPS · "
              f"slowest 5 s {worst} FPS · p50/p95/p99 {total['p50']}/{total['p95']}/{total['p99']} ms · "
              f"{total['missed']}/{total['n']} frames over 16.67 ms")
    print(f"{report['adapter'] or 'Unknown GPU'} · {report['backend'] or 'unknown backend'} · "
          f"{report['warmup_seconds']} s warmup · {total['end_s']} s measured")
    print(result)
    if trace := report["stalls"]:
        measured = [m for m in trace["misses"] if m["measured"]]
        print(f"First submission {trace['first_submission_ms']} ms after join · "
              f"first resident submission {trace['first_resident_submission_ms']} ms · "
              f"{len(trace['misses']) - len(measured)} warm-up misses · "
              f"{sum('render' in m for m in measured)}/{len(measured)} measured misses matched to render")
        if worst_miss := max(measured, key=lambda m: m["ms"], default=None):
            print(f"Longest measured frame {worst_miss['ms']:.3f} ms at tick {worst_miss['tick']}")
            if draw := worst_miss.get("render"):
                print(f"Render {draw['frame']} · gap {draw['gap_ms']} ms "
                      f"(includes prior queue wait {draw['prior_poll_ms']} ms) · "
                      f"assets {draw['assets_ms']} ms · prepare {draw['prepare_ms']} ms · "
                      f"pipeline window {draw['pipeline_window_ms']} ms · graph {draw['graph_ms']} ms · "
                      f"{len(draw.get('new_pipelines', []))} new pipelines")
    if full:
        print(f"First observed ticks · carrying {report['first_carry_tick']} · won {report['first_win_tick']} · "
              f"final {report['last_tick']}")
    for label, key in (("Main CPU", "cpu"), ("Camera GPU", "camera_gpu"), ("Opaque GPU", "gpu"),
                       ("Offscreen CPU queue wait", "queue_wait")):
        if key == "queue_wait" and args.onscreen:
            continue
        count = total["n"] if key == "cpu" else total.get(key + "_n")
        value = total.get(key + "_p95")
        print(f"{label} p95 {value} ms from {count} samples" if count and value is not None
              else f"{label} timing unavailable")
    print(f"Measurements at {path}")
    if error:
        raise SystemExit(error)
    if summary := os.getenv("GITHUB_STEP_SUMMARY"):
        with Path(summary).open("a", encoding="utf-8") as file:
            file.write(f"Offscreen CI proxy only. M5 Air measurements required.\n\n{result}\n")
    if args.require_60 and min(worst, total["fps"]) < 60:
        raise SystemExit("At least one warmed window fell below the 60 FPS floor.")


def compare(before, after):
    """Reject mixed workloads even when their averages look similar."""
    reports = (before, after)
    if before.get("audio_mode") != after.get("audio_mode"):
        raise ValueError("Different or unrecorded audio modes. Keep mixer and presentation settings fixed.")
    if bool(before.get("full_requested")) != bool(after.get("full_requested")):
        raise ValueError("Measure both runs with --full or compare two timed samples.")
    fields = ("hardware", "adapter", "backend", "quality", "seed", "route", "seconds", "warmup_seconds")
    for key in fields:
        if before.get(key) is None or before[key] != after.get(key):
            raise ValueError(f"Missing or different {key}. Repeat with matching instrumented builds.")
    for key in ("width", "height", "players", "offscreen"):
        if before["total"][key] != after["total"][key]:
            raise ValueError(f"Different {key}. Keep player count, resolution and presentation fixed.")
    for report in reports:
        if error := trial_error(report):
            raise ValueError(error)
    total = before["total"]
    mode = "offscreen proxy" if total["offscreen"] else "onscreen"
    scope = "full voyage" if before.get("full_requested") else "timed sample"
    lines = [f"{before['adapter']} · {mode} · audio {before.get('audio_mode', 'unrecorded')} · "
             f"{total['width']}×{total['height']} · {before['route']} · "
             f"{scope} ({before['seconds']} s)",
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
    row("First submission, ms", [(r.get("stalls") or {}).get("first_submission_ms") for r in reports])
    row("First resident submit, ms",
        [(r.get("stalls") or {}).get("first_resident_submission_ms") for r in reports])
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
