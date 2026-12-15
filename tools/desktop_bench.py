"""Measure the native playable route, using an ephemeral save and no video recorder."""
import json
from hashlib import sha256
import math
import os
from pathlib import Path
import platform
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
              "requested_retina": args.retina}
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
        digest = sha256()
        with binary.open("rb") as stream:
            while data := stream.read(1024 * 1024):
                digest.update(data)
        report[program + "_sha256"] = digest.hexdigest()
    log = prefix.with_suffix(".log")
    with room_for_check(folder, binaries) as (client, address, env), log.open("wb") as out:
        env.update(LAB_SECONDS=str(args.seconds), LAB_FRAME_COST="1", LAB_OFFSCREEN="0" if args.onscreen else "1")
        if args.retina:
            env["LAB_RETINA"] = "1"
        run = subprocess.run([client, address, route], cwd=folder, env=env, stdout=out,
                             stderr=subprocess.STDOUT, timeout=args.seconds + 90)
    print(f"Native renderer log at {log}")
    if run.returncode:
        raise SystemExit(f"Client exited with status {run.returncode}. Check GPU and display support.")
    windows, total = metrics(log.read_text(encoding="utf-8", errors="replace"))
    if total["players"] != (1 if args.solo else 4) or total["offscreen"] != (0 if args.onscreen else 1):
        raise SystemExit("The measured player count or display mode differs from the requested route.")
    complete = [w["fps"] for w in windows if w["end_s"] - w["start_s"] >= 4.99]
    # The client excludes the initial two seconds before starting the timeline.
    if not complete or total["end_s"] < args.seconds - 2.5:
        raise SystemExit("No complete five-second window or the walk ended early.")
    worst = min(complete)
    report.update(windows=windows, total=total, lowest_window_fps=worst)
    path = prefix.with_suffix(".json")
    path.write_text(json.dumps(report, indent=2, allow_nan=False) + "\n")
    result = (f"{total['width']}×{total['height']} · {total['players']} players · {total['fps']} FPS · "
              f"slowest 5 s {worst} FPS · p50/p95/p99 {total['p50']}/{total['p95']}/{total['p99']} ms · "
              f"{total['missed']}/{total['n']} frames over 16.67 ms")
    print(result)
    print(f"Full measurements at {path}")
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
